using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface.Utility;
using Dalamud.Plugin;
using Dalamud.Utility;

using Whisperglass.SeFunctions;

namespace Whisperglass;

class ConfigWindow : IDisposable
{
    private readonly Sounds[] ValidSounds =
        ((Sounds[])Enum.GetValues(typeof(Sounds))).Where(s => s != Sounds.Unknown).ToArray();


    internal class ChannelEntry
    {
        internal readonly string name;
        internal readonly XivChatType type;
        internal bool enabled;
        internal Vector3 color;

        internal ChannelEntry(XivChatType type, string name)
        {
            this.name = name;
            this.type = type;
        }

        public override bool Equals(object? obj)
        {
            return obj is ChannelEntry entry &&
                   name == entry.name &&
                   type == entry.type &&
                   enabled == entry.enabled &&
                   color == entry.color;
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(name, type, enabled, color);
        }
    }

    internal static Vector3 ToVector3(uint color)
    {
        var color4 = ImGui.ColorConvertU32ToFloat4(color);
        return new Vector3(color4.X, color4.Y, color4.Z);
    }

    internal class LocalConfiguration
    {
        private readonly Configuration configuration;

        internal float opacity;
        internal float fontScale;
        internal uint hoverDelay;
        internal bool enableFilter;
        internal bool showOnStart;
        internal int showTimestamps;
        internal int displayTimezone;
        internal Sounds soundAlert;
        internal bool autoscroll;
        internal int hoverMode;
        internal bool enableLogging;
        internal IList<ChannelEntry> channels;

        internal LocalConfiguration(Configuration configuration)
        {
            this.configuration = configuration;
            opacity = configuration.Opacity;
            fontScale = configuration.FontScale;
            hoverDelay = configuration.HoverDelay;
            enableFilter = configuration.EnableFilter;
            showOnStart = configuration.ShowOnStart;
            showTimestamps = (int)configuration.ShowTimestamps;
            displayTimezone = (int)configuration.DisplayTimezone;
            soundAlert = configuration.GetEffectiveAlertSound();
            autoscroll = configuration.Autoscroll;
            hoverMode = (int)configuration.HoverMode;
            enableLogging = configuration.EnableLogging;

            channels = new List<ChannelEntry>
            {
                new(XivChatType.Say, "Say"),
                new(XivChatType.TellIncoming, "Tell"),
                new(XivChatType.CustomEmote, "Emote"),
                new(XivChatType.Shout, "Shout"),
                new(XivChatType.Yell, "Yell"),
                new(XivChatType.Party, "Party"),
                new(XivChatType.Alliance, "Alliance"),
                new(XivChatType.FreeCompany, "Free Company"),
                new(XivChatType.Ls1, "Linkshell"),
                new(XivChatType.CrossLinkShell1, "Cross-World Linkshell"),
            };

            foreach (var channel in channels)
            {
                channel.enabled = configuration.AllowedChatTypes.Contains(channel.type);

                if (!configuration.ChatColors.TryGetValue(channel.type, out uint intColor))
                {
                    configuration.ChatColors[channel.type] = intColor = Configuration.DefaultChatColors[channel.type];
                }

                channel.color = ToVector3(configuration.ChatColors[channel.type]);
            }
        }

        internal bool IsChanged()
        {
            if (opacity != configuration.Opacity || fontScale != configuration.FontScale ||
                hoverDelay != configuration.HoverDelay || enableFilter != configuration.EnableFilter ||
                showOnStart != configuration.ShowOnStart || showTimestamps != (int)configuration.ShowTimestamps ||
                displayTimezone != (int)configuration.DisplayTimezone || soundAlert != configuration.GetEffectiveAlertSound() ||
                autoscroll != configuration.Autoscroll || hoverMode != (int)configuration.HoverMode ||
                enableLogging != configuration.EnableLogging) return true;
            foreach (var channel in channels)
                if (channel.enabled != configuration.AllowedChatTypes.Contains(channel.type) ||
                    ImGui.ColorConvertFloat4ToU32(new Vector4(channel.color,1)) != configuration.ChatColors[channel.type])
                    return true;
            return false;
        }

