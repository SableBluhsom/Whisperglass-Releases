using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using Whisperglass;
using Dalamud.Game.Text;
using Newtonsoft.Json;
using Whisperglass.SeFunctions;
using Dalamud.Game.Config;
using NAudio.Wave;

{
    if (SoundsExtensions.FromIdx(25) != Sounds.Warcraft338 || Sounds.Warcraft338.ToName() != "Fairy Laugh" ||
        SoundsExtensions.FromIdx(26) != Sounds.Warcraft339 || Sounds.Warcraft339.ToName() != "Sexy Fairy")
        throw new Exception("Renamed alerts must keep their original slots");
    string[] appended = ["Trap Card", "Finish Her", "Additional Pylons", "Additional Supply Depots", "Boy", "Tnk Tnk Psh", "Gold"];
    for (int i = 0; i < appended.Length; i++)
    {
        var choice = SoundsExtensions.FromIdx(29 + i);
        if (choice.ToIdx() != 29 + i || choice.ToName() != appended[i])
            throw new Exception("Incorrect sound slot " + (29 + i));
    }
    const int first = 1;
    var distinct = new HashSet<string>();
    for (int index = first; index <= SoundsExtensions.Last; index++)
    {
        var sound = SoundsExtensions.FromIdx(index);
        var clip = Clip.Read(sound);
        if (!distinct.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(clip.Samples.AsSpan())))))
            throw new Exception("Duplicate sound " + index);
        if (clip.Rate is < 8000 or > 96000 || clip.Samples.Length < 1000 || clip.Samples.Length > clip.Rate * 10 ||
            !clip.Samples.Any(s => Math.Abs((int)s) > 100)) throw new Exception("Invalid clip " + sound);
        var buffer = new float[clip.Samples.Length];
        var volume = AlertAudio.Volume(50, 50, false, false);
        var source = new EffectSamples(clip, () => volume);
        source.Read(buffer.AsSpan(0, buffer.Length / 2));
        volume = AlertAudio.Volume(50, 50, false, true);
        source.Read(buffer.AsSpan(buffer.Length / 2));
        if (buffer.Skip(buffer.Length / 2).Any(s => s != 0) ||
            !buffer.Take(buffer.Length / 2).Any(s => s != 0) ||
            buffer.Where((v,i) => i < buffer.Length / 2 && Math.Abs(v - clip.Samples[i] * clip.Gain * 0.25f / 32768f) > 0.000001f).Any())
            throw new Exception("Gain or mid-playback mute failed for " + sound);
    }
    if (AlertAudio.Volume(100,100,true,false) != 0 || AlertAudio.Volume(100,0,false,false) != 0 ||
        AlertAudio.Volume(0,100,false,false) != 0) throw new Exception("Mute");
    Console.WriteLine($"PASS Clips {first} through {SoundsExtensions.Last}, master, effects and mid-stream mute");
}

