using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Text;
using Whisperglass.SeFunctions;

namespace Whisperglass;

[Serializable]
public sealed class Keyword
{
    public string Text { get; set; } = "";
    public bool Whole { get; set; } = true;
    public bool ExactCase { get; set; }
    public uint Color { get; set; } = 0xff8ecbff;
    public bool Notify { get; set; } = true;
    public int Sound { get; set; } = -1;
}

[Serializable]
public sealed class Contact
{
    public bool Priority { get; set; }
    public bool Muted { get; set; }
    public int Sound { get; set; } = -1;
}

[Serializable]
public sealed class ResonanceSettings
{
    public List<Keyword> Keywords { get; set; } = new();
    public Dictionary<string, Contact> Contacts { get; set; } = new();
    public string ExtraOoc { get; set; } = "";
    public int View { get; set; }
    public bool Names { get; set; } = true;
    public bool KeywordSoundsOnly { get; set; } = true;
    public bool AlertOnOwnMatches { get; set; } = true;
    public int FullNameSound { get; set; } = -1;
    public int NicknameSound { get; set; } = -1;
    public bool OocTint { get; set; } = true;
    public uint OocColor { get; set; } = 0xffdac1b4;
    public uint NameColor { get; set; } = 0xffffbcdd;
    public bool Popups { get; set; }
    public bool Pulse { get; set; }
    public int Sound { get; set; }
    public int Cooldown { get; set; } = 5;
    public bool QuietCombat { get; set; } = true;
    public bool QuietCutscene { get; set; } = true;
}

internal readonly record struct SpanColor(int Start, int Length, uint Color);
internal readonly record struct Signal(string Reason, Sounds Sound, bool Popup, bool Pulse);
internal readonly record struct Notice(string Sender, DateTime Time, string Reason);

internal sealed class Resonance(Configuration config)
{
    private ResonanceSettings Settings => config.Resonance;
    private int generation = 1;
    private string self = "", nickname = "";
    private readonly Dictionary<string, long> cooldown = new(), visualCooldown = new();
    internal readonly Queue<Notice> Inbox = new();
    internal readonly Dictionary<string, DateTime> Awaiting = new();
    internal readonly Dictionary<string, DateTime> Activity = new();
    internal long Count { get; private set; }
    internal int ActivityScene { get; private set; }
    internal string Self => self;

    internal void ChangePlayer(string name)
    {
        if (name == self) return;
        self = name;
        Inbox.Clear();
        Awaiting.Clear();
        Activity.Clear();
        cooldown.Clear();
        visualCooldown.Clear();
        Invalidate();
    }

    internal void Invalidate()
    {
        generation++;
        nickname = self.Length == 0 ? "" : config.Display(self);
        if (nickname == self) nickname = "";
    }

    internal static bool IsOoc(string text, string extra)
    {
        var value = text.AsSpan().Trim();
        return (value.StartsWith("((") && value.EndsWith("))")) ||
               (value.StartsWith("[[") && value.EndsWith("]]")) ||
               value.StartsWith("(OOC)", StringComparison.OrdinalIgnoreCase) ||
               value.StartsWith("OOC:", StringComparison.OrdinalIgnoreCase) ||
               (extra.Length > 0 && value.StartsWith(extra, StringComparison.OrdinalIgnoreCase));
    }

    internal bool Visible(ChatEntry entry)
    {
        int mode = Settings.View;
        return mode == 0 || IsOoc(entry.Message, Settings.ExtraOoc) == (mode == 2);
    }

    private static bool Word(char c) => char.IsLetterOrDigit(c) || c is '_' or '\'' or '’' or '-';

    internal void Analyze(ChatEntry entry)
    {
        if (entry.RuleVersion == generation) return;
        entry.RuleVersion = generation;
        entry.Marks = null;
        entry.Reason = "";
        entry.AlertSound = -1;
        entry.KeywordSound = null;
        entry.Ooc = IsOoc(entry.Message, Settings.ExtraOoc);
        if (Settings.Names)
        {
            Match(entry, self, true, false, Settings.NameColor, "Mention", Settings.FullNameSound);
            Match(entry, nickname, true, false, Settings.NameColor, "Mention", Settings.NicknameSound);
        }
        foreach (var rule in Settings.Keywords)
            Match(entry, rule.Text, rule.Whole, rule.ExactCase, rule.Color, rule.Notify ? "Keyword" : "", rule.Sound);
    }

