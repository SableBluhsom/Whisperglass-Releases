using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Whisperglass;

class WhisperglassWindow : IDisposable
{
    internal class PerWindowState {
        internal readonly ParticipantActions Participants = new();
        internal bool Hovered;
        internal string? Target;
        internal readonly string[] Pair = new string[2];
        internal bool Preview;
        internal readonly string[] Single = new string[1];
        internal string PresetName = "";
        internal string Filter = "";
        internal readonly ConversationView View = new();
        internal readonly System.Runtime.CompilerServices.ConditionalWeakTable<ChatEntry, HighlightedLine> Highlights = new();
        internal Action<ChatEntry,string>? Render;
        internal string? lastPlayerNamesString;
        internal bool needsScrolling = true;
    }

    private const int DefaultWidth = 650;
    private const int DefaultHeight = 500;

    private readonly Configuration configuration;
    private readonly IObjectTable objectTable;
    private readonly PluginState pluginState;
    private readonly ITargetManager targetManager;
    private readonly ChatLog chatLog;
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly INotificationManager notificationManager;
    private readonly ConfigWindow configWindow;

    private readonly List<uint> windowIds = new();
    private DateTime? lastChatUpdate;
    private string? lastHoverTarget;
    private DateTime? lastHoverChangeTime;
    private string? lastSettledHoverTarget;
    private DateTime now = DateTime.Now;


    private readonly Dictionary<int, PerWindowState> perWindowState = new();

    public WhisperglassWindow(Configuration configuration, IObjectTable objectTable, PluginState pluginState, ITargetManager targetManager, INotificationManager notificationManager,
        ChatLog chatLog, IDalamudPluginInterface pluginInterface, ConfigWindow configWindow)
    {
        this.configuration = configuration;
        this.objectTable = objectTable;
        this.pluginState = pluginState;
        this.targetManager = targetManager;
        this.chatLog = chatLog;
        this.pluginInterface = pluginInterface;
        this.configWindow = configWindow;
        this.notificationManager = notificationManager;
    }

    private readonly List<string> combined = new();
    private readonly HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource stop = new();
    private Task<string[]>? loadingNames;
    private string[] directory = [];
    private string search = "";
    private List<string> matches = new();
    private int page;
    private bool lookupFailed;

    public void Dispose()
    {
        stop.Cancel();
        try { loadingNames?.GetAwaiter().GetResult(); }
        catch (Exception) { }
        stop.Dispose();
    }

    internal string Self = "";
    private Vector2 mainPosition;
    private uint? unreadTarget;

    public void Draw(Vigil vigil)
    {
        if (!pluginState.Visible)
        {
            return;
        }

        if (objectTable.LocalPlayer == null)
        {
            return;
        }

        if (objectTable.LocalPlayer.StatusFlags.HasFlag(StatusFlags.InCombat))
        {
            return;
        }

        if (configuration.DisplayTimezone == Configuration.TimestampTimezone.Local)
        {
            now = DateTime.Now;
        }
        else
        {
            now = DateTime.UtcNow;
        }


        if (pluginState.MainOpen) DrawWindow(null);
        vigil.MainDone(pluginState.MainOpen);

        windowIds.Clear();
        windowIds.AddRange(configuration.Windows.Keys);

        foreach (var id in windowIds)
        {
            Configuration.WindowConfiguration? windowConfig = configuration.Windows[(uint)id];

            if (windowConfig != null)
            {
                if (windowConfig.visible)
                {
                    DrawWindow(id);
                    vigil.PinDrawn();
                }
                if (!windowConfig.visible)
                {
                    if (unreadTarget == id) unreadTarget = null;
                    configuration.Windows.Remove((uint)id);
                    perWindowState.Remove((int)id);

                    pluginInterface.SavePluginConfig(configuration);
                }
            }
        }
        if (!pluginState.MainOpen && configuration.Windows.Count == 0) pluginState.Visible = false;
    }