        public override bool Equals(object? obj)
        {
            return obj is LocalConfiguration other &&
                    opacity == other.opacity &&
                    fontScale == other.fontScale &&
                    hoverDelay == other.hoverDelay &&
                    showTimestamps == other.showTimestamps &&
                    displayTimezone == other.displayTimezone &&
                    enableFilter == other.enableFilter &&
                    showOnStart == other.showOnStart &&
                    soundAlert == other.soundAlert &&
                    autoscroll == other.autoscroll &&
                    hoverMode == other.hoverMode &&
                    enableLogging == other.enableLogging &&
                    channels.SequenceEqual(other.channels);
        }

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(opacity);
            hash.Add(fontScale);
            hash.Add(hoverDelay);
            hash.Add(showTimestamps);
            hash.Add(displayTimezone);
            hash.Add(enableFilter);
            hash.Add(showOnStart);
            hash.Add(soundAlert);
            hash.Add(autoscroll);
            hash.Add(hoverMode);
            hash.Add(enableLogging);
            foreach (var channel in channels) hash.Add(channel);
            return hash.ToHashCode();
        }

        internal void Save()
        {
            configuration.Opacity = opacity;
            configuration.FontScale = fontScale;
            configuration.HoverDelay = hoverDelay;
            configuration.EnableFilter = enableFilter;
            configuration.ShowOnStart = showOnStart;
            configuration.ShowTimestamps = (Configuration.TimestampType)showTimestamps;
            configuration.DisplayTimezone = (Configuration.TimestampTimezone)displayTimezone;
            configuration.SoundAlerts = soundAlert;
            configuration.Autoscroll = autoscroll;
            configuration.HoverMode = (Configuration.HoverModeType)hoverMode;
            configuration.EnableLogging = enableLogging;

            foreach (var channel in channels)
            {
                SaveChannelSettings(channel, channel.type);
            }

            configuration.NormalizeChannels();
        }

