using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

using Dalamud.Configuration;
using Dalamud.Game.Text;

using Whisperglass.SeFunctions;


namespace Whisperglass;

[Serializable]
public class Configuration : IPluginConfiguration
{
    private static readonly XivChatType[] AllAllowedChatTypes =
    {
        XivChatType.Say,
        XivChatType.TellIncoming,
        XivChatType.TellOutgoing,
        XivChatType.StandardEmote,
        XivChatType.CustomEmote,
        XivChatType.Shout,
        XivChatType.Yell,
        XivChatType.Party,
        XivChatType.CrossParty,
        XivChatType.Alliance,
        XivChatType.FreeCompany,
        XivChatType.Ls1,
        XivChatType.Ls2,
        XivChatType.Ls3,
        XivChatType.Ls4,
        XivChatType.Ls5,
        XivChatType.Ls6,
        XivChatType.Ls7,
        XivChatType.Ls8,
        XivChatType.CrossLinkShell1,
        XivChatType.CrossLinkShell2,
        XivChatType.CrossLinkShell3,
        XivChatType.CrossLinkShell4,
        XivChatType.CrossLinkShell5,
        XivChatType.CrossLinkShell6,
        XivChatType.CrossLinkShell7,
        XivChatType.CrossLinkShell8,
    };

    private const Sounds DefaultSound = Sounds.Sound16;

    private static uint ToImGuiColor(uint rgb)
    {
        return (rgb & 0xff) << 16 | (rgb & 0xff00) | (rgb & 0xff0000) >> 16 | 0xff000000;
    }

    public static readonly IDictionary<XivChatType, uint> DefaultChatColors = new Dictionary<XivChatType, uint>()
    {
        { XivChatType.Say, ToImGuiColor(0xf7f7f5) },
        { XivChatType.TellIncoming, ToImGuiColor(0xffc8ed) },
        { XivChatType.StandardEmote, ToImGuiColor(0x5ae0b9) },
        { XivChatType.CustomEmote, ToImGuiColor(0x5ae0b9) },
        { XivChatType.Shout, ToImGuiColor(0xffba7c) },
        { XivChatType.Yell, ToImGuiColor(0xffff00) },
        { XivChatType.Party, ToImGuiColor(0x42c8db) },
        { XivChatType.CrossParty, ToImGuiColor(0x42c8db) },
        { XivChatType.Alliance, ToImGuiColor(0xff9d20) },
        { XivChatType.FreeCompany, ToImGuiColor(0x9fd0d6) },
    };

    static Configuration()
    {
        var lsColor = ToImGuiColor(0xdcf56e);

        for (int i = 1; i <= 8; i++)
        {
            var lsChannel = (XivChatType)((ushort)XivChatType.Ls1 + i - 1);
            DefaultChatColors.Add(lsChannel, lsColor);

            var cwlsChannel = i == 1 ? XivChatType.CrossLinkShell1 : (XivChatType)((ushort)XivChatType.CrossLinkShell2 + i - 2);
            DefaultChatColors.Add(cwlsChannel, lsColor);
        }
    }

    public enum HoverModeType
    {
        Click = 0,
        MouseOver = 1,
        Joint = 2,
    }

    public enum TimestampType
    {
        Off = 0,
        System = 1,
        Use12Hour = 2,
        Use24Hour = 3,
    }

    public enum TimestampTimezone
    {
        Utc = 0,
        Local = 1,
    }

    public int Version { get; set; } = 0;
    public bool UseVesperglass { get; set; } = true;
    public bool Compact { get; set; }

    internal (float Opacity, float Scale) Reading(WindowConfiguration? pin)
    {
        float alpha = pin?.Opacity ?? Opacity;
        float scale = pin?.FontScale ?? FontScale;
        return (float.IsFinite(alpha) ? Math.Clamp(alpha, 0, 1) : 0.6f,
            float.IsFinite(scale) ? Math.Clamp(scale, 0.5f, 3) : 1f);
    }