var gameSettings = DispatchProxy.Create<IGameConfig, Stub>();
if (AlertAudio.ReadVolume(gameSettings) != 0.125f) throw new Exception("Wrong game volume controls");
Stub.Muted = true;
if (AlertAudio.ReadVolume(gameSettings) != 0) throw new Exception("Ignored Sound Effects mute");
Console.WriteLine("PASS Game settings selection, independent of System Sounds");
if (args.Contains("--silent-device"))
{
    using (var other = AlertAudio.OpenPlayer())
    {
        for (int pass = 0; pass < 2; pass++)
        {
            var context = new System.Runtime.Loader.AssemblyLoadContext("AlertProbe" + pass, isCollectible: true);
            try
            {
                context.LoadFromAssemblyPath(typeof(IWaveProvider).Assembly.Location);
                context.LoadFromAssemblyPath(typeof(WasapiPlayer).Assembly.Location);
                var pluginAssembly = context.LoadFromAssemblyPath(typeof(AlertAudio).Assembly.Location);
                var type = pluginAssembly.GetType(typeof(AlertAudio).FullName!, throwOnError: true)!;
                using var device = (IDisposable)type.GetMethod("OpenPlayer", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!;
                if (device is WasapiPlayer) throw new Exception("Audio probe was not isolated");
            }
            finally { context.Unload(); }
        }
    }
    Console.WriteLine("PASS Default endpoint opens in two isolated plugin loads alongside another audio client");
    for (int i = 0; i < 9; i++)
    {
        using var output = AlertAudio.OpenPlayer();
        using var done = new ManualResetEventSlim();
        Exception? failed = null;
        output.PlaybackStopped += (_, e) => { failed = e.Exception; done.Set(); };
        output.Init(new EffectSamples(Clip.Read(i % 2 == 0 ? Sounds.Gem : Sounds.Sound01), () => 0f).ToWaveProvider16());
        output.Play();
        if (i > 0) { Thread.Sleep(20 + i); output.Stop(); }
        if (!done.Wait(5000) || failed != null) throw new Exception("Silent device test failed", failed);
    }
    Console.WriteLine("PASS Silent Windows audio playback, eight interruptions and shutdown");
}

using var isolated = new Scratch();
ImGui.CreateContext();
var io = ImGui.GetIO();
io.DisplaySize = new Vector2(1920, 1080);
io.DeltaTime = 1f / 60;
io.Fonts.Build();
T Mock<T>() where T : class => DispatchProxy.Create<T, Stub>();
Plugin CreatePlugin() => new Plugin(Mock<IDalamudPluginInterface>(), Mock<ICommandManager>(), Mock<IObjectTable>(),
    Mock<IChatGui>(), Mock<ICondition>(), Mock<ITargetManager>(), Mock<INotificationManager>(), Mock<IPluginLog>(), Environment.CurrentDirectory);
using (var plugin = CreatePlugin())
{
    void Frame()
    {
        ImGui.NewFrame();
        plugin.DrawUI();
        ImGui.Render();
    }
    T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(target)!;
    var config = Field<Configuration>(plugin, "configuration");
    var log = Field<ChatLog>(plugin, "chatLog");
    var state = Field<PluginState>(plugin, "pluginState");
    const string player = "Test Example";
    config.MainGroup.PlayerNames.Add(player);
    config.LockParticipants(true, null);
    log.FlushForTests();
    for (int i = 0; i < 100; i++)
        log.Add(player, new ChatEntry(player, i + " " + string.Concat(Enumerable.Repeat("Some long test messages for wrapping. ", 8)), Dalamud.Game.Text.XivChatType.Say, DateTime.UtcNow.AddSeconds(i), false));
    log.FlushForTests();
    state.Visible = false;
    void Command(string cmd, string args) => Stub.Commands[cmd].Handler(cmd, args);
    Command("/wg", "");
    Frame();
    if (!state.Visible) throw new Exception("Main failed");
    Command("/whisperglass", "");
    if (state.Visible) throw new Exception("Toggle failed");
    Command("/wg", "");
    void Measure(string label)
    {
        for (int i = 0; i < 80; i++) Frame();
        double[] values = new double[300];
        for (int i = 0; i < values.Length; i++)
        {
            long start = Stopwatch.GetTimestamp();
            Frame();
            values[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        Array.Sort(values);
        Console.WriteLine($"{label} median {values[149]:F3} p95 {values[284]:F3} rows {log.Drawn}");
    }
    Measure("Main");
    for (uint id = 1; id <= 2; id++)
    {
        var pin = new Configuration.WindowConfiguration();
        pin.PlayerNames.Add(player);
        config.Windows.Add(id, pin);
    }
    Measure("Two pins + main");
    Command("/wg", "history Test");
    void WaitFor(Func<bool> ready)
    {
        var timer = Stopwatch.StartNew();
        while (!ready())
        {
            if (timer.Elapsed.TotalSeconds > 10) throw new TimeoutException("View did not finish loading");
            Frame();
            Thread.Sleep(5);
        }
    }
    var readers = Field<System.Collections.IList>(Field<HistoryWindows>(plugin, "history"), "windows");
    WaitFor(() => readers.Count > 0 && Field<string[]>(readers[0]!, "lines").Length >= 50);
    var historyRows = Field<PageViewport>(readers[0]!, "viewport");
    Require(historyRows.Drawn is > 0 and < 50, "Partial-name history draws only visible rows");
    Measure("Plus history");
    var archive = Field<ArchiveWindow>(plugin, "archive");
    archive.Visible = true;
    const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    typeof(ArchiveWindow).GetField("section", flags)!.SetValue(archive, 1);
    typeof(ArchiveWindow).GetMethod("Search", flags)!.Invoke(archive, [0]);
    WaitFor(() => Field<List<Message>>(archive, "results").Count >= 50);
    Measure("Plus 50 results");
    Command("/wg", "scenes");
    Command("/wg", "perf");
    Command("/wg", "resonance");
    Measure("All");
    void Require(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }
    var viewport = Field<PageViewport>(archive, "viewport");
    Require(viewport.Drawn is > 0 and < 50, "Only visible search results drawn");
    var main = Field<WhisperglassWindow>(plugin, "whisperglassWindow");
    var windows = Field<Dictionary<int, WhisperglassWindow.PerWindowState>>(main, "perWindowState");
    windows[1].Filter = "messages";
    windows[2].Filter = "missing";
    config.Windows[1].Channel = (int)XivChatType.Say;
    config.Windows[2].Channel = (int)XivChatType.Yell;
    config.Windows[1].Unread = 2;
    typeof(WhisperglassWindow).GetField("unreadTarget", flags)!.SetValue(main, (uint)1);
    Frame();
    Require(Field<uint?>(main, "unreadTarget") == null && windows[1].Filter != windows[2].Filter &&
        Field<List<ChatEntry>>(windows[1].View, "visible").Count > 0 &&
        Field<List<ChatEntry>>(windows[2].View, "visible").Count == 0, "Pin filters, channels and unread navigation");
    config.SavePreset("Test", [player], config.Windows[1], "");
    config.LoadPreset(config.Presets["Test"], null, "");
    Require(config.ConversationTarget("Other Example") == null && config.MainGroup.PlayerNames.Contains(player), "Preset holds speakers across target changes");
    config.Searches["Example"] = new Configuration.SavedSearch { Term = "messages" };
    log.Store.SaveNote(player, "sample");
    var scene = log.Store.CreateScene("Test", player);
    log.Recorder.SetChannel(scene, XivChatType.Party, true);
    log.Recorder.SetChannel(scene, XivChatType.Yell, true);
    log.Recorder.Start(scene);
    void Post(XivChatType channel) => log.Add(player, new ChatEntry(player, "example", channel, DateTime.UtcNow, false));
    Post(XivChatType.Party);
    Post(XivChatType.Yell);
    log.Recorder.Pause();
    Post(XivChatType.Yell);
    log.FlushForTests();
    Require(log.Store.Transcript(scene, 0).Count == 2 && log.Rejected == 0, "Party and Yell capture with pause");
    log.RequestContext = Field<List<Message>>(archive, "results")[0].Id;
    WaitFor(() => readers.Count == 2 && Field<string[]>(readers[1]!, "lines").Any(line => line.StartsWith("> ")));
    Console.WriteLine("PASS Context reader highlights the selected message");
    Command("/wg", "profile");
    for (int i = 0; i < 601; i++) Frame();
    Require(Field<string>(Field<Vigil>(plugin, "vigil"), "breakdown").Contains("History"), "Profile restart with window timings");
    var sample = Enumerable.Range(0, 50).Select(i => string.Concat(Enumerable.Repeat("Some wrapped words. ", i % 10 + 1))).ToArray();
    var page = new PageViewport();
    foreach (float scale in new[] { 1f, 1.25f, 1.5f })
    {
        io.FontGlobalScale = scale;
        for (int step = 0; step < 8; step++)
        {
            ImGui.NewFrame();
            ImGui.SetNextWindowSize(new Vector2(345, 325));
            ImGui.Begin("Viewport");
            ImGui.PushTextWrapPos(0);
            if (step == 2) ImGui.SetScrollY(0);
            if (step == 5) ImGui.SetScrollY(ImGui.GetScrollMaxY());
            page.Begin(sample);
            while (page.More)
            {
                var before = ImGui.GetCursorPosY();
                ImGui.TextUnformatted(sample[page.First + page.Drawn]);
                page.Record(before);
            }
            page.End();
            if (step == 4 && page.First != 0) throw new Exception("Top missing");
            ImGui.PopTextWrapPos();
            ImGui.End();
            ImGui.Render();
        }
        Require(page.First > 0 && page.First + page.Drawn == 50, $"Scrolled to last wrapped row at {scale:P0}");
    }
    config.Resonance.FullNameSound = 17;
    config.Resonance.NicknameSound = 19;
    config.Resonance.Keywords.Add(new Keyword { Text = "phrase", Sound = 35 });
    config.SoundAlerts = Sounds.Ring;
    Stub.Serialized = JsonConvert.SerializeObject(config);
}
if (Stub.Commands.Count != 0) throw new Exception("Commands left registered");
using (var reloaded = CreatePlugin())
{
    var log = (ChatLog)typeof(Plugin).GetField("chatLog", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(reloaded)!;
    log.FlushForTests();
    if (log.Store.NoteFor("Test Example") != "sample" || Stub.Restored?.Windows.Count != 2 ||
        Stub.Restored.Searches["Example"].Term != "messages" || !Stub.Restored.Presets.ContainsKey("Test"))
        throw new Exception("Reload failed");
    if (Stub.Restored.Resonance.FullNameSound != 17 || Stub.Restored.Resonance.NicknameSound != 19 ||
        Stub.Restored.Resonance.Keywords.Single().Sound != 35 || Stub.Restored.GetEffectiveAlertSound() != Sounds.Ring)
        throw new Exception("Sound settings lost on reload");
    Console.WriteLine("PASS Custom sound assignments survive reload");
    Console.WriteLine("PASS Reload with pins, notes, presets and saved searches");
}
ImGui.DestroyContext();
Console.WriteLine("OK");

public class Stub : DispatchProxy
{
    internal static readonly Dictionary<string, CommandInfo> Commands = new();
    internal static bool Muted;
    internal static string? Serialized;
    internal static Configuration? Restored;
    private object? player;
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        var type = method!.ReturnType;
        switch (method.Name)
        {
            case "TryGet" when args![0] is SystemConfigOption option:
                args[1] = option switch
                {
                    SystemConfigOption.SoundMaster => 50u,
                    SystemConfigOption.SoundSe => 25u,
                    SystemConfigOption.IsSndMaster => false,
                    SystemConfigOption.IsSndSe => Muted,
                    _ => throw new Exception("Unexpected volume control")
                };
                return true;
            case "GetPluginConfig" when Serialized != null: return Restored = JsonConvert.DeserializeObject<Configuration>(Serialized);
            case "GetPluginConfigDirectory": return Directory.CreateDirectory("config").FullName;
            case "AddHandler": Commands.Add((string)args![0]!, (CommandInfo)args[1]!); return true;
            case "RemoveHandler": return Commands.Remove((string)args![0]!);
            case "get_LocalPlayer": return player ??= Create(type, typeof(Stub));
            case "get_Name": return new Dalamud.Game.Text.SeStringHandling.SeString();
            case "get_UiBuilder": return Create(type, typeof(Stub));
        }
        return type == typeof(void) || !type.IsValueType ? null : Activator.CreateInstance(type);
    }
}
sealed class Scratch : IDisposable
{
    readonly string previous = Environment.CurrentDirectory;
    readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("wg-ui-");
    public Scratch() => Environment.CurrentDirectory = folder.FullName;
    public void Dispose()
    {
        Environment.CurrentDirectory = previous;
        folder.Delete(true);
    }
}