        private void SaveChannelSettings(ChannelEntry channel, XivChatType type)
        {
            if (channel.enabled)
            {
                configuration.AllowedChatTypes.Add(type);
            }
            else
            {
                configuration.AllowedChatTypes.Remove(type);
            }

            var color = channel.color;
            var color4 = new Vector4(color.X, color.Y, color.Z, 1);
            configuration.ChatColors[type] = ImGui.ColorConvertFloat4ToU32(color4);
        }
    }

    private const int DefaultWidth = 450;
    private const int DefaultHeight = 580;

    private readonly Configuration configuration;
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ChatLog chatLog;

    private LocalConfiguration? draft;
    private bool visible = false;
    public bool Visible
    {
        get { return visible; }
        set { visible = value; }
    }

    public ConfigWindow(Configuration configuration, ChatLog chatLog, IDalamudPluginInterface pluginInterface)
    {
        this.configuration = configuration;
        this.pluginInterface = pluginInterface;
        this.chatLog = chatLog;
    }

    public void Dispose()
    {
    }

    public void Draw()
    {
        if (!Visible)
        {
            return;
        }

        var localConfig = draft ??= new LocalConfiguration(configuration);

        ImGui.SetNextWindowSize(ImGuiHelpers.ScaledVector2(DefaultWidth, DefaultHeight), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(ImGuiHelpers.ScaledVector2(150, 100), new Vector2(float.MaxValue, float.MaxValue));
        ImGui.SetNextWindowBgAlpha(0.9f);

        if (ImGui.Begin("Whisperglass Configuration", ref this.visible))
        {
            Vesperglass.Crest(configuration, "Vesperglass");
            bool theme = configuration.UseVesperglass;
            bool compact = configuration.Compact;
            if (ImGui.Checkbox("Vesperglass theme", ref theme))
            {
                configuration.UseVesperglass = theme;
                pluginInterface.SavePluginConfig(configuration);
            }
            if (ImGui.Checkbox("Compact controls and headers", ref compact))
            {
                configuration.Compact = compact;
                pluginInterface.SavePluginConfig(configuration);
            }
            if (ImGui.Button("Resonance | Mentions, alerts and IC/OOC")) chatLog.RequestResonance = true;

            ImGui.Separator();
            ImGui.TextUnformatted("Reading");

            ImGui.SliderFloat("Window opacity", ref localConfig.opacity, 0, 1);
            ImGui.SliderFloat("Font scale", ref localConfig.fontScale, 0.5f, 3);
            ImGui.Checkbox("Display filter box", ref localConfig.enableFilter);
            ImGui.Checkbox("Show on start", ref localConfig.showOnStart);
            ImGui.Checkbox("Autoscroll on new message", ref localConfig.autoscroll);

            ImGui.Text("Play sound on target message:");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);

            if (ImGui.BeginCombo("##AlertSoundsCombo", localConfig.soundAlert.ToName()))
            {
                foreach (var sound in ValidSounds)
                {
                    if (ImGui.Selectable($"{sound.ToName()}##AlertSoundsCombo"))
                    {
                        localConfig.soundAlert = sound;
                        PlaySound.Play(sound);
                    }
                }

                ImGui.EndCombo();
            }

            ImGui.Separator();
            ImGui.TextUnformatted("Timestamps");
            ImGui.SameLine();
            ImGui.RadioButton("Off", ref localConfig.showTimestamps, (int)Configuration.TimestampType.Off);
            ImGui.SameLine();
            ImGui.RadioButton("System", ref localConfig.showTimestamps, (int)Configuration.TimestampType.System);
            ImGui.SameLine();
            ImGui.RadioButton("12-hour", ref localConfig.showTimestamps,
                    (int)Configuration.TimestampType.Use12Hour);
            ImGui.SameLine();
            ImGui.RadioButton("24-hour", ref localConfig.showTimestamps, (int)Configuration.TimestampType.Use24Hour);

            ImGui.Text("Timestamp timezone:");
            ImGui.SameLine();
            ImGui.RadioButton("Server time (UTC)", ref localConfig.displayTimezone,
                    (int)Configuration.TimestampTimezone.Utc);
            ImGui.SameLine();
            ImGui.RadioButton("Local time", ref localConfig.displayTimezone,
                    (int)Configuration.TimestampTimezone.Local);

            ImGui.Text("Show player chat log on:");
            ImGui.SameLine();
            ImGui.RadioButton("Click", ref localConfig.hoverMode, (int)Configuration.HoverModeType.Click);
            ImGui.SameLine();
            ImGui.RadioButton("Mouse over", ref localConfig.hoverMode, (int)Configuration.HoverModeType.MouseOver);
            ImGui.SameLine();
            ImGui.RadioButton("Joint", ref localConfig.hoverMode, (int)Configuration.HoverModeType.Joint);

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                ImGui.SetTooltip("Shows log of selected target if there is one, otherwise of moused-over player");
            }
            
            ImGui.SliderUInt("Hover delay (sec)", ref localConfig.hoverDelay, 0, 10);

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                ImGui.SetTooltip("How many seconds to wait before switching to the mouseover target");
            }

            ImGuiHelpers.ScaledDummy(new Vector2(0, 8));

            ImGui.Checkbox("Save new messages to the local archive", ref localConfig.enableLogging);

            ImGuiHelpers.ScaledDummy(new Vector2(0, 8));

            ImGui.Separator();
            ImGui.TextUnformatted("Chat channels");

            foreach (var channel in localConfig.channels)
            {
                ImGui.Checkbox("##enable_" + channel.name, ref channel.enabled);
                ImGui.SameLine();
                ImGuiHelpers.ScaledDummy(new Vector2(4, 0));
                ImGui.SameLine();
                ImGui.ColorEdit3("##color_" + channel.name, ref channel.color, ImGuiColorEditFlags.NoInputs);
                ImGui.SameLine();

                if (ImGui.Button("Reset Color##resetcolor_" + channel.name))
                {
                    channel.color = ToVector3(Configuration.DefaultChatColors[channel.type]);
                }

                ImGui.SameLine();
                ImGuiHelpers.ScaledDummy(new Vector2(4, 0));
                ImGui.SameLine();
                ImGui.Text(channel.name);
            }


            if (localConfig.IsChanged())
            {
                localConfig.Save();
                chatLog.InvalidateLayout();
                if (!configuration.EnableLogging ||
                    (chatLog.Recorder.Active is { } active && !chatLog.Recorder.HasChannel(active)))
                    chatLog.Recorder.Pause();
                pluginInterface.SavePluginConfig(configuration);
            }


            ImGuiHelpers.ScaledDummy(new Vector2(0, 8));

            if (ImGui.Button("Close"))
            {
                visible = false;
            }
        }

        ImGui.End();
    }
}