    public float Opacity { get; set; } = 0.6f;
    public float FontScale { get; set; } = 1.0f;
    public bool EnableFilter { get; set; } = true;
    public bool ShowOnStart { get; set; } = true;
    public TimestampType ShowTimestamps { get; set; } = TimestampType.Off;
    public TimestampTimezone DisplayTimezone { get; set; } = TimestampTimezone.Utc;
    public HoverModeType HoverMode { get; set; } = HoverModeType.MouseOver;
    public Sounds SoundAlerts { get; set; } = Sounds.Sound16;
    public bool Autoscroll { get; set; } = true;
    public ResonanceSettings Resonance { get; set; } = new();
    public bool DailyBackups { get; set; } = true;
    public float ResultBudgetMs { get; set; } = 0.55f;
    internal double ResultBudget => float.IsFinite(ResultBudgetMs) ? Math.Clamp(ResultBudgetMs,0.1f,2f) : 0.55;
    public int BufferLimit { get; set; } = 300;
    public int CharacterLimit { get; set; } = 100;
    public bool JoinPosts { get; set; } = true;
    public bool EnableLogging { get; set; } = true;
    public Dictionary<string,string> Renames { get; set; } = new();
    public int RetentionDays { get; set; }
    public string Current(string name) => Renames.GetValueOrDefault(name, name);
    public ISet<XivChatType> AllowedChatTypes { get; set; } = new HashSet<XivChatType>(AllAllowedChatTypes);
    public IDictionary<XivChatType, uint> ChatColors { get; set; } = new Dictionary<XivChatType, uint>(DefaultChatColors);
    public sealed class Style
    {
        public string Nickname { get; set; } = "";
        public uint Color { get; set; }
        public float Brightness { get; set; }
        public float? BackgroundOpacity { get; set; }

        internal uint HistoryAlpha => Brightness > 0 ? 160u + (uint)MathF.Round(95 * Math.Min(Brightness, 1)) : 160u;

        internal uint ReadableColor
        {
            get
            {
                if (!(Brightness > 0) || Color == 0) return Color;
                float amount = Math.Min(Brightness, 1);
                uint Lift(uint channel) => channel + (uint)MathF.Round((255 - channel) * amount);
                return (Color & 0xff000000) | Lift(Color & 255) |
                    (Lift((Color >> 8) & 255) << 8) | (Lift((Color >> 16) & 255) << 16);
            }
        }

        internal float Background(float fallback) =>
            BackgroundOpacity is float value && float.IsFinite(value) ? Math.Clamp(value, 0, 1) : fallback;
    }

    public Dictionary<string, Style> Styles { get; set; } = new();
    public string Display(string name) =>
        Styles.TryGetValue(Current(name), out var style) && style.Nickname.Length > 0 ? style.Nickname : Current(name);

    public sealed class SavedSearch
    {
        public string Term { get; set; } = "";
        public string Character { get; set; } = "";
        public string From { get; set; } = "";
        public string Through { get; set; } = "";
        public int Channel { get; set; } = -1;
        public bool Bookmarks { get; set; }
    }

    public Dictionary<string,SavedSearch> Searches { get; set; } = new();
    public HashSet<string> Favorites { get; set; } = new();

    public sealed class ConversationPreset
    {
        public List<string> Speakers { get; set; } = new();
        public int Channel { get; set; } = -1;
        public bool IncludeSelf { get; set; }
    }

    public Dictionary<string,ConversationPreset> Presets { get; set; } = new();

