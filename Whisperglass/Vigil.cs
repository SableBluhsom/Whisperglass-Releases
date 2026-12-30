using System;
using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Whisperglass;

internal sealed class Vigil(ChatLog log, Configuration config, IDalamudPluginInterface host, IPluginLog logger)
{
    internal bool Visible;
    private bool reported;
    private long lastSlow;
    private int slowCount;
    private long chatEnd, settingsEnd, archiveEnd, historyEnd, scenesEnd, resonanceEnd;
    private long chatStart, mainEnd;
    private int pinCount, mainCount;
    internal void ChatStart()
    {
        pinCount = mainCount = 0;
        mainEnd = chatStart = Stopwatch.GetTimestamp();
    }
    internal void MainDone(bool open)
    {
        mainCount = open ? 1 : 0;
        mainEnd = Stopwatch.GetTimestamp();
    }
    internal void PinDrawn() => pinCount++;
    internal void ChatDone()
    {
        chatEnd = Stopwatch.GetTimestamp();
        if (mainCount == 0 && pinCount == 0) mainEnd = chatEnd;
    }

    private readonly double[] timings = new double[300];
    private int sampled, mainFrames, pinFrames, rows;
    private double queueCost, mainCost, pinCost, otherCost;
    private long mainTicks, pinTicks;
    private double mainMean, pinMean;
    private int pins;
    private string summary = "Collecting draw samples...";

    private long settings, archive, history, scenes, alerts, diagnostics;
    private string breakdown = "";

    internal void Restart()
    {
        sampled = 0;
        breakdown = "";
        summary = "Collecting draw samples...";
        ResetTotals();
    }

    private void ResetTotals()
    {
        mainFrames = pinFrames = rows = 0;
        queueCost = mainCost = pinCost = otherCost = 0;
        settings = archive = history = scenes = alerts = diagnostics = 0;
    }

    private void Profile(long start, long now, double ms)
    {
        if (sampled >= 600) return;
        timings[sampled++ % 300] = ms;
        mainFrames += mainCount;
        pinFrames += pinCount;
        rows += log.Drawn;
        queueCost += Stopwatch.GetElapsedTime(start, chatStart).TotalMilliseconds;
        mainCost += Stopwatch.GetElapsedTime(chatStart, mainEnd).TotalMilliseconds;
        pinCost += Stopwatch.GetElapsedTime(mainEnd, chatEnd).TotalMilliseconds;
        otherCost += Stopwatch.GetElapsedTime(chatEnd, now).TotalMilliseconds;
        settings += settingsEnd - chatEnd;
        archive += archiveEnd - settingsEnd;
        history += historyEnd - archiveEnd;
        scenes += scenesEnd - historyEnd;
        alerts += resonanceEnd - scenesEnd;
        diagnostics += now - resonanceEnd;
        if (sampled % 300 != 0) return;
        double Mean(long ticks) => ticks * 1000d / Stopwatch.Frequency / 300;
        breakdown = $"Mean ms | Settings {Mean(settings):F3}  Archive {Mean(archive):F3}  History {Mean(history):F3}  Scenes {Mean(scenes):F3}  Alerts {Mean(alerts):F3}  Diagnostics {Mean(diagnostics):F3}";
        Array.Sort(timings);
        summary = $"Frames {sampled-299}-{sampled}   Median {timings[149]:F3} ms   p95 {timings[284]:F3} ms";
        logger.Information($"Whisperglass profile: {summary}, peak {timings[299]:F3} ms, mean ms/frame setup {queueCost/300:F3}, main {mainCost/300:F3} ({mainFrames} draws), pins {pinCost/300:F3} ({pinFrames} draws), other {otherCost/300:F3}, rows {rows}. {breakdown}");
        ResetTotals();
    }
    internal void SettingsDone() => settingsEnd = Stopwatch.GetTimestamp();
    internal void ArchiveDone() => archiveEnd = Stopwatch.GetTimestamp();
    internal void HistoryDone() => historyEnd = Stopwatch.GetTimestamp();
    internal void ResonanceDone() => resonanceEnd = Stopwatch.GetTimestamp();
    internal void ScenesDone() => scenesEnd = Stopwatch.GetTimestamp();
    private int samples, populated;
    private double startupMs, sampleTotal, samplePeak;
    private int characters = config.CharacterLimit, messages = config.BufferLimit;
    private long frames, last = Stopwatch.GetTimestamp();
    private double cost, peak, average, maximum;
    private long slow, heapMiB;
    private string? selectedBackup;
    private float budget = (float)config.ResultBudget;

