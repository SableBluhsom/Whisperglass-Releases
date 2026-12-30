using System.Diagnostics;
using Dalamud.Game.Text;
using Whisperglass;

internal static class Benchmark
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("wg-speed-").FullName;
        try
        {
            var names = Enumerable.Range(0,8).Select(i => $"Test Person{i}").ToArray();
            var start = DateTime.UtcNow.AddDays(-3);
            using (var seed = new LiteDB.LiteDatabase(Path.Combine(root, "Whisperglass.db"), new LiteDB.BsonMapper { EmptyStringToNull=false, TrimWhitespace=false }))
                seed.GetCollection<Message>("messages",LiteDB.BsonAutoId.Int64).InsertBulk(
                    Enumerable.Range(1,30000).Select(i => new Message { Id=i, Sender=names[i%8],
                        Ticks=start.AddSeconds(i).Ticks, Channel=(int)XivChatType.Say, Body=new string('a',160) }));
            var startup = Stopwatch.StartNew();
            using var chat = new ChatLog(new Configuration(), root, null!);
            double constructed = startup.Elapsed.TotalMilliseconds;
#if !BASELINE
            chat.FlushForTests();
#endif
            Console.WriteLine($"Unindexed database: constructor {constructed:F2} ms, ready {startup.Elapsed.TotalMilliseconds:F2} ms");
            var watch = Stopwatch.StartNew();
            chat.Get(names);
            Console.WriteLine($"Cold request {watch.Elapsed.TotalMilliseconds:F2} ms");
#if !BASELINE
            chat.FlushForTests();
#endif
            if(chat.Get(names).Count != 2400) throw new Exception("Incomplete history");
            Console.WriteLine($"History ready {watch.Elapsed.TotalMilliseconds:F2} ms");
            for(int i=0;i<30;i++) chat.Get(names);
            long alloc = GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            for(int i=0;i<500;i++) chat.Get(names);
            var us = watch.Elapsed.TotalMicroseconds/500;
            long bytes = (GC.GetAllocatedBytesForCurrentThread()-alloc)/500;
            Console.WriteLine($"Unchanged group {us:F2} us/call, {bytes} B/call");
#if !BASELINE
            watch.Restart();
            var directory = chat.Store.ParticipantNames(default);
            if (directory.Length != 8) throw new Exception("Unexpected directory size");
            Console.WriteLine($"Archive name lookup: {watch.Elapsed.TotalMilliseconds:F2} ms for {directory.Length} speakers");
#endif
            var latency = new double[500];
            watch.Restart();
            for(int i=0;i<latency.Length;i++)
            {
                var t = Stopwatch.GetTimestamp();
                chat.Add(names[i%8],new ChatEntry(names[i%8],"new "+i,XivChatType.Say,DateTime.UtcNow,false));
                latency[i]=Stopwatch.GetElapsedTime(t).TotalMicroseconds;
            }
#if !BASELINE
            chat.FlushForTests();
#endif
            var elapsed = watch.Elapsed.TotalMilliseconds;
            Array.Sort(latency);
            Console.WriteLine($"Chat callback median {latency[249]:F2} us, p95 {latency[474]:F2} us; 500 including drain {elapsed:F1} ms");
            var cfg = new Configuration();
            var signals = new Resonance(cfg);
            signals.ChangePlayer("Sample Listener");
            for(int i=0;i<32;i++) cfg.Resonance.Keywords.Add(new Keyword {Text="rule"+i});
            var text = new string('a',160)+" rule31";
            for(int i=0;i<200;i++) signals.Receive(new ChatEntry(names[i%8],text,XivChatType.Say,start,false),null,false,false,false,i);
            var times = new double[10000];
            var begin = GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<times.Length;i++)
            {
                var tick=Stopwatch.GetTimestamp();
                signals.Receive(new ChatEntry(names[i%8],text,XivChatType.Say,start,false),null,false,false,false,i);
                times[i]=Stopwatch.GetElapsedTime(tick).TotalMicroseconds;
            }
            var overhead=(GC.GetAllocatedBytesForCurrentThread()-begin)/times.Length;
            Array.Sort(times);
            Console.WriteLine($"32 rules / 10k messages, median {times[4999]:F2} us, p95 {times[9499]:F2} us, {overhead} B/event");
            if (chat.Store.Search("new 499",false,0,new(),default).Count != 1) throw new Exception("Missing write");
        }
        finally { Directory.Delete(root,true); }
    }
}
