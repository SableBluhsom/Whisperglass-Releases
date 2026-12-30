using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Whisperglass;

public sealed class Plugin : IDalamudPlugin
{
    public string Name => "Whisperglass";

    private const string commandName = "/whisperglass";

    private readonly ICommandManager commandManager;
    private readonly WhisperglassWindow whisperglassWindow;
    private readonly ConfigWindow configWindow;
    private readonly ChatListener chatListener;
    private readonly ChatLog chatLog;
    private readonly Configuration configuration;
    private readonly PluginState pluginState;

    private readonly IDalamudPluginInterface host;
    private readonly ArchiveWindow archive;
    private readonly HistoryWindows history;
    private readonly SceneWindow scenes;
    private readonly Vigil vigil;
    private readonly SeFunctions.AlertAudio audio;
    private readonly ResonanceWindow resonance;
    private readonly IObjectTable players;
    private uint localId;

    private void OpenSettings() => configWindow.Visible = true;
    private void OpenMain() => pluginState.Visible = true;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IObjectTable objectTable,
        IChatGui chatGui,
        ICondition condition,
        ITargetManager targetManager,
        INotificationManager notificationManager,
        IPluginLog pluginLog, IGameConfig settings, IFramework framework)
        : this(pluginInterface, commandManager, objectTable, chatGui, condition, targetManager,
            notificationManager, pluginLog, System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments), settings, framework) { }

    internal Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IObjectTable objectTable,
        IChatGui chatGui,
        ICondition condition,
        ITargetManager targetManager,
        INotificationManager notificationManager,
        IPluginLog pluginLog, string documents, IGameConfig? settings = null, IFramework? framework = null)
    {
        host = pluginInterface;
        configuration = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        pluginState = new PluginState
        {
            Visible = configuration.ShowOnStart
        };

        var folder = System.IO.Path.Combine(documents, "Whisperglass Logs");
        chatLog = new ChatLog(configuration, folder, pluginLog, pluginInterface.GetPluginConfigDirectory());
        players = objectTable;
        audio = new(settings, framework, pluginLog);
        resonance = new ResonanceWindow(chatLog, configuration, host, targetManager, audio);
        vigil = new Vigil(chatLog, configuration, host, pluginLog);
        scenes = new SceneWindow(chatLog, configuration, host, objectTable, targetManager, audio);
        history = new HistoryWindows(chatLog, configuration);
        archive = new ArchiveWindow(configuration, chatLog, host, pluginLog);
        configWindow = new ConfigWindow(configuration, chatLog, pluginInterface, audio);
        whisperglassWindow = new WhisperglassWindow(configuration, objectTable, pluginState, targetManager, notificationManager, chatLog, pluginInterface, configWindow);
        chatListener = new ChatListener(configuration, pluginState, objectTable, chatGui, chatLog, targetManager, condition, notificationManager, audio);

        this.commandManager = commandManager;
        this.commandManager.AddHandler(commandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Toggles the Whisperglass window."
        });

        commandManager.AddHandler("/wg", new CommandInfo(OnCommand) { HelpMessage = "Use /wg history [name], /wg scenes, /wg archive, /wg resonance /wg perf or /wg profile." });
        pluginInterface.UiBuilder.Draw += DrawUI;
        pluginInterface.UiBuilder.OpenConfigUi += OpenSettings;
        pluginInterface.UiBuilder.OpenMainUi += OpenMain;
    }

    public void Dispose()
    {
        whisperglassWindow.Dispose();
        configWindow.Dispose();
        commandManager.RemoveHandler(commandName);
        commandManager.RemoveHandler("/wg");
        chatListener.Dispose();
        audio.Dispose();
        host.UiBuilder.Draw -= DrawUI;
        host.UiBuilder.OpenConfigUi -= OpenSettings;
        host.UiBuilder.OpenMainUi -= OpenMain;
        resonance.Flush();
        history.Dispose();
        archive.Dispose();
        chatLog.Dispose();
    }

    private void OnCommand(string command, string args)
    {
        if (args.Trim().Equals("resonance", System.StringComparison.OrdinalIgnoreCase))
        {
            resonance.Visible = !resonance.Visible;
            return;
        }
        if (args.Trim().Equals("profile", System.StringComparison.OrdinalIgnoreCase))
        {
            vigil.Restart();
            return;
        }
        if (args.Trim().Equals("perf", System.StringComparison.OrdinalIgnoreCase))
        {
            vigil.Visible = !vigil.Visible;
            return;
        }
        if (args.Trim().Equals("scenes", System.StringComparison.OrdinalIgnoreCase))
        {
            scenes.Visible = !scenes.Visible;
            return;
        }
        var input = args.Trim();
        if (input.Equals("history", System.StringComparison.OrdinalIgnoreCase) ||
            input.StartsWith("history ", System.StringComparison.OrdinalIgnoreCase))
        {
            archive.OpenHistory(input[7..].Trim());
            return;
        }
        if (args.Trim().Equals("archive", System.StringComparison.OrdinalIgnoreCase))
        {
            if (archive.Visible) archive.Visible = false;
            else archive.OpenHistory();
            return;
        }
        pluginState.Visible = !pluginState.Visible || !pluginState.MainOpen;
    }

    internal void DrawUI()
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        vigil.Begin();
        var player = players.LocalPlayer;
        uint id = player?.EntityId ?? 0;
        if (id != localId)
        {
            localId = id;
            whisperglassWindow.Self = player?.Name.TextValue ?? "";
            chatLog.Signals.ChangePlayer(whisperglassWindow.Self);
            chatLog.InvalidateLayout();
        }
        chatLog.Pump();
        using var theme = new Vesperglass(configuration.UseVesperglass &&
            (pluginState.Visible || history.Visible || configWindow.Visible || archive.Visible || scenes.Visible ||
             resonance.Visible || vigil.Visible || chatLog.RequestArchive || chatLog.RequestScenes || chatLog.RequestResonance));
        vigil.ChatStart();
        whisperglassWindow.Draw(vigil);
        vigil.ChatDone();
        configWindow.Draw();
        vigil.SettingsDone();
        if (chatLog.RequestArchive) { archive.OpenHistory(); chatLog.RequestArchive = false; }
        archive.Draw();
        vigil.ArchiveDone();
        history.Draw();
        vigil.HistoryDone();
        if (chatLog.RequestScenes) { scenes.Visible = true; chatLog.RequestScenes = false; }
        scenes.Draw();
        vigil.ScenesDone();
        if (chatLog.RequestResonance) { resonance.Visible = true; chatLog.RequestResonance = false; }
        resonance.Draw();
        vigil.ResonanceDone();
        vigil.Draw();
        vigil.End(start);
    }
}
