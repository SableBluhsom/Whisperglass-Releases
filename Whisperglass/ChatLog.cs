using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using Dalamud.Plugin.Services;
using Whisperglass.Utils;

namespace Whisperglass;

internal sealed class ChatLog : IDisposable
{
    internal static readonly LinkedList<ChatEntry> EmptyList = new();
    private sealed class Buffer
    {
        internal LinkedList<ChatEntry> Rows = new();
        internal bool Loading, Ready;
        internal long Version;
    }
    private sealed class Group
    {
        internal string[] Input = [];
        internal string[] Names = [];
        internal Buffer[] Sources = [];
        internal long[] Versions = [];
        internal LinkedList<ChatEntry> Rows = new();
    }
    private readonly Configuration config;
    private readonly IPluginLog logger;
    private readonly LruCache<string, Buffer> cache;
    private readonly LruCache<string, Group> groups = new(32);
    private readonly BlockingCollection<Action> jobs = new(4096);
    private readonly ConcurrentQueue<Action> results = new();
    private readonly Thread worker;
    private readonly bool scheduled;
    private readonly CancellationTokenSource stopping = new();
    private Task? maintenance;
    private long nextCheck;
    private int maintaining;
    internal bool Busy => Volatile.Read(ref maintaining) != 0;
    internal volatile string BackupStatus = "No backup activity this session.";
    internal volatile string[] Backups = [];
    internal volatile int InterruptedScene;
    internal enum Operation { Automatic, Backup, Verify, Recover }

    internal bool Maintain(Operation operation, string? chosen = null)
    {
        if (Interlocked.CompareExchange(ref maintaining,1,0) != 0) return false;
        BackupStatus = "Waiting for pending writes...";
        if (Enqueue(() => BeginMaintenance(operation,chosen))) return true;
        BackupStatus = "Archive busy. Try again shortly.";
        Volatile.Write(ref maintaining,0);
        return false;
    }

    private void BeginMaintenance(Operation operation, string? chosen)
    {
        string? stage = null;
        try
        {
            var token = stopping.Token;
            token.ThrowIfCancellationRequested();
            Backups = Protection.List(Folder);
            bool automatic = operation == Operation.Automatic;
            if (automatic && (!Ready || !config.DailyBackups || TransferRequested || !Protection.Due(Folder,DateTime.UtcNow)))
            {
                BackupStatus = Backups.Length == 0 ? "No verified backups yet." : $"Available backups: {Backups.Length}";
                Volatile.Write(ref maintaining,0);
                return;
            }
            if (operation is Operation.Automatic or Operation.Backup)
            {
                BackupStatus = "Copying checkpoint...";
                stage = Protection.Stage(Store);
            }
            else if (chosen == null || !Backups.Contains(chosen)) throw new InvalidOperationException("Choose an available backup.");
            BackupStatus = "Verifying data...";
            maintenance = Task.Run(() =>
            {
                try
                {
                    BackupStatus = operation switch
                    {
                        Operation.Verify => $"Verified {Protection.Verify(chosen!,token):N0} messages.",
                        Operation.Recover => "Recovered to " + Protection.Recover(chosen!,Folder,token),
                        _ => Protection.Publish(stage!,automatic,token)
                    };
                    Backups = Protection.List(Folder);
                    logger?.Information("Whisperglass protection: " + (operation == Operation.Recover ? "Recovered separate copy." : BackupStatus));
                }
                catch (Exception ex) { MaintenanceError(ex); }
                finally
                {
                    try { if (stage != null) Protection.DiscardStage(stage); }
                    catch (Exception ex) { MaintenanceError(ex); }
                    Volatile.Write(ref maintaining,0);
                }
            });
        }
        catch (Exception ex)
        {
            MaintenanceError(ex);
            Volatile.Write(ref maintaining,0);
        }
    }

    private void MaintenanceError(Exception ex)
    {
        BackupStatus = "Protection failed: " + ex.Message;
        if (ex is not OperationCanceledException) logger?.Warning($"Whisperglass protection failed ({ex.GetType().Name}).");
    }
    private readonly Lazy<Archive> database;
    internal Archive Store => database.Value;
    internal readonly string Folder;
    internal readonly Recorder Recorder;
    internal readonly Resonance Signals;
    internal bool RequestResonance { get; set; }
    internal bool RequestScenes { get; set; }
    internal string? RequestNote { get; set; }
    internal long? RequestContext { get; set; }
    internal readonly List<string> RecentReaders = new();
    internal void RememberReader(string name)
    {
        RecentReaders.Remove(name);
        RecentReaders.Insert(0, name);
        if (RecentReaders.Count > 12) RecentReaders.RemoveAt(12);
    }
    internal string? RequestHistory { get; set; }
    internal bool RequestArchive { get; set; }
    internal volatile bool WriteFailed;
    internal volatile bool Ready;
    internal volatile bool TransferRequested;
    internal string? Failure;
    private DateTime nextPrune;
    private int loading, saved, rejected, highWater;
    internal int Drawn { get; set; }
    internal int Available { get; set; }
    internal int Pending => jobs.Count;
    internal int Loading => loading;
    internal int Completed => Volatile.Read(ref saved);
    internal int Rejected => Volatile.Read(ref rejected);
    internal int Peak => highWater;
    internal int Buffered => cache.Count;
    internal long CacheVersion { get; private set; }
    internal int Waiting => results.Count;
    internal long LayoutVersion { get; private set; }
    internal long Merges { get; private set; }
    internal int Limit => Math.Clamp(config.BufferLimit, 25, 500);