    private static void Match(ChatEntry entry, string phrase, bool whole, bool exactCase, uint color, string reason, int sound)
    {
        if (phrase.Length == 0) return;
        string body = entry.Message;
        var comparison = exactCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int pos = 0;
        while (pos < body.Length)
        {
            int i = body.IndexOf(phrase, pos, comparison);
            if (i < 0) break;
            pos = i + phrase.Length;
            if (whole && ((i > 0 && Word(body[i - 1])) || (pos < body.Length && Word(body[pos])))) continue;
            if (entry.Reason.Length == 0) entry.Reason = reason;
            if (reason.Length > 0 && entry.AlertSound < 0 && sound is >= 0 and <= SoundsExtensions.Last)
                entry.AlertSound = sound;
            if (reason == "Keyword" && (entry.KeywordSound ?? -1) < 0)
                entry.KeywordSound = sound is >= 0 and <= SoundsExtensions.Last ? sound : -1;
            if (entry.Marks?.Count >= 32) break;
            var marks = entry.Marks ??= new List<SpanColor>();
            int index = 0;
            while (index < marks.Count && marks[index].Start + marks[index].Length <= i) index++;
            if (index == marks.Count || marks[index].Start >= pos)
                marks.Insert(index, new SpanColor(i, phrase.Length, color));
        }
    }

    internal Signal? Receive(ChatEntry e, Scene? scene, bool target, bool combat, bool cutscene, long now)
    {
        if (e.FromLog) return null;
        Count++;
        Analyze(e);
        string sender = config.Current(e.Sender);
        if (scene != null)
        {
            if (ActivityScene != scene.Id) { Activity.Clear(); ActivityScene = scene.Id; }
            Activity[sender] = e.Time;
        }
        if (e.Type == XivChatType.TellOutgoing)
        {
            if (Awaiting.Count >= 64) Awaiting.Remove(Awaiting.Keys.First());
            Awaiting[sender] = e.Time;
            if (Settings.Contacts.TryGetValue(sender, out var recipient) && recipient.Muted) return null;
            sender = config.Current(self);
        }
        if (e.Type == XivChatType.TellIncoming) Awaiting.Remove(sender);
        if (sender.Length == 0 || self.Length == 0 || !Visible(e)) return null;
        bool own = sender == config.Current(self);
        if (own && (!Settings.AlertOnOwnMatches || e.Reason.Length == 0)) return null;
        Settings.Contacts.TryGetValue(sender, out var contact);
        if (contact?.Muted == true || scene?.MuteAlerts == true) return null;
        var reason = e.Reason;
        if (!own && contact?.Priority == true) reason = "Priority";
        if (!own && scene?.NotifyPosts == true) reason = "Scene";
        bool legacy = !Settings.KeywordSoundsOnly && !own && target && e.Type != XivChatType.TellIncoming;
        if (reason.Length == 0 && !legacy) return null;
        if (reason.Length > 0)
        {
            if (Inbox.Count >= 50) Inbox.Dequeue();
            Inbox.Enqueue(new Notice(sender, e.Time, reason));
        }
        if ((Settings.QuietCombat && combat) || (Settings.QuietCutscene && cutscene)) return null;
        var timers = Settings.KeywordSoundsOnly && e.KeywordSound == null ? visualCooldown : cooldown;
        if (timers.TryGetValue(sender, out long previous) && now - previous < Settings.Cooldown * 1000L) return null;
        Sounds sound;
        if (Settings.KeywordSoundsOnly)
        {
            sound = e.KeywordSound switch
            {
                null => Sounds.None,
                -1 => SoundsExtensions.FromIdx(Settings.Sound),
                int choice => SoundsExtensions.FromIdx(choice)
            };
        }
        else
        {
            sound = legacy ? config.GetEffectiveAlertSound() : SoundsExtensions.FromIdx(Settings.Sound);
            if (!own && scene is { NotifyPosts: true, Sound: >= 0 and <= SoundsExtensions.Last })
                sound = SoundsExtensions.FromIdx(scene.Sound);
            if (e.AlertSound >= 0) sound = SoundsExtensions.FromIdx(e.AlertSound);
            if (!own && contact is { Sound: >= 0 and <= SoundsExtensions.Last }) sound = SoundsExtensions.FromIdx(contact.Sound);
        }
        bool popup = reason.Length > 0 && Settings.Popups;
        bool pulse = reason.Length > 0 && Settings.Pulse;
        if (!popup && !pulse && sound is Sounds.None or Sounds.Unknown) return null;
        if (timers.Count >= 256) timers.Remove(timers.Keys.First());
        timers[sender] = now;
        return new Signal(reason, sound, popup, pulse);
    }
}
