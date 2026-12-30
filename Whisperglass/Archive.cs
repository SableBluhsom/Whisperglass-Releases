using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using LiteDB;
using Dalamud.Game.Text;

namespace Whisperglass;

public sealed class Message
{
    public long Id { get; set; }
    public string Sender { get; set; } = "";
    public string Other { get; set; } = "";
    public string Body { get; set; } = "";
    public int Channel { get; set; }
    public long Ticks { get; set; }
    public bool Star { get; set; }
    public string Note { get; set; } = "";
    public string SourceKey { get; set; } = "";

    internal Message Snapshot() => (Message)MemberwiseClone();
    public ChatEntry Entry() => new(Sender, Body, (XivChatType)Channel, new DateTime(Ticks, DateTimeKind.Utc), true) { RecordId = Id };
}

internal sealed record HistoryFilter(string Character, long Start, long End, int Limit)
{
    public static HistoryFilter Create(string name, string from, string through, int limit)
    {
        static long Bound(string text, bool last)
        {
            if (string.IsNullOrWhiteSpace(text)) return last ? DateTime.MaxValue.Ticks : 0;
            if (!DateTime.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date))
                throw new ArgumentException("Use YYYY-MM-DD for server dates.");
            return date.Ticks + (last ? TimeSpan.TicksPerDay - 1 : 0);
        }
        long start = Bound(from, false), end = Bound(through, true);
        if (start > end) throw new ArgumentException("The start date must come first.");
        if (limit < 0) throw new ArgumentException("Choose a positive message limit.");
        return new(name.Trim(), start, end, limit);
    }

    public bool Matches(string name) => Character.Length == 0 ||
        Character.Equals(name, StringComparison.OrdinalIgnoreCase);
}

internal sealed partial class Archive : IDisposable
{
    private readonly LiteDatabase db;
    private readonly ILiteCollection<Message> rows;
    internal string Folder { get; }
    private const string Database = "Whisperglass.db";
    private const string Journal = "Whisperglass-log.db";