    internal bool SavePreset(string label, ICollection<string> names, WindowConfiguration? pin, string self)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Contains('#') || names.Count == 0 || Presets.ContainsKey(label)) return false;
        var preset = new ConversationPreset { Channel = (pin ?? MainGroup).Channel };
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in names)
        {
            var speaker = Current(name);
            if (speaker == Current(self)) preset.IncludeSelf = true;
            else if (known.Add(speaker)) preset.Speakers.Add(speaker);
        }
        Presets.Add(label,preset);
        return true;
    }

    internal void LoadPreset(ConversationPreset preset, WindowConfiguration? pin, string self)
    {
        var destination = pin ?? MainGroup;
        var speakers = new SortedSet<string>();
        foreach (string name in preset.Speakers) speakers.Add(Current(name));
        if (pin == null)
        {
            LockParticipants(true, null);
            IncludeSelf = preset.IncludeSelf;
        }
        else if (preset.IncludeSelf && self.Length != 0) speakers.Add(self);
        destination.PlayerNames = speakers;
        destination.Channel = preset.Channel;
        destination.Unread = 0;
        destination.PulseUntil = 0;
        destination.lastUpdate = null;
    }

    public bool ParticipantsLocked { get; set; }
    public string? LockedTarget { get; set; }

    internal void LockParticipants(bool locked, string? activeTarget)
    {
        ParticipantsLocked = locked;
        LockedTarget = locked ? activeTarget : null;
    }

    internal string? ConversationTarget(string? selected) => ParticipantsLocked ? LockedTarget : selected;

    internal float MainBackground(Style? style)
    {
        var fallback = Reading(null).Opacity;
        return MainGroup.Opacity.HasValue ? Reading(MainGroup).Opacity : style?.Background(fallback) ?? fallback;
    }

    public bool IncludeSelf { get; set; }
    public WindowConfiguration MainGroup { get; set; } = new();

    internal ICollection<string> WithArchived(string[] active, List<string> combined, HashSet<string> seen)
    {
        if (MainGroup.PlayerNames.Count == 0) return active;
        combined.Clear();
        seen.Clear();
        foreach (var name in active)
            if (seen.Add(Current(name))) combined.Add(name);
        foreach (var name in MainGroup.PlayerNames)
            if (seen.Add(Current(name))) combined.Add(name);
        return combined;
    }

    internal string[] MainSpeakers(string? target, string? self, string[] single, string[] pair)
    {
        if (!IncludeSelf || string.IsNullOrWhiteSpace(self)) self = null;
        if (target == null && self == null) return Array.Empty<string>();
        if (target == null || self == null || Current(target) == Current(self))
        {
            single[0] = target ?? self!;
            return single;
        }
        pair[0] = target;
        pair[1] = self;
        return pair;
    }

    public bool MainWindowLocked { get; set; } = false;
    public uint HoverDelay { get; set; } = 0;
    public IDictionary<uint, WindowConfiguration> Windows { get; set; } = new Dictionary<uint, WindowConfiguration>();
    public uint NextWindowId { get; set; } = 0;

    [OnDeserialized]
    protected void OnDeserialized(StreamingContext streamingContext)
    {
        NormalizeChannels();
    }

    public void NormalizeChannels()
    {
        foreach (var type in DefaultChatColors.Keys)
        {
            if (!ChatColors.ContainsKey(type))
            {
                ChatColors[type] = DefaultChatColors[type];
            }
        }

        CopyChannelSettings(XivChatType.TellIncoming, XivChatType.TellOutgoing);
        CopyChannelSettings(XivChatType.CustomEmote, XivChatType.StandardEmote);
        CopyChannelSettings(XivChatType.Party, XivChatType.CrossParty);

        for (int i = 2; i <= 8; i++)
        {
            CopyChannelSettings(XivChatType.Ls1, (XivChatType)((ushort)XivChatType.Ls2 + i - 2));
            CopyChannelSettings(XivChatType.CrossLinkShell1,
                    (XivChatType)((ushort)XivChatType.CrossLinkShell2 + i - 2));
        }
    }

    private void CopyChannelSettings(XivChatType source, XivChatType dest)
    {
        if (AllowedChatTypes.Contains(source))
        {
            AllowedChatTypes.Add(dest);
        }
        else
        {
            AllowedChatTypes.Remove(dest);
        }

        ChatColors[dest] = ChatColors[source];
    }

    public Sounds GetEffectiveAlertSound()
    {
        if (SoundAlerts == Sounds.None || (SoundAlerts >= Sounds.Sound01 && SoundAlerts <= Sounds.Sound16))
        {
            return SoundAlerts;
        }

        return DefaultSound;
    }

    public uint GetChatColor(XivChatType type)
    {
        if (!ChatColors.TryGetValue(type, out uint color))
        {
            if (type == XivChatType.TellOutgoing)
            {
                if (!ChatColors.TryGetValue(XivChatType.TellIncoming, out color))
                {
                    color = DefaultChatColors[XivChatType.TellIncoming];
                }
            }
            else
            {
                if (!DefaultChatColors.TryGetValue(type, out color))
                {
                    color = DefaultChatColors[XivChatType.Say];
                }
            }
        }

        return color;
    }

    [Serializable]
    public class WindowConfiguration
    {
        public int Channel { get; set; } = -1;
        internal bool Shows(XivChatType type) => Channel < 0 || Channel == (int)type;
        public ISet<string> PlayerNames { get; set; } = new SortedSet<string>();
        internal bool ToggleSelf(string self)
        {
            if (string.IsNullOrWhiteSpace(self)) return false;
            if (!PlayerNames.Add(self)) PlayerNames.Remove(self);
            return true;
        }

        public float? Opacity { get; set; }
        public float? FontScale { get; set; }
        public bool Locked { get; set; } = false;

        [NonSerialized]
        public int Unread;

        [NonSerialized]
        public long PulseUntil;

        [NonSerialized]
        public DateTime? lastUpdate = null;

        [NonSerialized]
        public bool visible = true;
    }
}
