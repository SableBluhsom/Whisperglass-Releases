using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Dalamud.Game.Text;

namespace Whisperglass;

internal static class SceneChannels
{
    internal static readonly (XivChatType Type, string Label)[] Choices =
    {
        (XivChatType.Say, "Say"), (XivChatType.CustomEmote, "Emotes"),
        (XivChatType.Party, "Party"), (XivChatType.Yell, "Yell"),
        (XivChatType.Shout, "Shout"), (XivChatType.Alliance, "Alliance"),
        (XivChatType.FreeCompany, "Free Company"),
        (XivChatType.Ls1, "LS 1"), (XivChatType.Ls2, "LS 2"),
        (XivChatType.Ls3, "LS 3"), (XivChatType.Ls4, "LS 4"),
        (XivChatType.Ls5, "LS 5"), (XivChatType.Ls6, "LS 6"),
        (XivChatType.Ls7, "LS 7"), (XivChatType.Ls8, "LS 8"),
        (XivChatType.CrossLinkShell1, "CWLS 1"), (XivChatType.CrossLinkShell2, "CWLS 2"),
        (XivChatType.CrossLinkShell3, "CWLS 3"), (XivChatType.CrossLinkShell4, "CWLS 4"),
        (XivChatType.CrossLinkShell5, "CWLS 5"), (XivChatType.CrossLinkShell6, "CWLS 6"),
        (XivChatType.CrossLinkShell7, "CWLS 7"), (XivChatType.CrossLinkShell8, "CWLS 8")
    };

    internal static XivChatType Group(XivChatType type) => type switch
    {
        XivChatType.CrossParty => XivChatType.Party,
        XivChatType.StandardEmote => XivChatType.CustomEmote,
        _ => type
    };

    internal static bool Supported(XivChatType type)
    {
        var group = Group(type);
        foreach (var choice in Choices)
            if (choice.Type == group) return true;
        return false;
    }
}

public sealed class Scene
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public long Created { get; set; }
    public bool ExcludeOoc { get; set; }
    public bool MuteAlerts { get; set; }
    public bool NotifyPosts { get; set; }
    public int Sound { get; set; } = -1;
    public long Ended { get; set; }
    public List<string> Members { get; set; } = new();
    public List<int> Channels { get; set; } = new() { (int)XivChatType.Say, (int)XivChatType.CustomEmote };
    internal bool Selected(XivChatType type) => Channels.Contains((int)SceneChannels.Group(type));
    internal string Key => "scene/" + Id;
}

public sealed class CharacterNote
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
}

internal sealed partial class Archive
{
    internal int PendingScene()
    {
        var marker = db.GetCollection("recording").FindById(1);
        if (marker == null) return 0;
        int id = marker["Scene"].AsInt32;
        return db.GetCollection<Scene>("scenes").FindById(id) is { Ended: 0 } ? id : 0;
    }

    internal void SetRecording(int id)
    {
        var markers = db.GetCollection("recording");
        if (id == 0) markers.Delete(1);
        else markers.Upsert(new LiteDB.BsonDocument { ["_id"] = 1, ["Scene"] = id });
    }

    internal List<Scene> Scenes() => db.GetCollection<Scene>("scenes").FindAll()
        .OrderByDescending(s => s.Id).ToList();

    internal Scene CreateScene(string title, string self)
    {
        title = title.Trim();
        if (title.Length == 0) throw new ArgumentException("Give the scene a name.");
        var scene = new Scene { Title = title, Created = DateTime.UtcNow.Ticks };
        if (!string.IsNullOrWhiteSpace(self)) scene.Members.Add(self.Trim());
        scene.Id = db.GetCollection<Scene>("scenes").Insert(scene).AsInt32;
        return scene;
    }

    internal void SaveScene(Scene scene)
    {
        if (!db.GetCollection<Scene>("scenes").Update(scene))
            throw new InvalidOperationException("Scene no longer exists.");
    }

    internal List<Message> Transcript(Scene scene, int page)
    {
        var key = scene.Key;
        return rows.Query().Where(m => m.SourceKey == key).OrderByDescending(m => m.Ticks)
            .Skip(page * 100).Limit(101).ToList();
    }

    internal string NoteFor(string name) =>
        db.GetCollection<CharacterNote>("characterNotes").FindById(name.Trim())?.Text ?? "";

    internal void SaveNote(string name, string text)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Choose a character.");
        db.GetCollection<CharacterNote>("characterNotes").Upsert(new CharacterNote { Id = name.Trim(), Text = text });
    }
}

internal sealed class Recorder(Action<Scene> save, Configuration config, Action<int>? mark = null)
{
    internal Scene? Active { get; private set; }
    internal long Revision { get; private set; }

    internal void Start(Scene scene)
    {
        if (!config.EnableLogging) throw new InvalidOperationException("Enable local logging first.");
        if (Active != null) throw new InvalidOperationException("Pause the active scene first.");
        if (scene.Ended != 0 || scene.Members.Count == 0)
            throw new InvalidOperationException("Choose an open scene with participants.");
        if (!HasChannel(scene)) throw new InvalidOperationException("Select an enabled chat channel first.");
        mark?.Invoke(scene.Id);
        Active = scene;
    }

    internal void Pause()
    {
        if (Active == null) return;
        Active = null;
        mark?.Invoke(0);
    }

    internal void Finish(Scene scene)
    {
        var ended = DateTime.UtcNow.Ticks;
        scene.Ended = ended;
        try { save(scene); }
        catch { scene.Ended = 0; throw; }
        if (scene.Id == Active?.Id) Pause();
    }

    internal bool Includes(Scene scene, string name) => scene.Members.Any(p =>
        string.Equals(config.Current(p), config.Current(name), StringComparison.OrdinalIgnoreCase));