    private void DrawWindow(uint? id)
    {
        int idNotNull = id == null ? -1 : (int)(uint)id;

        if (!perWindowState.TryGetValue(idNotNull, out var windowState)) {
            windowState = new PerWindowState();
            perWindowState.Add(idNotNull, windowState);
        }

        Configuration.WindowConfiguration? windowConfig = id == null ? null : configuration.Windows[(uint)id];

        ImGui.SetNextWindowSize(ImGuiHelpers.ScaledVector2(DefaultWidth, DefaultHeight), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(ImGuiHelpers.ScaledVector2(140, 110), new Vector2(float.MaxValue, float.MaxValue));
        var reading = configuration.Reading(windowConfig);


        ICollection<string> playerNames;
        string? targetName;

        if (windowConfig == null)
        {
            targetName = configuration.ParticipantsLocked ? configuration.ConversationTarget(null) :
                windowState.Hovered ? windowState.Target : GetTargetName(configuration.HoverMode);
            var active = configuration.MainSpeakers(windowState.Participants.Follow(targetName), Self,
                windowState.Single, windowState.Pair);
            playerNames = configuration.WithArchived(active, combined, seen);
        }
        else
        {
            targetName = windowState.Hovered ? windowState.Target : GetTargetName(Configuration.HoverModeType.Click);
            playerNames = windowConfig.PlayerNames;
        }

        previewing = windowState.Preview;
        windowState.Preview = false;
        float background = windowConfig == null ? configuration.MainBackground(null) : reading.Opacity;
        if (windowConfig == null && playerNames.Count > 0)
        {
            string primary = configuration.Current(playerNames.First());
            configuration.Styles.TryGetValue(primary, out var selected);
            background = configuration.MainBackground(previewing && primary == editing ? preview : selected);
        }
        if (id is uint pinId)
            ImGui.SetNextWindowPos(mainPosition + ImGuiHelpers.ScaledVector2(36, 36) * (1 + pinId % 5), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowBgAlpha(background);

        var playerNamesString = playerNames.Count == 0 ? "(No target player)" : string.Join(", ", playerNames.Select(configuration.Display));
        if (windowConfig is { Unread: > 0 }) playerNamesString += $" ({windowConfig.Unread} unread)";
        var windowTitle = string.Format("Whisperglass{0}: {1}###Whisperglass{2}", id == null ? "" : "*", playerNamesString, id == null ? "" : id);

        int activeChannel = (windowConfig ?? configuration.MainGroup).Channel;
        if (activeChannel >= 0) windowTitle = $"[{(Dalamud.Game.Text.XivChatType)activeChannel}] " + windowTitle;
        if (id == null && configuration.ParticipantsLocked) windowTitle = "[Fixed] " + windowTitle;
        if (chatLog.Recorder.Active != null) windowTitle = "[REC] " + windowTitle;
        bool locked = id == null ? configuration.MainWindowLocked : windowConfig!.Locked;
        var flags = ImGuiWindowFlags.None;

        if (locked)
        {
            flags = ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove;
        }

        bool visible;
        bool jumpUnread = id.HasValue && id == unreadTarget;
        if (jumpUnread)
        {
            ImGui.SetNextWindowFocus();
            ImGui.SetNextWindowCollapsed(false);
        }

        if (id == null)
        {
            visible = ImGui.Begin(windowTitle, ref pluginState.MainOpen, flags);
            mainPosition = ImGui.GetWindowPos();
        }
        else
        {
            long remaining = windowConfig!.PulseUntil - Environment.TickCount64;
            bool pulse = remaining > 0 && remaining % 1000 > 500;
            if (pulse)
            {
                ImGui.PushStyleColor(ImGuiCol.TitleBg, 0xff904b70u);
                ImGui.PushStyleColor(ImGuiCol.TitleBgActive, 0xff904b70u);
                ImGui.PushStyleColor(ImGuiCol.TitleBgCollapsed, 0xff904b70u);
            }
            visible = ImGui.Begin(windowTitle, ref windowConfig.visible, flags);
            if (pulse) ImGui.PopStyleColor(3);
        }

        windowState.Hovered = ImGui.IsWindowHovered();

        if (visible)
        {
            bool ornament = configuration.UseVesperglass && !configuration.Compact;
            float footer = ImGui.GetFrameHeightWithSpacing() + (ornament ? ImGui.GetTextLineHeightWithSpacing() * 0.5f : 0);
            bool drawContents = ImGui.BeginChild("ScrollRegion", new Vector2(0, -footer));
            ImGui.SetWindowFontScale(reading.Scale);
            if (drawContents && playerNames.Count == 0)
            {
                Vesperglass.Crest(configuration, "Whisperglass");
                ImGui.TextWrapped(id == null && configuration.ParticipantsLocked
                    ? "Participants locked. Use Menu > Participants to add players, or unlock to follow your target."
                    : windowState.Participants.Dismissed != null
                    ? "Select another player or restore the target under Menu > Participants."
                    : id == null ? "Select a player or open History to find someone."
                    : "Use Menu > Participants > Browse archive or add a target.");
            }
            windowState.Hovered = windowState.Hovered || ImGui.IsWindowHovered();

            LinkedList<ChatEntry> log = ChatLog.EmptyList;

            if (drawContents && playerNames.Count > 0)
            {
                log = chatLog.Get(playerNames);

                windowState.View.Draw(log, log.Last?.Value, configuration.JoinPosts,
                    configuration.EnableFilter ? windowState.Filter : "", chatLog, configuration,
                    FormatLine, windowState.Render ??= (entry, term) => ShowMessage(entry, term, windowState),
                    windowState.needsScrolling,
                    channel: activeChannel,
                    unread: jumpUnread ? windowConfig!.Unread : 0);
                if (jumpUnread && (log.Count > 0 || chatLog.Loading == 0)) unreadTarget = null;
                windowState.needsScrolling = false;

                DateTime? chatUpdateTime = log.Last?.Value.Time;
                DateTime? currentLastUpdate = id == null ? lastChatUpdate : windowConfig!.lastUpdate;

                if (!jumpUnread && configuration.Autoscroll
                        && (chatUpdateTime != currentLastUpdate
                                || playerNamesString != windowState.lastPlayerNamesString))
                {
                    windowState.needsScrolling = true;
                }

                if (id == null)
                {
                    lastChatUpdate = chatUpdateTime;
                }
                else
                {
                    windowConfig!.lastUpdate = chatUpdateTime;
                }
            }

            if (jumpUnread && playerNames.Count == 0) unreadTarget = null;
            if (windowConfig != null && !jumpUnread && ImGui.IsWindowHovered() &&
                ImGui.GetScrollMaxY() - ImGui.GetScrollY() < 2) windowConfig.Unread = 0;
            ImGui.SetWindowFontScale(1);
            ImGui.EndChild();
            if (ornament) Vesperglass.Divider();
            Toolbar(windowConfig, windowState, playerNames, targetName, locked, log);
        }

        ImGui.End();

        windowState.lastPlayerNamesString = playerNamesString;

        windowState.Target = targetName;
    }


    private void Toolbar(Configuration.WindowConfiguration? pin, PerWindowState state,
        ICollection<string> names, string? target, bool locked, LinkedList<ChatEntry> log)
    {
        bool filter = configuration.EnableFilter && names.Count != 0;
        float unit = ImGui.GetFontSize();
        float width = ImGui.GetContentRegionAvail().X;
        bool wide = !configuration.Compact && width >= unit * (filter ? 31 : 23);
        bool showHistory = width >= unit * 9;
        bool inlineFilter = filter && width >= unit * 15;
        string scenes = chatLog.Recorder.Active == null ? "Scenes" : "REC##Scenes";
        if (ImGui.Button(filter && !inlineFilter && state.Filter.Length > 0 ? "Menu *" : "Menu"))
            ImGui.OpenPopup("Conversation tools");
        if (ImGui.BeginPopup("Conversation tools"))
        {
            state.Hovered = true;
            if (!wide)
            {
                if (!showHistory)
                {
                    if (ImGui.Button("History")) chatLog.RequestArchive = true;
                    ImGui.SameLine();
                }
                if (ImGui.Button(scenes)) chatLog.RequestScenes = true;
                ConversationButtons(pin, names);
            }
            if (filter && !inlineFilter)
                ImGui.InputTextWithHint("##Filter", "Filter messages", ref state.Filter, 100);
            if (pin == null)
            {
                bool fixedGroup = configuration.ParticipantsLocked;
                if (ImGui.Checkbox("Lock participants", ref fixedGroup))
                {
                    configuration.LockParticipants(fixedGroup, state.Participants.Follow(target));
                    state.Participants.Dismiss(null);
                    pluginInterface.SavePluginConfig(configuration);
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Keep this conversation when changing targets or hovering over players.");
                float opacity = configuration.MainBackground(names.Count == 0 ? null :
                    configuration.Styles.GetValueOrDefault(configuration.Current(names.First())));
                if (ImGui.SliderFloat("Window opacity", ref opacity, 0, 1))
                    configuration.MainGroup.Opacity = Math.Clamp(opacity, 0, 1);
                if (ImGui.IsItemDeactivatedAfterEdit()) pluginInterface.SavePluginConfig(configuration);
                Vesperglass.Help("This overrides every speaker's background in the main window.\nUse character or default opacity to return to individual styles.");
                if (configuration.MainGroup.Opacity.HasValue && ImGui.Button("Use character or default opacity"))
                {
                    configuration.MainGroup.Opacity = null;
                    pluginInterface.SavePluginConfig(configuration);
                }
            }
            ConversationTools(pin,state,names);
            Participants(pin, state, names, target);
            if (names.Count != 0) StyleEditor(names, state);
            if (pin != null)
            {
                if (target != null)
                {
                    bool included = names.Contains(target);
                    if (ImGui.Button((included ? "Remove " : "Add ") + target))
                    {
                        if (included) state.Participants.Remove(configuration, pin, target);
                        else names.Add(target);
                        pluginInterface.SavePluginConfig(configuration);
                    }
                }
                var (opacity, scale) = configuration.Reading(pin);
                bool save = false;
                if (ImGui.SliderFloat("Opacity", ref opacity, 0, 1)) pin.Opacity = opacity;
                save |= ImGui.IsItemDeactivatedAfterEdit();
                if (ImGui.SliderFloat("Text size", ref scale, 0.5f, 3)) pin.FontScale = scale;
                save |= ImGui.IsItemDeactivatedAfterEdit();
                if (ImGui.Button("Use global reading settings"))
                {
                    pin.Opacity = pin.FontScale = null;
                    save = true;
                }
                if (save) pluginInterface.SavePluginConfig(configuration);
            }
            if (names.Count > 0 && ImGui.Button("Copy conversation")) CopyToClipboard(log);
            if (ImGui.Button(locked ? "Unlock window" : "Lock window"))
            {
                if (pin == null) configuration.MainWindowLocked = !locked;
                else pin.Locked = !locked;
                pluginInterface.SavePluginConfig(configuration);
            }
            ImGui.Separator();
            if (ImGui.Button("Settings")) configWindow.Visible = true;
            ImGui.SameLine();
            if (ImGui.Button("Resonance")) chatLog.RequestResonance = true;
            if (chatLog.RequestHistory != null || chatLog.RequestArchive) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
        if (showHistory)
        {
            ImGui.SameLine();
            if (ImGui.Button("History")) chatLog.RequestArchive = true;
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Find a player by name or nickname. Opens read-only history.");
        }
        if (wide)
        {
            ConversationButtons(pin, names);
            ImGui.SameLine();
            if (ImGui.Button(scenes)) chatLog.RequestScenes = true;
        }
        if (inlineFilter)
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##Filter", "Filter messages", ref state.Filter, 100);
        }
    }

    private void ArchivePicker(Configuration.WindowConfiguration? pin, ICollection<string> names)
    {
        const int pageSize = 10;
        if (ImGui.Button("Browse archive"))
        {
            search = "";
            page = 0;
            lookupFailed = false;
            var token = stop.Token;
            loadingNames ??= Task.Run(() => chatLog.Store.ParticipantNames(token), token);
            ImGui.OpenPopup("Archived speakers");
        }
        if (!ImGui.BeginPopup("Archived speakers")) return;
        try
        {
            ImGui.SetNextItemWidth(ImGui.GetFontSize() * 20);
            bool changed = ImGui.InputTextWithHint("##Name", "Name or nickname", ref search, 80);
            if (loadingNames is { IsCompleted: true })
            {
                try { directory = loadingNames.GetAwaiter().GetResult(); }
                catch (Exception) { lookupFailed = true; directory = []; }
                loadingNames = null;
                changed = true;
            }
            if (loadingNames != null) ImGui.TextUnformatted("Reading archived names...");
            else if (lookupFailed) ImGui.TextUnformatted("Could not load names. Reopen to retry.");
            else
            {
                if (changed)
                {
                    matches = ArchiveSpeakers.Match(directory, configuration, search);
                    page = 0;
                }
                if (matches.Count == 0) ImGui.TextUnformatted("No archived players found.");
                int start = page * pageSize;
                for (int i = start; i < Math.Min(matches.Count, start + pageSize); i++)
                {
                    string name = matches[i];
                    if (ImGui.Button("View history##" + name))
                    {
                        chatLog.RequestHistory = name;
                        ImGui.CloseCurrentPopup();
                    }
                    ImGui.SameLine();
                    if (ArchiveSpeakers.Includes(configuration, names, name))
                        ImGui.TextUnformatted("Added");
                    else if (ImGui.Button("Add to chat##archive-" + name) &&
                             ArchiveSpeakers.Add(configuration, pin, names, name, Self))
                        pluginInterface.SavePluginConfig(configuration);
                    ImGui.SameLine();
                    var display = configuration.Display(name);
                    ImGui.TextUnformatted(display == name ? name : $"{display} ({name})");
                }
                if (matches.Count > pageSize)
                {
                    ImGui.TextUnformatted($"Page {page + 1} of {(matches.Count + pageSize - 1) / pageSize}");
                    if (page > 0)
                    {
                        ImGui.SameLine();
                        if (ImGui.Button("Previous")) page--;
                    }
                    if (start + pageSize < matches.Count)
                    {
                        ImGui.SameLine();
                        if (ImGui.Button("Next")) page++;
                    }
                }
            }
            if (ImGui.Button("Done")) ImGui.CloseCurrentPopup();
        }
        finally { ImGui.EndPopup(); }
    }

    private void ConversationTools(Configuration.WindowConfiguration? pin, PerWindowState state, ICollection<string> names)
    {
        var group = pin ?? configuration.MainGroup;
        int channel = group.Channel;
        if (ArchiveWindow.ChannelPicker("View channel",ref channel))
        {
            group.Channel = channel;
            group.Unread = 0;
            state.needsScrolling = true;
            pluginInterface.SavePluginConfig(configuration);
        }
        if (ImGui.CollapsingHeader("Conversation presets"))
        {
            ImGui.TextDisabled("Load replaces speakers and channel in this window.");
            ImGui.InputTextWithHint("##presetName","New preset name",ref state.PresetName,48);
            ImGui.SameLine();
            string label = state.PresetName.Trim();
            ImGui.BeginDisabled(label.Length == 0 || label.Contains('#') || names.Count == 0 || configuration.Presets.ContainsKey(label));
            if (ImGui.Button("Save") && configuration.SavePreset(label,names,pin,Self))
            {
                pluginInterface.SavePluginConfig(configuration);
                state.PresetName = "";
            }
            ImGui.EndDisabled();
            string? forget = null;
            foreach (var pair in configuration.Presets)
            {
                if (ImGui.SmallButton("Forget##preset" + pair.Key)) forget = pair.Key;
                ImGui.SameLine();
                if (ImGui.Selectable(pair.Key + "##loadPreset"))
                {
                    configuration.LoadPreset(pair.Value,pin,Self);
                    state.Participants.Clear();
                    state.Filter = "";
                    state.needsScrolling = true;
                    pluginInterface.SavePluginConfig(configuration);
                }
            }
            if (forget != null)
            {
                configuration.Presets.Remove(forget);
                pluginInterface.SavePluginConfig(configuration);
            }
        }
        if (configuration.Windows.Count > 0 && ImGui.CollapsingHeader("Unread conversations"))
        {
            bool any = false;
            foreach (var pair in configuration.Windows)
            {
                var window = pair.Value;
                if (window.Unread < 1) continue;
                any = true;
                var title = string.Join(", ",window.PlayerNames.Select(configuration.Display));
                if (ImGui.Selectable($"{window.Unread} unread | {title}##jump{pair.Key}"))
                    unreadTarget = pair.Key;
            }
            if (!any) ImGui.TextDisabled("No unread conversations.");
        }
    }

    private void Participants(Configuration.WindowConfiguration? pin, PerWindowState state,
        ICollection<string> names, string? target)
    {
        if (!ImGui.CollapsingHeader("Participants")) return;
        var actions = state.Participants;
        ArchivePicker(pin, names);
        ImGui.TextUnformatted("Only this window changes. History is kept.");
        string? remove = null;
        foreach (string name in names)
        {
            if (ImGui.SmallButton("History##member-" + name)) chatLog.RequestHistory = name;
            ImGui.SameLine();
            if (ImGui.Button("Remove##participant-" + name)) remove = name;
            ImGui.SameLine();
            string display = configuration.Display(name);
            ImGui.TextUnformatted(display == name ? name : $"{display} ({name})");
        }
        var group = pin ?? configuration.MainGroup;
        bool save = false;
        if (remove != null)
        {
            save = actions.Remove(configuration, group, remove);
            if (pin == null)
            {
                if (remove == target)
                {
                    if (configuration.ParticipantsLocked)
                    {
                        configuration.LockedTarget = null;
                        save = true;
                    }
                    else actions.Dismiss(target);
                }
                if (configuration.IncludeSelf && configuration.Current(remove) == configuration.Current(Self))
                {
                    configuration.IncludeSelf = false;
                    save = true;
                }
            }
        }
        if (actions.Removed is string previous && ImGui.Button("Undo removal of " + previous))
            save |= actions.Restore(group);
        if (save) pluginInterface.SavePluginConfig(configuration);
        if (actions.Dismissed is string hidden && ImGui.Button("Restore " + hidden))
            actions.Dismiss(null);
        ImGui.Separator();
    }

    private void ConversationButtons(Configuration.WindowConfiguration? pin, ICollection<string> names)
    {

        ImGui.SameLine();
        if (pin == null)
        {
            if (names.Count != 0)
            {
                if (ImGui.Button("+")) Pin(names);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Pin this conversation in a new window");
                ImGui.SameLine();
            }
            if (ImGui.Button(configuration.IncludeSelf ? "- Me" : "+ Me"))
            {
                configuration.IncludeSelf = !configuration.IncludeSelf;
                pluginInterface.SavePluginConfig(configuration);
            }
        }
        else if (ImGui.Button(pin.PlayerNames.Contains(Self) ? "- Me" : "+ Me") && pin.ToggleSelf(Self))
            pluginInterface.SavePluginConfig(configuration);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Add or remove yourself in this window");
    }

    private void Pin(ICollection<string> names)
    {
        var speakers = new SortedSet<string>(names);
        configuration.Windows.Add(configuration.NextWindowId++, new Configuration.WindowConfiguration
        {
            PlayerNames = speakers
        });
        pluginInterface.SavePluginConfig(configuration);
    }

    private string? GetTargetName(Configuration.HoverModeType hoverMode)
    {
        IGameObject? target = null;

        if (hoverMode == Configuration.HoverModeType.Joint)
        {
            target = targetManager.Target;
            if (IsValidPlayer(target))
            {
                return target?.Name?.ToString();
            }
        }

        if (hoverMode == Configuration.HoverModeType.MouseOver || hoverMode == Configuration.HoverModeType.Joint)
        {
            target = targetManager.MouseOverTarget;
            string? name = IsValidPlayer(target) ? target!.Name.ToString() : null;

            if (configuration.HoverDelay == 0)
            {
                if (name != null)
                {
                    return name;
                }
            }
            else
            {
                if (name != lastHoverTarget)
                {
                    lastHoverTarget = name;
                    lastHoverChangeTime = DateTime.Now;
                }

                if (lastHoverChangeTime != null && lastSettledHoverTarget != lastHoverTarget)
                {
                    TimeSpan timeSinceLastHoverChange = DateTime.Now.Subtract((DateTime)lastHoverChangeTime);

                    if (timeSinceLastHoverChange.TotalSeconds >= configuration.HoverDelay)
                    {
                        lastSettledHoverTarget = lastHoverTarget;
                    }
                }

                if (lastSettledHoverTarget != null)
                {
                    return lastSettledHoverTarget;
                }
            }            
        }

        target = targetManager.Target;
        return IsValidPlayer(target) ? target?.Name?.ToString() : null;
    }

    private static bool IsValidPlayer(IGameObject? obj)
    {
        return obj != null && obj.ObjectKind == ObjectKind.Pc;
    }

    private string nickname = "";
    private Vector3 tint;
    private string editing = "";
    private readonly Configuration.Style preview = new();
    private bool previewing;
    private bool customBackground;
    private float backgroundOpacity;

    private void LoadStyle(string name)
    {
        editing = name;
        configuration.Styles.TryGetValue(name, out var style);
        nickname = style?.Nickname ?? "";
        preview.Brightness = style?.Brightness ?? 0;
        customBackground = style?.BackgroundOpacity != null;
        backgroundOpacity = style?.Background(configuration.Opacity) ?? configuration.Opacity;
        var color = style?.Color ?? 0xfff9aff0;
        tint = new Vector3(color & 255, (color >> 8) & 255, (color >> 16) & 255) / 255;
    }

    private void StyleEditor(ICollection<string> names, PerWindowState state)
    {
        if (ImGui.Button("Style"))
        {
            LoadStyle(configuration.Current(names.First()));
            ImGui.OpenPopup("Character style");
        }
        if (!ImGui.BeginPopup("Character style")) return;
        if (names.Count > 1)
        {
            if (ImGui.BeginCombo("Speaker", editing))
            {
                foreach (var name in names)
                {
                    string speaker = configuration.Current(name);
                    if (ImGui.Selectable(name, speaker == editing) && speaker != editing)
                        LoadStyle(speaker);
                }
                ImGui.EndCombo();
            }
            ImGui.TextUnformatted("Apply edits before switching speakers.");
        }
        else ImGui.TextUnformatted(editing);
        ImGui.InputText("Nickname", ref nickname, 48);
        ImGui.ColorEdit3("Colour", ref tint);
        float brightness = preview.Brightness;
        if (ImGui.SliderFloat("Brightness", ref brightness, 0, 1))
            preview.Brightness = Math.Clamp(brightness, 0, 1);
        if (configuration.MainGroup.Opacity.HasValue)
            ImGui.TextUnformatted("Menu > Window opacity overrides character backgrounds.");
        ImGui.Checkbox("Custom main window background", ref customBackground);
        if (customBackground) ImGui.SliderFloat("Opacity", ref backgroundOpacity, 0, 1);
        preview.BackgroundOpacity = customBackground ? backgroundOpacity : null;
        preview.Color = ImGui.ColorConvertFloat4ToU32(new Vector4(tint, 1));
        state.Preview = true;
        ImGui.PushStyleColor(ImGuiCol.Text, preview.ReadableColor);
        ImGui.TextUnformatted("Sample message");
        ImGui.PopStyleColor();
        if (ImGui.Button("Apply"))
        {
            chatLog.InvalidateLayout();
            configuration.Styles[editing] = new Configuration.Style {
                Nickname = nickname.Trim().Replace("#", ""),
                Color = preview.Color,
                Brightness = preview.Brightness,
                BackgroundOpacity = preview.BackgroundOpacity
            };
            pluginInterface.SavePluginConfig(configuration);
            if (names.Count == 1) ImGui.CloseCurrentPopup();
            else LoadStyle(editing);
        }
        ImGui.SameLine();
        if (ImGui.Button("Reset"))
        {
            state.Preview = false;
            configuration.Styles.Remove(editing);
            chatLog.InvalidateLayout();
            pluginInterface.SavePluginConfig(configuration);
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (ImGui.Button(names.Count > 1 ? "Done" : "Cancel"))
        {
            state.Preview = false;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    private string FormatLine(ChatEntry e)
    {
        string name = configuration.Display(e.Sender);
        var key = (name, configuration.ShowTimestamps, configuration.DisplayTimezone, now.Date);
        if (e.Formatted == null || e.FormatKey != key)
        {
            string prefix = GetPrefix(e);
            e.Formatted = prefix + e.Format(name);
            e.PrefixLength = prefix.Length;
            e.FormatKey = key;
        }
        return e.Formatted;
    }

    private void ShowMessage(ChatEntry entry, string filterText, PerWindowState state)
    {
        var type = entry.Type;

        if (!configuration.AllowedChatTypes.Contains(type))
        {
            return;
        }

        string full = FormatLine(entry);
        var speaker = configuration.Current(entry.Sender);
        configuration.Styles.TryGetValue(speaker, out var style);
        if (previewing && speaker == editing) style = preview;

        chatLog.Signals.Analyze(entry);
        uint alpha = entry.FromLog ? style?.HistoryAlpha ?? 0xa0u : 0xffu;
        var lineColor = style?.Color is > 0 ? style.ReadableColor : configuration.GetChatColor(type);
        if (configuration.Resonance.Contacts.TryGetValue(speaker,out var contact) && contact.Priority)
            lineColor = configuration.Resonance.NameColor;
        if (entry.Ooc && configuration.Resonance.OocTint) lineColor = configuration.Resonance.OocColor;
        ImGui.PushStyleColor(ImGuiCol.Text, (lineColor & 0xffffff) | (alpha << 24));

        if (filterText.Length > 0 || entry.Marks != null)
            state.Highlights.GetOrCreateValue(entry).Draw(full, entry, filterText, entry.PrefixLength);
        else
        {
            ImGui.PushTextWrapPos(0);
            ImGui.TextUnformatted(full);
            ImGui.PopTextWrapPos();
        }
        ImGui.PopStyleColor();
    }

    private void CopyToClipboard(ICollection<ChatEntry> chatEntries)
    {
        var text = string.Join("", chatEntries.Select(entry => GetPrefix(entry) + entry.ToString() + "\n"));
        ImGui.SetClipboardText(text);
        notificationManager.AddNotification(new Notification()
        {
            Content = "Chat log copied to clipboard.",
            Title = "Whisperglass",
        });
    }

    private string GetPrefix(ChatEntry entry)
    {
        if (configuration.ShowTimestamps == Configuration.TimestampType.Off)
        {
            return "";
        }
        else
        {
            DateTime time = entry.Time;

            if (configuration.DisplayTimezone == Configuration.TimestampTimezone.Local)
            {
                time = time.ToLocalTime();
            }

            string timestamp;

            if (now.Date.Equals(time.Date))
            {
                timestamp = configuration.ShowTimestamps switch
                {
                    Configuration.TimestampType.Use12Hour => time.ToString("h:mm tt"),
                    Configuration.TimestampType.Use24Hour => time.ToString("H:mm"),
                    _ => time.ToShortTimeString(),
                };
            } else {
                timestamp = configuration.ShowTimestamps switch
                {
                    Configuration.TimestampType.Use12Hour => time.ToString("yyyy-MM-dd h:mm tt"),
                    Configuration.TimestampType.Use24Hour => time.ToString("yyyy-MM-dd H:mm"),
                    _ => time.ToShortDateString() + " " + time.ToShortTimeString(),
                };
            }

            return string.Format("[{0}] ", timestamp);
        }
    }
}