    private void ProtectionPanel()
    {
        if (!ImGui.CollapsingHeader("The Eternal Vigil | Backups and recovery")) return;
        bool daily = config.DailyBackups;
        if (ImGui.Checkbox("Daily local backups (keep three)", ref daily))
        {
            config.DailyBackups = daily;
            host.SavePluginConfig(config);
            if (daily) log.Maintain(ChatLog.Operation.Automatic);
        }
        Vesperglass.Help("While Whisperglass is running, it checks for a daily backup at load and hourly.\nOnly the newest three daily copies are kept. Manual backups stay until you remove them.");
        ImGui.TextWrapped("Private local copies include chat history, notes and scenes. Manual backups are kept until you remove them.");
        ImGui.TextWrapped(log.BackupStatus);
        var available = log.Backups;
        if (selectedBackup == null || Array.IndexOf(available, selectedBackup) < 0)
            selectedBackup = available.Length == 0 ? null : available[0];
        ImGui.BeginDisabled(log.Busy);
        if (log.Ready && ImGui.Button("Back up now")) log.Maintain(ChatLog.Operation.Backup);
        if (selectedBackup != null)
        {
            if (ImGui.BeginCombo("Backup (UTC)", System.IO.Path.GetFileName(selectedBackup)))
            {
                foreach (var path in available)
                    if (ImGui.Selectable(System.IO.Path.GetFileName(path), selectedBackup == path)) selectedBackup = path;
                ImGui.EndCombo();
            }
            if (ImGui.Button("Verify backup")) log.Maintain(ChatLog.Operation.Verify, selectedBackup);
            ImGui.SameLine();
            if (ImGui.Button("Recover separate copy")) log.Maintain(ChatLog.Operation.Recover, selectedBackup);
            Vesperglass.Help("The selected backup is checked and copied to a new Recovered folder.\nYour active archive stays in use. Recovery does not merge or replace it.");
            ImGui.TextWrapped("Recovery writes to a new folder beside your archive. Your current database stays in place.");
        }
        ImGui.EndDisabled();
    }
    private int drawn, available;

    internal void Begin() => log.Drawn = log.Available = 0;

    internal void End(long start)
    {
        var now = Stopwatch.GetTimestamp();
        double ms = Stopwatch.GetElapsedTime(start, now).TotalMilliseconds;
        if (samples > 0 && sampled < 600) Profile(start, now, ms);
        if (samples < 301)
        {
            if (samples == 0) startupMs = ms;
            else
            {
                sampleTotal += ms;
                samplePeak = Math.Max(samplePeak,ms);
                if (log.Drawn > 0) populated++;
            }
            if (++samples == 301)
            {
                string line = $"Whisperglass Vigil: first draw {startupMs:F3} ms; next 300 mean {sampleTotal/300:F3} ms, peak {samplePeak:F3} ms, populated {populated}, storage ready {log.Ready}, rejected {log.Rejected}.";
                logger.Information(line);
            }
        }
        if (ms >= 50 && samples > 1 && slowCount < 10 &&
            (lastSlow == 0 || Stopwatch.GetElapsedTime(lastSlow,now).TotalSeconds > 30))
        {
            lastSlow = now;
            slowCount++;
            double Part(long left, long right) => Stopwatch.GetElapsedTime(left,right).TotalMilliseconds;
            logger.Information($"Whisperglass timing (ms): chat and queue {Part(start,chatEnd):F2}, settings {Part(chatEnd,settingsEnd):F2}, archive {Part(settingsEnd,archiveEnd):F2}, history {Part(archiveEnd,historyEnd):F2}, scenes {Part(historyEnd,scenesEnd):F2}, alerts {Part(scenesEnd,resonanceEnd):F2}, diagnostics {Part(resonanceEnd,now):F2}.");
        }
        mainTicks += mainEnd - chatStart;
        pinTicks += chatEnd - mainEnd;
        frames++;
        cost += ms;
        peak = Math.Max(peak, ms);
        if (ms > 16.67) slow++;
        if (Stopwatch.GetElapsedTime(last, now).TotalSeconds >= 1)
        {
            if (Visible) heapMiB = GC.GetTotalMemory(false) / 1048576;
            mainMean = 1000d * mainTicks / Stopwatch.Frequency / frames;
            pinMean = 1000d * pinTicks / Stopwatch.Frequency / frames;
            mainTicks = pinTicks = 0;
            pins = pinCount;
            average = cost / frames;
            maximum = peak;
            drawn = log.Drawn;
            available = log.Available;
            frames = 0;
            peak = cost = 0;
            last = now;
        }
    }