    internal void ChangeMember(Scene scene, string name, bool add)
    {
        name = name.Trim();
        if (name.Length == 0 || scene.Ended != 0) throw new ArgumentException("Choose a character in an open scene.");
        if (add && Includes(scene, name)) return;
        var original = scene.Members;
        scene.Members = new List<string>(original);
        if (add) scene.Members.Add(name);
        else scene.Members.Remove(name);
        try { save(scene); }
        catch { scene.Members = original; throw; }
        if (Active?.Id == scene.Id) Active = scene.Members.Count == 0 ? null : scene;
    }

    internal bool HasChannel(Scene scene)
    {
        foreach (var channel in SceneChannels.Choices)
            if (scene.Selected(channel.Type) && config.AllowedChatTypes.Contains(channel.Type)) return true;
        return false;
    }

    internal void SetChannel(Scene scene, XivChatType type, bool enabled)
    {
        if (scene.Ended != 0 || !SceneChannels.Supported(type))
            throw new InvalidOperationException("This channel cannot be changed.");
        var group = SceneChannels.Group(type);
        if (enabled && !config.AllowedChatTypes.Contains(group))
            throw new InvalidOperationException("Enable that channel in Whisperglass settings first.");
        if (scene.Selected(group) == enabled) return;
        var previous = scene.Channels;
        scene.Channels = new List<int>(previous);
        if (enabled) scene.Channels.Add((int)group);
        else scene.Channels.Remove((int)group);
        try { save(scene); }
        catch { scene.Channels = previous; throw; }
        if (Active?.Id == scene.Id) Active = HasChannel(scene) ? scene : null;
    }

    internal void Options(Scene scene, bool exclude, bool mute, bool notify, int? sound = null)
    {
        if (scene.Ended != 0) throw new InvalidOperationException("This scene has ended.");
        var old = (scene.ExcludeOoc, scene.MuteAlerts, scene.NotifyPosts, scene.Sound);
        (scene.ExcludeOoc, scene.MuteAlerts, scene.NotifyPosts, scene.Sound) = (exclude, mute, notify, sound ?? scene.Sound);
        try { save(scene); }
        catch { (scene.ExcludeOoc, scene.MuteAlerts, scene.NotifyPosts, scene.Sound) = old; throw; }
        if (Active?.Id == scene.Id) Active = scene;
    }

    internal string KeyFor(ChatEntry entry)
    {
        if (!config.EnableLogging || Active == null || entry.FromLog ||
            !SceneChannels.Supported(entry.Type) || !Active.Selected(entry.Type) ||
            !config.AllowedChatTypes.Contains(entry.Type) ||
            !config.AllowedChatTypes.Contains(SceneChannels.Group(entry.Type)) ||
            !Includes(Active, entry.Sender) ||
            (Active.ExcludeOoc && Resonance.IsOoc(entry.Message,config.Resonance.ExtraOoc))) return "";
        entry.RecordedScene = Active.Id;
        Revision++;
        return Active.Key;
    }
}

internal static class Posts
{
    private static readonly Regex Numbered = new(
        @"^\s*\[([0-9]{1,2})/([0-9]{1,2})\]\s+(.+)$", RegexOptions.Singleline);
    private static readonly Regex Continued = new(
        @"\s*(?:\(\+\)|\[\+\]|>>)\s*$", RegexOptions.RightToLeft);
    private static readonly Regex Prefix = new(@"^\s*(?:\(\+\)|\[\+\]|>>)\s*");
    private static readonly long Gap = TimeSpan.FromMinutes(3).Ticks;

    internal static List<ChatEntry> Join(IEnumerable<ChatEntry> entries, string extraOoc = "")
    {
        var output = entries.ToList();
        var pending = new Dictionary<(string, XivChatType), List<int>>();
        var consumed = new HashSet<int>();
        for (int i = 0; i < output.Count; i++)
        {
            var e = output[i];
            if (e.Type == XivChatType.StandardEmote || !SceneChannels.Supported(e.Type)) continue;
            var key = (e.Sender, e.Type);
            var part = Numbered.Match(e.Message);
            int number = part.Success ? int.Parse(part.Groups[1].Value) : 0;
            int total = part.Success ? int.Parse(part.Groups[2].Value) : 0;
            bool more = Continued.IsMatch(e.Message);
            if (pending.Remove(key, out var chain))
            {
                var first = output[chain[0]];
                var elapsed = e.Time.Ticks - output[chain[^1]].Time.Ticks;
                var start = Numbered.Match(first.Message);
                bool next = start.Success
                    ? number == chain.Count + 1 && total == int.Parse(start.Groups[2].Value)
                    : !part.Success;
                if (next && Resonance.IsOoc(first.Message,extraOoc) == Resonance.IsOoc(e.Message,extraOoc) && elapsed >= 0 && elapsed <= Gap && chain.Count < 32)
                {
                    chain.Add(i);
                    if (start.Success ? number < total : more) { pending[key] = chain; continue; }
                    var body = string.Join(" ", chain.Select(index =>
                    {
                        string text = output[index].Message;
                        if (start.Success) return Numbered.Match(text).Groups[3].Value.Trim();
                        if (index != chain[0]) text = Prefix.Replace(text, "");
                        if (index != i) text = Continued.Replace(text, "");
                        return text.Trim();
                    }));
                    output[chain[0]] = new ChatEntry(first.Sender, body, first.Type, first.Time, first.FromLog);
                    foreach (var index in chain.Skip(1)) consumed.Add(index);
                    continue;
                }
            }
            if (part.Success ? number == 1 && total is >= 2 and <= 32 : more)
                pending[key] = new List<int> { i };
        }
        return output.Where((_, i) => !consumed.Contains(i)).ToList();
    }
}