    internal ChatLog(Configuration config, string directory, IPluginLog logger, string? previous = null)
    {
        this.config = config;
        this.logger = logger;
        cache = new(Math.Clamp(config.CharacterLimit, 16, 200));
        Folder = directory;
        scheduled = previous != null;
        database = new Lazy<Archive>(() =>
        {
            string path = previous == null ? directory :
                Archive.PrepareFolder(previous, System.IO.Path.GetDirectoryName(directory)!);
            if (previous != null)
            {
                try { TransferRequested = Archive.PrepareTransfer(path); }
                catch (Exception ex) { logger?.Error(ex, "Whisperglass pre-import backup failed. Auto import skipped."); }
            }
            return new Archive(path);
        });
        Signals = new Resonance(config);
        Recorder = new Recorder(QueueScene, config, MarkRecording);
        worker = new Thread(Work) { IsBackground = true, Name = "Whisperglass archive" };
        worker.Start();
    }

    private void Work()
    {
        try { InterruptedScene = Store.PendingScene(); Ready = true; }
        catch (Exception ex) { Fail(ex); }
        while (!jobs.IsCompleted)
        {
            if (scheduled && Environment.TickCount64 >= nextCheck && !stopping.IsCancellationRequested &&
                Interlocked.CompareExchange(ref maintaining,1,0) == 0)
            {
                nextCheck = Environment.TickCount64 + 3600000;
                BeginMaintenance(Operation.Automatic, null);
            }
            if (!jobs.TryTake(out var job, 60000)) continue;
            try { job(); }
            catch (Exception ex) { Fail(ex); }
        }
        if (database.IsValueCreated)
            try { Store.Dispose(); } catch (Exception ex) { Fail(ex); }
    }

    private void Fail(Exception ex)
    {
        Failure = ex.GetType().Name;
        if (!WriteFailed) logger?.Error(ex, "Whisperglass archive operation failed");
        WriteFailed = true;
    }

    private bool Enqueue(Action job)
    {
        if (!jobs.TryAdd(job)) return false;
        highWater = Math.Max(highWater, jobs.Count);
        return true;
    }

    internal void Submit<T>(Func<Archive,T> operation, Action<T> apply, Action<string> error)
    {
        if (!Enqueue(() =>
        {
            try
            {
                var value = operation(Store);
                results.Enqueue(() => apply(value));
            }
            catch (Exception ex) { results.Enqueue(() => error(ex.Message)); }
        })) error("Archive busy. Try again shortly.");
    }

    internal void MarkRecording(int id)
    {
        if (!Enqueue(() => Store.SetRecording(id)))
        {
            Fail(new InvalidOperationException("Scene marker queue full."));
            return;
        }
        InterruptedScene = 0;
    }

    private void QueueScene(Scene scene)
    {
        var copy = new Scene { Id=scene.Id, Title=scene.Title, Created=scene.Created, Ended=scene.Ended,
            ExcludeOoc=scene.ExcludeOoc, MuteAlerts=scene.MuteAlerts, NotifyPosts=scene.NotifyPosts, Sound=scene.Sound,
            Members=new(scene.Members), Channels=new(scene.Channels) };
        if (!Enqueue(() => Store.SaveScene(copy))) throw new InvalidOperationException("Archive busy. Retry this change.");
    }

    internal void Pump()
    {
        if (results.IsEmpty) return;
        var t = Stopwatch.GetTimestamp();
        while (results.TryDequeue(out var action))
        {
            action();
            if (Stopwatch.GetElapsedTime(t).TotalMilliseconds >= config.ResultBudget) break;
        }
    }

    internal void FlushForTests()
    {
        using var done = new ManualResetEventSlim();
        jobs.Add(done.Set);
        if (!done.Wait(TimeSpan.FromSeconds(60))) throw new TimeoutException();
        while (!results.IsEmpty) Pump();
        if (WriteFailed) throw new InvalidOperationException(Failure);
    }

    public void Dispose()
    {
        Recorder.Pause();
        stopping.Cancel();
        jobs.CompleteAdding();
        worker.Join();
        maintenance?.GetAwaiter().GetResult();
        stopping.Dispose();
        jobs.Dispose();
    }

    internal void InvalidateLayout() { LayoutVersion++; Signals.Invalidate(); }
    internal void InvalidateGroups() { recentGroup = null; groups.Clear(); InvalidateLayout(); }
    public void Refresh()
    {
        foreach (var buffer in cache.Values)
        {
            buffer.Rows = new LinkedList<ChatEntry>(buffer.Rows.Where(e => e.RecordId == 0 && !e.FromLog));
            buffer.Ready = false;
            buffer.Version++;
        }
        InvalidateGroups();
        CacheVersion++;
    }