    internal void Draw()
    {
        if (!reported && log.WriteFailed) { Visible = true; reported = true; }
        if (!Visible) return;
        ImGui.SetNextWindowSize(new Vector2(590, 560), ImGuiCond.FirstUseEver);
        bool open = ImGui.Begin("Whisperglass | The Silent Vigil###WhisperglassPerformance", ref Visible);
        try
        {
            if (!open) return;
            Vesperglass.Crest(config, "The Silent Vigil");
            ProtectionPanel();
            ImGui.TextUnformatted("Plugin draw time   /   previous second");
            ImGui.TextUnformatted($"Average {average:F3} ms     Peak {maximum:F3} ms     Over 16.67 ms since load: {slow}");
            ImGui.TextUnformatted($"Main {mainMean:F3} ms     Pins ({pins}) {pinMean:F3} ms");
            ImGui.TextUnformatted(summary);
            if (breakdown.Length > 0) ImGui.TextWrapped(breakdown);
            if (ImGui.SmallButton("Sample 600 frames")) Restart();
            ImGui.TextUnformatted($"Conversation and scene rows drawn: {drawn} of {available}");
            ImGui.Separator();
            ImGui.TextUnformatted($"Archive: {(log.Ready ? "open" : log.WriteFailed ? "unavailable" : "opening")}   Pending: {log.Pending}   Peak: {log.Peak}   Results: {log.Waiting}");
            ImGui.TextUnformatted($"History loads: {log.Loading}     Group rebuilds: {log.Merges}");
            ImGui.TextUnformatted($"Live writes completed: {log.Completed}     Rejected: {log.Rejected}");
            if (log.Failure != null) ImGui.TextUnformatted("Archive error: " + log.Failure);
            ImGui.Separator();
            ImGui.TextUnformatted($"Resonance   |   {log.Signals.Count} incoming events, {config.Resonance.Keywords.Count} keyword rules");
            ImGui.TextUnformatted($"Cached characters: {log.Buffered} / {config.CharacterLimit}");
            ImGui.TextUnformatted($"Shared .NET heap (all plugins): {heapMiB} MiB");
            ImGui.SetNextItemWidth(165);
            ImGui.SliderFloat("Archive results per frame (ms)", ref budget, 0.1f, 2);
            ImGui.TextWrapped("Soft limit between completed jobs. Lower values can delay history updates.");
            ImGui.SetNextItemWidth(165);
            ImGui.InputInt("Character limit (16-200)", ref characters);
            ImGui.SetNextItemWidth(165);
            ImGui.InputInt("Messages per character (25-500)", ref messages);
            ImGui.TextUnformatted("Lower limits can evict session-only chat. Saved history is kept.");
            if (ImGui.Button("Apply limits"))
            {
                config.ResultBudgetMs = Math.Clamp(budget,0.1f,2);
                budget = (float)config.ResultBudget;
                if (characters != config.CharacterLimit || messages != config.BufferLimit)
                    log.Resize(characters,messages);
                characters = config.CharacterLimit;
                messages = config.BufferLimit;
                host.SavePluginConfig(config);
            }
            ImGui.SameLine();
            if (ImGui.Button("Default values")) { characters = 100; messages = 300; budget = 0.55f; }
        }
        finally { ImGui.End(); }
    }
}
