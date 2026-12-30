using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Security.Cryptography;
using LiteDB;

namespace Whisperglass;

internal sealed partial class Archive
{
    private readonly object snapshotGate = new();

    internal void Snapshot(string destination)
    {
        lock (snapshotGate)
        {
            db.Checkpoint();
            var journal = Path.Combine(Folder, Journal);
            if (File.Exists(journal) && new FileInfo(journal).Length != 0)
                throw new IOException("Checkpoint incomplete. Retry after archive activity settles.");
            using var source = new FileStream(Path.Combine(Folder, Database), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            source.CopyTo(output);
            output.Flush(true);
        }
    }
}

internal static class Protection
{
    internal const string Database = "Whisperglass.db";
    private const string Digest = "Whisperglass.sha256";
    internal static string Root(string folder) => Path.Combine(folder, "Backups");

    private static void RequireReal(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("A backup path is a link. Choose a local directory.");
    }

    private static string Hash(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }

    internal static int Inspect(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        RequireReal(path);
        if (new FileInfo(path).Length < 8192) throw new InvalidDataException("Incomplete archive.");
        using var check = new LiteDatabase(new ConnectionString { Filename = path, ReadOnly = true });
        int messages = 0;
        if (!check.CollectionExists("messages")) throw new InvalidDataException("Missing Whisperglass messages collection.");
        foreach (string collection in check.GetCollectionNames().ToArray())
        {
            var table = check.GetCollection(collection);
            int count = 0;
            foreach (var doc in table.FindAll())
            {
                if ((count++ & 255) == 0) token.ThrowIfCancellationRequested();
                if (collection == "messages" && (!doc["Ticks"].IsNumber || !doc["Sender"].IsString ||
                    !doc["Body"].IsString || !doc["Channel"].IsNumber))
                    throw new InvalidDataException("Invalid message fields.");
            }
            if (count != table.Count()) throw new InvalidDataException("Record count mismatch.");
            if (collection == "messages") messages = count;
        }
        return messages;
    }

    internal static int Verify(string snapshot, CancellationToken token)
    {
        RequireReal(snapshot);
        var path = Path.Combine(snapshot, Database);
        var digest = Path.Combine(snapshot, Digest);
        RequireReal(path);
        RequireReal(digest);
        if (File.ReadAllText(digest) != Hash(path)) throw new InvalidDataException("Backup checksum mismatch.");
        return Inspect(path, token);
    }

    internal static string[] List(string folder)
    {
        var root = Root(folder);
        if (!Directory.Exists(root)) return [];
        RequireReal(root);
        return Directory.GetDirectories(root, "wg-*")
            .Where(p => File.Exists(Path.Combine(p, Digest)) && File.Exists(Path.Combine(p, Database)))
            .OrderByDescending(p => p, StringComparer.Ordinal).ToArray();
    }

    internal static bool Due(string folder, DateTime now)
    {
        var newest = List(folder).FirstOrDefault(p => p.EndsWith("-daily", StringComparison.Ordinal));
        return newest == null || now - File.GetLastWriteTimeUtc(Path.Combine(newest, Digest)) >= TimeSpan.FromDays(1);
    }

    internal static string Stage(Archive store)
    {
        var root = Directory.CreateDirectory(Root(store.Folder)).FullName;
        var drive = new DriveInfo(Path.GetPathRoot(root)!);
        if (drive.DriveType == DriveType.Fixed &&
            drive.AvailableFreeSpace < new FileInfo(Path.Combine(store.Folder,Database)).Length + 256L * 1024 * 1024)
            throw new IOException("Insufficient free space for a safe backup.");
        RequireReal(root);
        string stage = Directory.CreateDirectory(Path.Combine(root, ".building-" + Guid.NewGuid().ToString("N"))).FullName;
        try { store.Snapshot(Path.Combine(stage, Database)); return stage; }
        catch { DiscardStage(stage); throw; }
    }

    internal static void DiscardStage(string stage)
    {
        if (!Path.GetFileName(stage).StartsWith(".building-", StringComparison.Ordinal) || !Directory.Exists(stage)) return;
        RequireReal(stage);
        File.Delete(Path.Combine(stage, Database));
        File.Delete(Path.Combine(stage, Digest));
        if (!Directory.EnumerateFileSystemEntries(stage).Any()) Directory.Delete(stage);
    }

    internal static string Publish(string stage, bool automatic, CancellationToken token)
    {
        var root = Path.GetDirectoryName(stage)!;
        var path = Path.Combine(stage, Database);
        int count = Inspect(path, token);
        File.WriteAllText(Path.Combine(stage, Digest), Hash(path));
        token.ThrowIfCancellationRequested();
        string kind = automatic ? "daily" : "manual";
        var final = Path.Combine(root, $"wg-{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}-{kind}");
        Directory.Move(stage, final);
        if (automatic)
        {
            foreach (var old in List(Path.GetDirectoryName(root)!).Where(p => p.EndsWith("-daily", StringComparison.Ordinal)).Skip(3))
            {
                RequireReal(old);
                if (!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(old), @"^wg-\d{8}-\d{6}-\d{7}-daily$")) continue;
                File.Delete(Path.Combine(old, Database));
                File.Delete(Path.Combine(old, Digest));
                if (!Directory.EnumerateFileSystemEntries(old).Any()) Directory.Delete(old);
            }
        }
        return $"Verified {kind} backup of {count:N0} messages.";
    }

    internal static string Recover(string snapshot, string folder, CancellationToken token)
    {
        var root = Directory.CreateDirectory(Root(folder)).FullName;
        RequireReal(root);
        int count = Verify(snapshot, token);
        var stage = Directory.CreateDirectory(Path.Combine(root, ".building-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string copy = Path.Combine(stage, Database);
            File.Copy(Path.Combine(snapshot, Database), copy);
            if (Hash(copy) != File.ReadAllText(Path.Combine(snapshot, Digest)) || Inspect(copy, token) != count)
                throw new InvalidDataException("Recovered copy did not verify.");
            var final = Path.Combine(folder, $"Recovered-{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}");
            Directory.Move(stage, final);
            return final;
        }
        finally { DiscardStage(stage); }
    }
}