    internal void Resize(int people, int messages)
    {
        config.CharacterLimit = Math.Clamp(people,16,200);
        config.BufferLimit = Math.Clamp(messages,25,500);
        cache.Resize(config.CharacterLimit);
        foreach (var buffer in cache.Values)
        {
            while (buffer.Rows.Count > Limit) buffer.Rows.RemoveFirst();
            buffer.Ready = false;
            buffer.Version++;
        }
        InvalidateGroups();
    }

    private static Buffer NewBuffer(string _) => new();

    private void Request(string name, Buffer buffer)
    {
        if (loading >= 12 || Pending > 1024) return;
        int limit = Limit;
        long epoch = CacheVersion;
        buffer.Loading = true;
        loading++;
        Submit(db => db.Recent(name, limit).Reverse().Select(m => m.Entry()).ToList(), history =>
        {
            loading--;
            buffer.Loading = false;
            if (epoch != CacheVersion || limit != Limit) return;
            var ids = buffer.Rows.Where(m => m.RecordId != 0).Select(m => m.RecordId).ToHashSet();
            var merged = history.Where(m => !ids.Contains(m.RecordId)).Concat(buffer.Rows)
                .OrderBy(e => e.Time).TakeLast(limit);
            buffer.Rows = new LinkedList<ChatEntry>(merged);
            buffer.Ready = true;
            buffer.Version++;
        }, error =>
        {
            loading--;
            buffer.Loading = false;
            buffer.Ready = true;
            Failure = error;
        });
    }

    public void Add(string sender, ChatEntry entry, string? other = null, bool mirror = false)
    {
        if (config.RetentionDays > 0 && DateTime.UtcNow >= nextPrune)
        {
            int days = config.RetentionDays;
            nextPrune = DateTime.UtcNow.AddDays(1);
            Submit(db => db.Prune(days, DateTime.UtcNow), count => { if (count > 0) Refresh(); }, error => Failure = error);
        }
        var buffer = cache.GetOrLoad(sender, NewBuffer);
        buffer.Rows.AddLast(entry);
        if (buffer.Rows.Count > Limit) buffer.Rows.RemoveFirst();
        buffer.Version++;
        foreach (var window in config.Windows.Values)
            if (window.Shows(entry.Type) && window.PlayerNames.Any(n => config.Current(n) == config.Current(sender)) &&
                !(mirror && window.PlayerNames.Any(n => config.Current(n) == config.Current(entry.Sender))))
                window.Unread++;
        if (!config.EnableLogging || mirror) return;
        var key = Recorder.KeyFor(entry);
        if (!Enqueue(() =>
        {
            var id = Store.Add(entry, other, key);
            Interlocked.Increment(ref saved);
            entry.RecordId = id;
        }))
        {
            rejected++;
            Fail(new InvalidOperationException("Write queue full. A message was not archived."));
        }
    }

    private static object Identity(ChatEntry entry)
    {
        long id = entry.RecordId;
        return id == 0 ? entry : id;
    }

    private Group? recentGroup;
    private string[] recentNames = [];

    private Group ResolveGroup(ICollection<string> names)
    {
        if (recentGroup != null && names.Count == recentNames.Length && names is IList<string> list)
        {
            int i = 0;
            while (i < list.Count && list[i] == recentNames[i]) i++;
            if (i == list.Count) return recentGroup;
        }
        var key = names.Count == 1 ? names.First() : string.Join("\n", names);
        var group = groups.Touch(key) ?? LoadGroup(key, names);
        recentNames = group.Input;
        return recentGroup = group;
    }

    private Group LoadGroup(string key, ICollection<string> names) =>
        groups.GetOrLoad(key, _ => CreateGroup(names));

    private Group CreateGroup(ICollection<string> names)
    {
        var current = names.Select(config.Current).ToHashSet();
        current.UnionWith(config.Renames.Where(kv => current.Contains(kv.Value)).Select(kv => kv.Key).ToArray());
        return new Group { Input = names.ToArray(), Names = current.ToArray(), Sources = new Buffer[current.Count], Versions = new long[current.Count] };
    }

    public LinkedList<ChatEntry> Get(ICollection<string> names)
    {
        if (names.Count == 0) return EmptyList;
        var group = ResolveGroup(names);
        bool changed = false;
        for (int i=0; i<group.Names.Length; i++)
        {
            var name = group.Names[i];
            var source = cache[name] == null && group.Sources[i] != null
                ? group.Sources[i] : cache.GetOrLoad(name, NewBuffer);
            if (!source.Ready && !source.Loading) Request(name, source);
            if (group.Sources[i] == source && group.Versions[i] == source.Version) continue;
            group.Sources[i] = source;
            group.Versions[i] = source.Version;
            changed = true;
        }
        if (group.Sources.Length == 1) return group.Sources[0].Rows;
        if (changed)
        {
            Merges++;
            group.Rows = new LinkedList<ChatEntry>(group.Sources.SelectMany(s => s.Rows)
                .DistinctBy(Identity).OrderBy(e => e.Time).TakeLast(Limit * 8));
        }
        return group.Rows;
    }
}