    internal static string PrepareFolder(string previous, string documents)
    {
        if (!Path.IsPathFullyQualified(documents))
            throw new IOException("Documents folder unavailable. No archive was moved.");
        var target = Path.Combine(documents, "Whisperglass Logs");
        if (Directory.CreateDirectory(target).Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Whisperglass Logs must be a separate folder, not a link.");

        var destination = Path.Combine(target, Database);
        var original = Path.Combine(previous, Database);
        if (File.Exists(destination))
        {
            if (new FileInfo(destination).Length == 0 && Protection.List(target).Length != 0)
                throw new IOException("Empty database. Use /wg perf to recover a backup.");
            return target;
        }
        if (Protection.List(target).Length != 0)
            throw new IOException("Missing database. Use /wg perf to recover a backup.");
        if (File.Exists(Path.Combine(target, Journal)))
            throw new IOException("Found a journal without its database. Check the Whisperglass Logs folder.");
        if (!File.Exists(original)) return target;

        using var source = File.Open(original, FileMode.Open, FileAccess.Read, FileShare.None);
        if (source.Length == 0) throw new IOException("The previous archive is empty.");
        var stage = Directory.CreateDirectory(Path.Combine(target, ".upgrade-" + Guid.NewGuid().ToString("N"))).FullName;
        var copy = Path.Combine(stage, Database);
        var log = Path.Combine(stage, Journal);
        try
        {
            using (var output = File.Open(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                source.CopyTo(output);
            var oldLog = Path.Combine(previous, Journal);
            if (File.Exists(oldLog)) File.Copy(oldLog, log);
            using (var check = new Archive(stage))
            {
                check.rows.Count();
                check.db.Checkpoint();
            }
            if (File.Exists(log) && new FileInfo(log).Length > 0)
                throw new IOException("The archive copy still has pending writes.");
            File.Move(copy, destination, overwrite: false);
        }
        finally
        {
            File.Delete(copy);
            File.Delete(log);
            if (!Directory.EnumerateFileSystemEntries(stage).Any()) Directory.Delete(stage);
        }
        return target;
    }

    public Archive(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(folder);
        db = new LiteDatabase(new ConnectionString { Filename = Path.Combine(folder, Database) },
            new BsonMapper { EmptyStringToNull = false, TrimWhitespace = false });
        rows = db.GetCollection<Message>("messages", BsonAutoId.Int64);
        rows.EnsureIndex(x => x.Ticks);
        rows.EnsureIndex(x => x.Sender);
        rows.EnsureIndex(x => x.Other);
        rows.EnsureIndex(x => x.SourceKey);
    }
    public void Dispose() => db.Dispose();

    public long Add(ChatEntry e, string? other = null, string key = "") =>
        rows.Insert(new Message { Sender = e.Sender, Body = e.Message, Channel = (int)e.Type,
            Ticks = e.Time.Ticks, Other = other ?? "", SourceKey = key }).AsInt64;

    internal string[] ParticipantNames(CancellationToken cancel)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Collect(IEnumerable<string> source)
        {
            foreach (string name in source)
            {
                cancel.ThrowIfCancellationRequested();
                if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
            }
        }
        cancel.ThrowIfCancellationRequested();
        Collect(rows.Query().OrderBy(x => x.Sender).Select(x => x.Sender).ToEnumerable());
        Collect(rows.Query().OrderBy(x => x.Other).Select(x => x.Other).ToEnumerable());
        return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private bool HasParticipant(string name) =>
        rows.Exists(x => x.Sender == name) || rows.Exists(x => x.Other == name);

    public IEnumerable<Message> Recent(string name, int limit = 300)
    {
        if (limit <= 0) return Array.Empty<Message>();
        return Sparse(name, limit)?.Take(limit) ?? rows.Query().Where(x => x.Sender == name || x.Other == name)
            .OrderByDescending(x => x.Ticks).Limit(limit).ToEnumerable();
    }

    private IEnumerable<Message>? Sparse(string name, int limit)
    {
        int threshold = Math.Clamp(limit, 300, 1024);
        int senders = rows.Query().Where(x => x.Sender == name).Select(x => x.Sender)
            .Limit(threshold + 1).ToEnumerable().Count();
        if (senders <= threshold)
        {
            int others = rows.Query().Where(x => x.Other == name).Select(x => x.Other)
                .Limit(threshold + 1).ToEnumerable().Count();
            if (senders + others == 0) return Array.Empty<Message>();
            if (others <= threshold)
                return rows.Find(Query.EQ(nameof(Message.Sender), name))
                    .Concat(rows.Find(Query.EQ(nameof(Message.Other), name)))
                    .DistinctBy(m => m.Id).OrderByDescending(m => m.Ticks).ThenByDescending(m => m.Id);
        }
        return null;
    }

    internal const int PageSize = 50;
    internal readonly record struct Before(long Ticks, long Id);

    internal (string[] Lines, Before? Older) ReadHistory(string[] speakers, Before? before, CancellationToken stop, string term = "")
    {
        var names = new HashSet<string>(speakers, StringComparer.OrdinalIgnoreCase);
        long end = before?.Ticks ?? DateTime.MaxValue.Ticks;
        var sources = new List<IEnumerable<Message>>();
        bool dense = false;
        foreach (var name in names)
        {
            stop.ThrowIfCancellationRequested();
            var matches = Sparse(name, PageSize);
            if (matches == null) { dense = true; break; }
            sources.Add(matches);
        }
        IEnumerable<Message> source = dense
            ? rows.Query().Where(Query.Between(nameof(Message.Ticks), 0L, end))
                .OrderByDescending(m => m.Ticks).ToEnumerable()
            : sources.SelectMany(s => s).DistinctBy(m => m.Id).OrderByDescending(m => m.Ticks);
        var best = new PriorityQueue<Message,(long Ticks,long Id)>();
        foreach (var m in source)
        {
            stop.ThrowIfCancellationRequested();
            if (best.Count > PageSize && m.Ticks < best.Peek().Ticks) break;
            if (m.Ticks > end || (before is { } cut && m.Ticks == end && m.Id >= cut.Id)) continue;
            if (!names.Contains(m.Sender) && !names.Contains(m.Other)) continue;
            if (term.Length > 0 && !m.Body.Contains(term,StringComparison.OrdinalIgnoreCase)) continue;
            best.Enqueue(m,(m.Ticks,m.Id));
            if (best.Count > PageSize + 1) best.Dequeue();
        }
        Before? older = null;
        if (best.Count > PageSize)
        {
            best.Dequeue();
            var last = best.Peek();
            older = new Before(last.Ticks,last.Id);
        }
        var lines = new string[best.Count];
        long previous = 0;
        while (best.Count > 0)
        {
            var m = best.Dequeue();
            int i = best.Count;
            lines[i] = m.Entry().ToTimedString();
            if (term.Length == 0 && previous != 0 && m.Ticks - previous >= TimeSpan.TicksPerMinute * 30)
                lines[i+1] = "\nEarlier session\n" + lines[i+1];
            previous = m.Ticks;
        }
        return (lines, older);
    }

    internal string[] Context(long messageId, CancellationToken cancel)
    {
        var anchor = rows.FindById(messageId);
        if (anchor == null) return [];
        long span = TimeSpan.TicksPerMinute * 30;
        var left = new Queue<string>();
        var right = new List<string>();
        var range = Query.Between(nameof(Message.Ticks), Math.Max(0,anchor.Ticks-span),
            Math.Min(DateTime.MaxValue.Ticks,anchor.Ticks+span));
        foreach (var m in rows.Query().Where(range).OrderBy(m => m.Ticks).ToEnumerable())
        {
            cancel.ThrowIfCancellationRequested();
            if (m.Channel != anchor.Channel || m.Id == anchor.Id) continue;
            if (anchor.Channel == (int)XivChatType.TellIncoming || anchor.Channel == (int)XivChatType.TellOutgoing)
            {
                if (!string.Equals(m.Sender, anchor.Sender, StringComparison.OrdinalIgnoreCase)) continue;
            }
            if (m.Ticks < anchor.Ticks || (m.Ticks == anchor.Ticks && m.Id < anchor.Id))
            {
                if (left.Count == 10) left.Dequeue();
                left.Enqueue(m.Entry().ToTimedString());
            }
            else if (right.Count < 10) right.Add(m.Entry().ToTimedString());
            if (right.Count == 10 && m.Ticks > anchor.Ticks) break;
        }
        return left.Append("> " + anchor.Entry().ToTimedString()).Concat(right).ToArray();
    }

    public List<Message> Search(string query, bool starred, int page, Dictionary<string,string> links, CancellationToken cancel, HistoryFilter? filter = null, int channel = -1)
    {
        bool Match(string? value) => value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
        filter ??= HistoryFilter.Create("", "", "", 0);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (filter.Character.Length != 0)
        {
            names.Add(filter.Character);
            foreach (var link in links)
                if (filter.Matches(link.Key) || filter.Matches(link.Value)) names.Add(link.Value);
            foreach (var link in links)
                if (names.Contains(link.Value)) names.Add(link.Key);
            if (!names.Any(HasParticipant)) return new();
        }
        var range = Query.Between(nameof(Message.Ticks), filter.Start, filter.End);
        return rows.Query().Where(range).OrderByDescending(m => m.Ticks).ToEnumerable().Where(m =>
        {
            cancel.ThrowIfCancellationRequested();
            if (channel >= 0 && m.Channel != channel) return false;
            if (names.Count != 0 && !names.Contains(m.Sender) && !names.Contains(m.Other)) return false;
            return (!starred || m.Star) && (Match(m.Body) || Match(m.Sender) || Match(m.Note) ||
                Match(m.Other) || Match(links.GetValueOrDefault(m.Sender, m.Sender)) ||
                Match(links.GetValueOrDefault(m.Other ?? "", m.Other ?? "")));
        }).Skip(page * 50).Take(51).ToList();
    }

    public bool Save(Message m) => rows.Update(m);
    public int Prune(int days, DateTime now)
    {
        if (days <= 0) return 0;
        var cutoff = now.AddDays(-days).Ticks;
        return rows.DeleteMany(x => x.Ticks < cutoff && x.Star == false && x.Note == "");
    }

    internal static bool PrepareTransfer(string folder)
    {
        string request = Path.Combine(folder, "ImportSnooper.once");
        if (!File.Exists(request)) return false;
        var backup = Directory.CreateDirectory(Path.Combine(folder, "BeforeImport-" + Guid.NewGuid().ToString("N"))).FullName;
        foreach (string file in new[] { Database, Journal })
        {
            string source = Path.Combine(folder, file);
            if (File.Exists(source)) File.Copy(source, Path.Combine(backup, file));
        }
        File.Move(request, Path.Combine(backup, "ImportSnooper.request"));
        return true;
    }

    internal string ImportAll(CancellationToken cancel, Action<string> progress)
    {
        string source = Path.Combine(Path.GetDirectoryName(Folder)!, "Snooper Logs");
        if (!Directory.Exists(source) || File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Snooper Logs was not found beside Whisperglass Logs. Use Browse for another location.");
        return Import(source, cancel, progress: progress);
    }

    private Dictionary<string,int> LiveCopies(CancellationToken cancel)
    {
        var copies = new Dictionary<string,int>(StringComparer.Ordinal);
        foreach (var row in rows.Find(Query.EQ(nameof(Message.SourceKey), ""))
            .Concat(rows.Find(Query.StartsWith(nameof(Message.SourceKey), "scene/"))))
        {
            cancel.ThrowIfCancellationRequested();
            var key = row.Entry().ToTimedString();
            copies[key] = copies.GetValueOrDefault(key) + 1;
        }
        return copies;
    }

    public string Import(string folder, CancellationToken cancel, HistoryFilter? filter = null,
        bool preview = false, Action<string>? progress = null)
    {
        filter ??= HistoryFilter.Create("", "", "", 0);
        int files = 0, selected = 0;
        if (!Path.IsPathFullyQualified(folder)) throw new ArgumentException("Enter a full folder path.");
        int added = 0, repeated = 0, ignored = 0;
        var live = preview ? null : LiveCopies(cancel);
        var mirrored = new HashSet<string>();
        string? previousFile = null;
        var previous = new Dictionary<(long, string, int, string),int>();
        bool AlreadyImported(string owner, ChatEntry entry)
        {
            if (previousFile != owner)
            {
                previousFile = owner;
                previous.Clear();
                foreach (var prior in rows.Find(Query.StartsWith(nameof(Message.SourceKey), owner + "/")))
                {
                    cancel.ThrowIfCancellationRequested();
                    var id = (prior.Ticks,prior.Sender,prior.Channel,prior.Body);
                    previous[id] = previous.GetValueOrDefault(id) + 1;
                }
            }
            var key = (entry.Time.Ticks,entry.Sender,(int)entry.Type,entry.Message);
            if (!previous.TryGetValue(key, out var count) || count == 0) return false;
            previous[key] = count - 1;
            return true;
        }
        var batch = new List<(ChatEntry Entry, string Key, string Name, int Line)>(128);
        void Flush()
        {
            if (batch.Count == 0) return;
            lock (snapshotGate) CommitBatch();
            batch.Clear();
            progress?.Invoke($"Read {selected:N0} entries from {files} files. Imported {added:N0}.");
            if (progress != null) Thread.Sleep(2);
        }
        void CommitBatch()
        {
            if (!db.BeginTrans()) throw new InvalidOperationException("Import requires a separate transaction.");
            try
            {
                foreach (var (entry, keyBase, name, line) in batch)
                {
                    cancel.ThrowIfCancellationRequested();
                    string key = keyBase;
                    bool tell = entry.Type == XivChatType.TellOutgoing;
                    if (live!.Count > 0 || (tell && mirrored.Count > 0))
                    {
                        string text = entry.ToTimedString();
                        if (tell && mirrored.Contains(key + text)) { repeated++; continue; }
                        if (live.TryGetValue(text, out int remaining))
                        {
                            if (remaining == 1) live.Remove(text);
                            else live[text] = remaining - 1;
                            if (tell) mirrored.Add(key + text);
                            repeated++;
                            continue;
                        }
                    }
                    bool compareFile = !tell && filter.Limit == 0;
                    if (compareFile && AlreadyImported(name,entry)) { repeated++; continue; }
                    var existing = rows.FindOne(x => x.SourceKey == key);
                    if (!compareFile && existing != null && existing.Body == entry.Message &&
                        existing.Channel == (int)entry.Type && existing.Sender == entry.Sender)
                    {
                        if (tell && existing.Other == existing.Sender && name != entry.Sender)
                        {
                            existing.Other = name;
                            rows.Update(existing);
                        }
                        repeated++;
                        continue;
                    }
                    if (existing != null)
                    {
                        key += $"/{name}/{line}";
                        if (!compareFile && rows.Exists(x => x.SourceKey == key)) { repeated++; continue; }
                        if (compareFile)
                        {
                            int suffix = 0;
                            while (rows.Exists(x => x.SourceKey == key)) key = $"{keyBase}/{name}/{line}/{++suffix}";
                        }
                    }
                    Add(entry, name, key);
                    added++;
                }
                db.Commit();
            }
            catch { db.Rollback(); throw; }
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*.log", SearchOption.TopDirectoryOnly))
        {
            cancel.ThrowIfCancellationRequested();
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.Contains(',') || File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) continue;
            if (!filter.Matches(name)) continue;
            files++;
            foreach (var (entry, keyBase, line) in Candidates(file, name, filter, cancel, () => ignored++, progress != null))
            {
                selected++;
                if (preview) continue;
                batch.Add((entry, keyBase, name, line));
                if (batch.Count == 128) Flush();
            }
        }
        Flush();
        if (files == 0) return "No matching character files. Check the folder and full name.";
        if (preview) return $"Selected {selected} messages from {files} {(files == 1 ? "file" : "files")} before duplicate checks. Skipped {ignored}.";
        return $"Imported {added} | Already present {repeated} | Skipped {ignored} | Files {files}";
    }

    private static IEnumerable<(ChatEntry Entry, string Key, int Line)> Candidates(
        string file, string name, HistoryFilter filter, CancellationToken cancel, Action invalid, bool activeSource)
    {
        var newest = new PriorityQueue<(ChatEntry, string, int), (long, int)>();
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        int line = 0;
        var outgoing = new Dictionary<(long, string), int>();
        bool breakAfter = false;
        while (!breakAfter && reader.ReadLine() is { } raw)
        {
            cancel.ThrowIfCancellationRequested();
            line++;
            if (activeSource && reader.EndOfStream && stream.Length > 0)
            {
                stream.Seek(-1, SeekOrigin.End);
                int last = stream.ReadByte();
                if (last != 10 && last != 13) { invalid(); break; }
                breakAfter = true;
            }
            var entry = ChatEntry.TryParseTimedString(raw);
            if (entry == null) { invalid(); continue; }
            if (entry.Time.Ticks < filter.Start || entry.Time.Ticks > filter.End) continue;
            if (entry.Sender != name && entry.Type == XivChatType.CustomEmote)
                entry = new ChatEntry(name, raw[25..], XivChatType.StandardEmote, entry.Time, true);
            var key = $"{name}/{line}/{entry.Time.Ticks}";
            if (entry.Type == XivChatType.TellOutgoing)
            {
                var slot = (entry.Time.Ticks, entry.Sender);
                var ordinal = outgoing.GetValueOrDefault(slot);
                outgoing[slot] = ordinal + 1;
                key = $"tell/{entry.Sender}/{entry.Time.Ticks}/{ordinal}";
            }
            if (filter.Limit == 0) yield return (entry, key, line);
            else
            {
                newest.Enqueue((entry, key, line), (entry.Time.Ticks, line));
                if (newest.Count > filter.Limit) newest.Dequeue();
            }
        }
        while (newest.TryDequeue(out var item, out _)) yield return item;
    }
}
