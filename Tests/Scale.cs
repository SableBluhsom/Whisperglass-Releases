using System.Diagnostics;
using Dalamud.Game.Text;
using LiteDB;
using Whisperglass;

internal static class Scale
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("wg-scale-").FullName;
        try
        {
            var names = Enumerable.Range(0,8).Select(i => $"Test Person{i}").ToArray();
            var body = new string('a', 160);
            var start = DateTime.UtcNow.AddDays(-15);
            for (int size = 500000; size <= 1000000; size += 500000)
            {
                var watch = Stopwatch.StartNew();
                using (var db = new LiteDatabase(Path.Combine(root,"Whisperglass.db"),
                           new BsonMapper { EmptyStringToNull = false, TrimWhitespace = false }))
                    db.GetCollection<Message>("messages", BsonAutoId.Int64).InsertBulk(
                        Enumerable.Range(size-499999,500000).Select(i => new Message {
                            Id = i, Sender = names[i%8], Other = i == 1 ? "Rare Speaker" : "",
                            Channel = (int)XivChatType.Say, Ticks = start.AddSeconds(i).Ticks, Body = body }));
                using var chat = new ChatLog(new Configuration(),root,null!);
                chat.FlushForTests();
                Console.WriteLine($"{size} rows prepared in {watch.Elapsed.TotalSeconds:F1}s");
                watch.Restart();
                chat.Get(names);
                var request = watch.Elapsed.TotalMilliseconds;
                chat.FlushForTests();
                var merged = chat.Get(names);
                if (merged.Count != 2400 || merged.Last!.Value.Time != start.AddSeconds(size))
                    throw new Exception("Bad merged history");
                Console.WriteLine($"Group request {request:F3} ms, ready {watch.Elapsed.TotalMilliseconds:F1} ms");
                watch.Restart();
                if (chat.Store.Recent("Rare Speaker").Single().Id != 1) throw new Exception("Missing rare speaker");
                Console.WriteLine($"Rare counterpart {watch.Elapsed.TotalMilliseconds:F1} ms");
                watch.Restart();
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                for (int i=0;i<10000;i++)
                    if (!ReferenceEquals(merged, chat.Get(names))) throw new Exception("Unchanged group rebuilt");
                long allocated = GC.GetAllocatedBytesForCurrentThread()-bytes;
                Console.WriteLine($"Warm group {watch.Elapsed.TotalMicroseconds/10000:F2} us, {allocated/10000} B/call, heap {GC.GetTotalMemory(false)/1048576} MiB");
                if (size == 1000000)
                {
                    watch.Restart();
                    if (!chat.Maintain(ChatLog.Operation.Backup)) throw new Exception("Backup rejected");
                    for (int i=0;i<500;i++)
                        chat.Add(names[0],new ChatEntry(names[0],"burst"+i,XivChatType.Say,DateTime.UtcNow,false));
                    chat.FlushForTests();
                    if (chat.Completed != 500) throw new Exception("Writes missing during backup");
                    Console.WriteLine($"Snapshot and drain 500 writes {watch.Elapsed.TotalSeconds:F2}s, queue peak {chat.Peak}");
                    if (!SpinWait.SpinUntil(()=>!chat.Busy,TimeSpan.FromMinutes(3)) || chat.Backups.Length != 1)
                        throw new Exception(chat.BackupStatus);
                    Console.WriteLine($"{chat.BackupStatus} {watch.Elapsed.TotalSeconds:F2}s");
                    if (Protection.Verify(chat.Backups.Single(),default) != size) throw new Exception("Unstable snapshot");
                    if (chat.Store.Recent(names[0]).Count() != 300) throw new Exception("History cap lost");
                    if (chat.Store.Search("burst499",false,0,new(),default).Count != 1)
                        throw new Exception("Missing post-backup write");
                    long before = GC.GetTotalMemory(true);
                    watch.Restart();
                    for(int i=0; i<100000; i++)
                    {
                        chat.Get(names);
                        if (i%100 == 0)
                        {
                            int n = (i/100)%8;
                            chat.Add(names[n],new ChatEntry(names[n],"soak"+i,XivChatType.Say,DateTime.UtcNow,false));
                        }
                        if (i%10000 == 9999) chat.FlushForTests();
                    }
                    if (chat.Get(names).Count != 2400 || chat.Completed != 1500 || chat.Buffered > 100)
                        throw new Exception("Unbounded cache or failed writes");
                    Console.WriteLine($"100k lookups + 1k writes {watch.Elapsed.TotalSeconds:F2}s, retained heap delta {(GC.GetTotalMemory(true)-before)/1024} KiB, rejected {chat.Rejected}");
                }
                if (chat.Rejected != 0) throw new Exception("Rejected writes");
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
