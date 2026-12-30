using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Whisperglass;

internal sealed class SceneWindow(ChatLog log, Configuration config, IDalamudPluginInterface host,
    IObjectTable objects, ITargetManager targets, SeFunctions.AlertAudio audio)
{
    internal bool Visible;
    private List<Scene>? library;
    private bool fetching, creating, reading;
    private int noteRequest;
    private void Error(string message) => status = message;
    private Scene? selected;
    private string title = "", person = "", status = "", noteFor = "", note = "", saved = "";
    private List<ChatEntry> display = new();
    private int page;
    private long revision = -1, cacheVersion = -1;
    private bool older, scroll;
    private Recorder Recorder => log.Recorder;

    internal void Draw()
    {
        if (log.RequestNote is string requestedNote)
        {
            log.RequestNote = null;
            Visible = true;
            OpenNote(requestedNote);
        }
        if (!Visible && Recorder.Active == null) return;
        if (objects.LocalPlayer == null)
        {
            Recorder.Pause();
            return;
        }
        if (!Visible) return;
        ImGui.SetNextWindowSize(new Vector2(740, 640), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(540, 420), new Vector2(float.MaxValue, float.MaxValue));
        bool open = ImGui.Begin("Whisperglass | The Silent Scribe###WhisperglassScenes", ref Visible);
        try
        {
            if (open)
            {
                Vesperglass.Crest(config, "The Silent Scribe");
                Controls();
            }
        }
        catch (Exception error) { status = error.Message; }
        finally { ImGui.End(); }
    }

    private void Select(Scene scene)
    {
        display.Clear();
        selected = scene;
        page = 0;
        revision = -1;
        status = "";
    }

    private void Controls()
    {
        if (library == null)
        {
            if (!fetching)
            {
                fetching = true;
                log.Submit(db => db.Scenes(), list => library = list, Error);
            }
            ImGui.TextUnformatted(status.Length == 0 ? "Loading scenes..." : status);
            if (status.Length > 0 && ImGui.Button("Retry")) { fetching = false; status = ""; }
            return;
        }
        if (log.InterruptedScene > 0 && Recorder.Active == null &&
            library.Find(s => s.Id == log.InterruptedScene && s.Ended == 0) is { } interrupted)
        {
            ImGui.TextUnformatted("Interrupted recording (paused): " + interrupted.Title);
            if (ImGui.Button("Review interrupted scene")) Select(interrupted);
            ImGui.SameLine();
            if (ImGui.Button("Dismiss reminder")) log.MarkRecording(0);
        }
        if (selected == null && library.Count > 0) Select(library[0]);
        if (Recorder.Active is { } active)
        {
            ImGui.TextColored(new Vector4(0.67f, 0.94f, 0.78f, 1), "Recording");
            ImGui.SameLine();
            if (selected?.Id != active.Id)
            {
                if (ImGui.Button("Pause active recording")) { Recorder.Pause(); status = "Recording paused."; }
                ImGui.SameLine();
            }
            ImGui.TextUnformatted(active.Title);
        }
        else ImGui.TextUnformatted("Paused   |   Only listed participants on selected channels are recorded.");
        if (!config.EnableLogging) ImGui.TextUnformatted("Enable local logging in settings to record.");
        if (log.WriteFailed) ImGui.TextUnformatted("Archive write failed. Check the Dalamud log.");
        if (status.Length > 0) ImGui.TextUnformatted(status);

        ImGui.SetNextItemWidth(260);
        ImGui.InputText("Scene name", ref title, 96);
        ImGui.SameLine();
        ImGui.BeginDisabled(creating || string.IsNullOrWhiteSpace(title));
        bool create = ImGui.Button("Create scene");
        ImGui.EndDisabled();
        if (create)
        {
            var requested = title;
            var self = objects.LocalPlayer?.Name.TextValue ?? "";
            creating = true;
            log.Submit(db => db.CreateScene(requested, self), scene =>
            {
                creating = false;
                library.Insert(0, scene);
                if (title == requested) title = "";
                Select(scene);
                status = "Choose channels and participants, then start recording.";
            }, error => { creating = false; Error(error); });
        }
        if (ImGui.BeginCombo("Scenes", selected?.Title ?? "Choose a scene"))
        {
            try
            {
                foreach (var option in library)
                {
                    var date = new DateTime(option.Created, DateTimeKind.Utc);
                    var label = $"{date:yyyy-MM-dd HH:mm}   {option.Title.Replace("#", "")}   {(option.Ended == 0 ? "" : "(ended)")}##{option.Id}";
                    if (ImGui.Selectable(label, option.Id == selected?.Id)) Select(option);
                }
            }
            finally { ImGui.EndCombo(); }
        }
        var sceneNow = selected;
        if (sceneNow != null)
        {
            Channels(sceneNow);
            if (sceneNow.Ended == 0)
            {
                bool exclude = sceneNow.ExcludeOoc, silent = sceneNow.MuteAlerts, alerts = sceneNow.NotifyPosts;
                bool change = ImGui.Checkbox("Skip OOC in recording",ref exclude);
                ImGui.SameLine();
                change |= ImGui.Checkbox("Mute alerts",ref silent);
                ImGui.SameLine();
                ImGui.BeginDisabled(silent);
                change |= ImGui.Checkbox("Alert on posts",ref alerts);
                int tone = sceneNow.Sound;
                if (alerts && !config.Resonance.KeywordSoundsOnly) change |= audio.Select("Scene sound", ref tone, true, config.Resonance.Sound);
                ImGui.EndDisabled();
                if (change) Recorder.Options(sceneNow,exclude,silent,alerts,tone);
                bool recording = Recorder.Active?.Id == sceneNow.Id;
                if (recording)
                {
                    if (ImGui.Button("Pause recording")) { Recorder.Pause(); status = "Recording paused."; }
                }
                else
                {
                    ImGui.BeginDisabled(Recorder.Active != null || !config.EnableLogging ||
                        sceneNow.Members.Count == 0 || !Recorder.HasChannel(sceneNow));
                    bool start = ImGui.Button("Start recording");
                    ImGui.EndDisabled();
                    if (start) { Recorder.Start(sceneNow); status = ""; page = 0; revision = -1; }
                }
                ImGui.SameLine();
                if (ImGui.Button("End scene...")) ImGui.OpenPopup("End selected scene");
                Vesperglass.Help(recording ? "Pause recording to continue later. Ending closes the scene permanently."
                    : "This scene is already paused. Ending it permanently prevents future recording.");
                if (ImGui.BeginPopup("End selected scene"))
                {
                    try
                    {
                        ImGui.TextUnformatted("End this scene permanently? Its transcript will be kept.");
                        if (recording)
                        {
                            if (ImGui.Button("Pause instead"))
                            {
                                Recorder.Pause();
                                status = "Recording paused.";
                                ImGui.CloseCurrentPopup();
                            }
                            ImGui.SameLine();
                        }
                        else ImGui.TextUnformatted("Already paused. Choose Cancel to keep it open.");
                        if (ImGui.Button("End permanently")) { Recorder.Finish(sceneNow); ImGui.CloseCurrentPopup(); }
                        ImGui.SameLine();
                        if (ImGui.Button("Cancel")) ImGui.CloseCurrentPopup();
                    }
                    finally { ImGui.EndPopup(); }
                }
            }
            else ImGui.TextUnformatted("Ended   |   Read-only transcript");
            ImGui.SameLine();
            ImGui.TextUnformatted($"{sceneNow.Members.Count} participants");
        }

        ImGui.Separator();
        ImGui.SetNextItemWidth(225);
        ImGui.InputText("Character", ref person, 64);
        ImGui.SameLine();
        if (ImGui.Button("Use target"))
        {
            var target = targets.Target;
            if (target?.ObjectKind == ObjectKind.Pc) { person = target.Name.TextValue; status = ""; }
            else status = "Target a player first.";
        }
        if (sceneNow is { Ended: 0 })
        {
            ImGui.SameLine();
            if (ImGui.Button("Add participant")) { Recorder.ChangeMember(sceneNow, person, true); status = ""; }
        }
        if (ImGui.GetContentRegionAvail().X > 650) ImGui.SameLine();
        if (ImGui.Button("Notes")) OpenNote(person);
        if (sceneNow != null && ImGui.CollapsingHeader("Participants"))
        {
            foreach (var name in sceneNow.Members.ToArray())
            {
                ImGui.PushID(name);
                try
                {
                    if (ImGui.SmallButton("History")) log.RequestHistory = name;
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Notes")) OpenNote(name);
                    if (sceneNow.Ended == 0)
                    {
                        ImGui.SameLine();
                        if (ImGui.SmallButton("Remove")) Recorder.ChangeMember(sceneNow, name, false);
                    }
                    ImGui.SameLine();
                    ImGui.TextUnformatted(config.Display(name) + "   (" + name + ")");
                    if (sceneNow.Id == log.Signals.ActivityScene &&
                        log.Signals.Activity.TryGetValue(config.Current(name),out var last))
                    {
                        ImGui.SameLine();
                        ImGui.TextUnformatted($"Last post {last:HH:mm:ss} UTC");
                    }
                }
                finally { ImGui.PopID(); }
            }
        }
        if (noteFor.Length > 0)
        {
            ImGui.TextUnformatted("Local note   |   " + noteFor + (note == saved ? "" : "   (unsaved)"));
            ImGui.InputTextMultiline("##characterNote", ref note, 4096, new Vector2(-1, 90));
            if (ImGui.Button("Save note"))
            {
                var key = noteFor;
                var text = note;
                status = "Saving...";
                log.Submit(db => { db.SaveNote(key, text); return text; }, value =>
                {
                    if (key == noteFor) saved = value;
                    status = "Saved locally.";
                }, Error);
            }
            ImGui.SameLine();
            if (ImGui.Button(note == saved ? "Close note" : "Discard changes")) { noteFor = ""; note = saved = ""; }
        }
        if (sceneNow != null) Transcript(sceneNow);
    }

    private void Channels(Scene scene)
    {
        ImGui.PushID(scene.Id);
        try
        {
            if (ImGui.CollapsingHeader("Scene channels", ImGuiTreeNodeFlags.DefaultOpen))
            {
                bool links = false;
                bool disabled = false;
                for (int i = 0; i < SceneChannels.Choices.Length; i++)
                {
                    if (i == 7) links = ImGui.CollapsingHeader("Linkshells");
                    if (i >= 7 && !links) break;
                    if (i < 7 ? i != 0 && i != 4 : (i - 7) % 4 != 0) ImGui.SameLine();
                    var (type, label) = SceneChannels.Choices[i];
                    bool selectedChannel = scene.Selected(type);
                    bool allowed = config.AllowedChatTypes.Contains(type);
                    disabled |= !allowed;
                    ImGui.BeginDisabled(scene.Ended != 0 || (!allowed && !selectedChannel));
                    bool changed = ImGui.Checkbox(label, ref selectedChannel);
                    ImGui.EndDisabled();
                    if (!allowed && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                        ImGui.SetTooltip("Disabled in Whisperglass settings.");
                    if (changed)
                    {
                        bool recording = Recorder.Active?.Id == scene.Id;
                        Recorder.SetChannel(scene, type, selectedChannel);
                        status = recording && Recorder.Active == null ? "Recording paused. No channels enabled." : "";
                    }
                }
                if (disabled) ImGui.TextUnformatted("Channels disabled in settings cannot record.");
            }
            if (scene.Ended == 0 && !Recorder.HasChannel(scene))
                ImGui.TextUnformatted("Select an enabled channel to start recording.");
        }
        finally { ImGui.PopID(); }
    }

    private void OpenNote(string name)
    {
        if (note != saved) { status = "Save or discard your current note first."; return; }
        if (string.IsNullOrWhiteSpace(name)) { status = "Choose a character first."; return; }
        var key = name.Trim();
        int request = ++noteRequest;
        status = "Loading note...";
        log.Submit(db => db.NoteFor(key), text =>
        {
            if (request != noteRequest || note != saved) return;
            noteFor = key;
            note = saved = text;
            status = "";
        }, Error);
    }

    private readonly ConversationView view = new();
    private string FormatLine(ChatEntry post) => $"[{post.Time:HH:mm:ss}] {post.Format(config.Display(post.Sender))}";
    private void RenderLine(ChatEntry post, string _)
    {
        log.Signals.Analyze(post);
        bool tint = post.Ooc && config.Resonance.OocTint;
        if (tint) ImGui.PushStyleColor(ImGuiCol.Text,config.Resonance.OocColor);
        if (post.Marks != null) (post.Highlights ??= new HighlightedLine()).Draw(FormatLine(post),post);
        else ImGui.TextUnformatted(FormatLine(post));
        if (tint) ImGui.PopStyleColor();
    }

    private void Transcript(Scene scene)
    {
        ImGui.Separator();
        var join = config.JoinPosts;
        if (ImGui.Checkbox("Join multi-post replies", ref join))
        {
            config.JoinPosts = join;
            host.SavePluginConfig(config);
            revision = -1;
        }
        ImGui.SameLine();
        if (older && ImGui.Button("Older")) { page++; revision = -1; }
        ImGui.SameLine();
        if (page > 0 && ImGui.Button("Newest")) { page = 0; revision = -1; }
        ImGui.SameLine();
        if (page > 1 && ImGui.Button("Newer")) { page--; revision = -1; }
        if (cacheVersion != log.CacheVersion)
        {
            cacheVersion = log.CacheVersion;
            page = 0;
            revision = -1;
            display.Clear();
        }
        if (!reading && (revision < 0 || (page == 0 && revision != Recorder.Revision)))
        {
            int requested = page;
            long epoch = cacheVersion, version = Recorder.Revision;
            if (revision < 0) display.Clear();
            reading = true;
            var extra = config.Resonance.ExtraOoc;
            log.Submit(db =>
            {
                var messages = db.Transcript(scene, requested);
                var raw = messages.Take(100).Reverse().Select(m => m.Entry());
                return (More: messages.Count > 100, Posts: join ? Posts.Join(raw,extra) : raw.ToList());
            }, result =>
            {
                reading = false;
                if (selected != scene || requested != page || join != config.JoinPosts || epoch != log.CacheVersion) return;
                older = result.More;
                display = result.Posts;
                scroll = revision < 0;
                revision = version;
            }, error => { reading = false; revision = version; Error(error); });
        }
        bool drawContents = ImGui.BeginChild("Scene transcript", Vector2.Zero);
        try
        {
            if (!drawContents) return;
            if (display.Count == 0) ImGui.TextUnformatted(reading ? "Loading transcript..." : "No recorded messages on this page.");
            ImGui.PushTextWrapPos(0);
            view.Draw(display, display.LastOrDefault(), false, "", log, config, FormatLine, RenderLine, scroll, true);
            ImGui.PopTextWrapPos();

            scroll = false;
        }
        finally { ImGui.EndChild(); }
    }
}
