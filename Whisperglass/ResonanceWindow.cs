using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Whisperglass.SeFunctions;

namespace Whisperglass;

internal sealed class ResonanceWindow(ChatLog log, Configuration config, IDalamudPluginInterface host,
    ITargetManager targets, AlertAudio audio)
{
    internal bool Visible;
    private string phrase = "", person = "", feedback = "";
    private bool whole = true, exact, notify = true;
    private Vector3 color = new(1, .78f, .44f);
    private int dirty;
    private ResonanceSettings Options => config.Resonance;

    private int newTone = -1;

    private void Changed()
    {
        log.InvalidateLayout();
        dirty = 20;
    }

    internal void Flush()
    {
        if (dirty == 0) return;
        host.SavePluginConfig(config);
        dirty = 0;
    }

    internal void Draw()
    {
        if (dirty > 0 && (!Visible || dirty == 1)) Flush();
        else if (dirty > 0) dirty--;
        if (!Visible) return;
        ImGui.SetNextWindowSize(new Vector2(670, 590), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Whisperglass | Resonance###WGResonance", ref Visible))
        {
            Vesperglass.Crest(config, "Resonance");
            ImGui.TextUnformatted("Conversation and scene view");
            int view = Options.View;
            ImGui.RadioButton("Combined", ref view, 0); ImGui.SameLine();
            ImGui.RadioButton("IC only", ref view, 1); ImGui.SameLine();
            ImGui.RadioButton("OOC only", ref view, 2);
            if (view != Options.View) { Options.View = view; Changed(); }
            ImGui.TextUnformatted("Views leave saved history intact. Hidden messages do not alert.");
            if (ImGui.CollapsingHeader("Mentions and keywords", ImGuiTreeNodeFlags.DefaultOpen)) Keywords();
            if (ImGui.CollapsingHeader("OOC detection")) Ooc();
            if (ImGui.CollapsingHeader("Notifications and priority characters")) Alerts();
            if (ImGui.CollapsingHeader($"Activity   ({log.Signals.Inbox.Count})###activity")) Activity();
            if (audio.Error.Length > 0) ImGui.TextWrapped(audio.Error);
            if (feedback.Length > 0) ImGui.TextUnformatted(feedback);
        }
        ImGui.End();
    }

    private void Keywords()
    {
        bool only = Options.KeywordSoundsOnly;
        if (ImGui.Checkbox("Play sounds only for keywords", ref only)) { Options.KeywordSoundsOnly = only; Changed(); }
        if (only) ImGui.TextWrapped("Only phrases with Alert enabled can play a sound. Add a name as a phrase to hear it. Visual alerts still work.");
        bool own = Options.AlertOnOwnMatches;
        if (ImGui.Checkbox("Alert when I type a matching name or keyword", ref own)) { Options.AlertOnOwnMatches = own; Changed(); }
        bool names = Options.Names;
        if (ImGui.Checkbox("Highlight my full name and nickname",ref names)) { Options.Names = names; Changed(); }
        var tint = ConfigWindow.ToVector3(Options.NameColor);
        ImGui.SameLine();
        if (ImGui.ColorEdit3("##mention",ref tint, ImGuiColorEditFlags.NoInputs))
        { Options.NameColor = ImGui.ColorConvertFloat4ToU32(new Vector4(tint,1)); Changed(); }
        ImGui.BeginDisabled(!names || only);
        int full = Options.FullNameSound, nick = Options.NicknameSound;
        if (audio.Select("Full name", ref full, true, Options.Sound)) { Options.FullNameSound = full; Changed(); }
        if (audio.Select("Nickname", ref nick, true, Options.Sound)) { Options.NicknameSound = nick; Changed(); }
        ImGui.EndDisabled();
        ImGui.TextWrapped("Default uses the next matching sound. None silences this match. Test follows Master and Sound Effects volume.");
        ImGui.TextUnformatted("Add a first name or alias as a phrase to catch shorter mentions.");
        ImGui.SetNextItemWidth(240);
        ImGui.InputText("Phrase",ref phrase,96); ImGui.SameLine();
        ImGui.ColorEdit3("Colour",ref color,ImGuiColorEditFlags.NoInputs);
        if (notify) audio.Select("New phrase", ref newTone, true, Options.Sound);
        ImGui.Checkbox("Whole words",ref whole); ImGui.SameLine();
        ImGui.Checkbox("Match case",ref exact); ImGui.SameLine();
        ImGui.Checkbox("Alert",ref notify); ImGui.SameLine();
        if (ImGui.Button("Add phrase"))
        {
            string value = phrase.Trim();
            if (value.Length == 0 || Options.Keywords.Count >= 32) feedback = "Enter a phrase. Maximum 32 rules.";
            else if (Options.Keywords.Any(k=>k.Text == value)) feedback = "That phrase is already listed.";
            else
            {
                Options.Keywords.Add(new Keyword { Text=value, Whole=whole, ExactCase=exact, Notify=notify, Sound=newTone,
                    Color=ImGui.ColorConvertFloat4ToU32(new Vector4(color,1)) });
                phrase = feedback = "";
                newTone = -1;
                Changed();
            }
        }
        for (int i=0;i<Options.Keywords.Count;i++)
        {
            var k = Options.Keywords[i];
            ImGui.PushID(i);
            if (ImGui.SmallButton("Remove")) { Options.Keywords.RemoveAt(i--); Changed(); ImGui.PopID(); continue; }
            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Text,k.Color);
            ImGui.TextUnformatted(k.Text);
            ImGui.PopStyleColor();
            ImGui.SameLine();
            ImGui.TextUnformatted((k.Whole ? "whole word" : "substring") + (k.ExactCase ? " / case" : ""));
            ImGui.SameLine();
            bool enabled = k.Notify;
            if (ImGui.Checkbox("Alert",ref enabled)) { k.Notify = enabled; Changed(); }
            int tone = k.Sound;
            if (enabled && audio.Select("Phrase sound",ref tone,true,Options.Sound)) { k.Sound = tone; Changed(); }
            ImGui.PopID();
        }
    }

    private void Ooc()
    {
        ImGui.TextUnformatted("Recognizes ((...)), [[...]], (OOC) and OOC: at the start.");
        var prefix = Options.ExtraOoc;
        if (ImGui.InputText("Additional prefix",ref prefix,40)) { Options.ExtraOoc = prefix.TrimStart(); Changed(); }
        bool tint = Options.OocTint;
        if (ImGui.Checkbox("Colour OOC lines",ref tint)) { Options.OocTint=tint; Changed(); }
        var rgb = ConfigWindow.ToVector3(Options.OocColor);
        ImGui.SameLine();
        if (ImGui.ColorEdit3("##ooc",ref rgb, ImGuiColorEditFlags.NoInputs))
        { Options.OocColor=ImGui.ColorConvertFloat4ToU32(new Vector4(rgb,1)); Changed(); }
    }

    private void Alerts()
    {
        bool pop = Options.Popups, combat = Options.QuietCombat, cut = Options.QuietCutscene;
        int cooldown = Options.Cooldown, sound = Options.Sound;
        if (ImGui.Checkbox("Show notification without message text",ref pop)) { Options.Popups=pop; Changed(); }
        bool pulse = Options.Pulse;
        if (ImGui.Checkbox("Pulse matching pinned titles for two seconds",ref pulse)) { Options.Pulse=pulse; Changed(); }
        if (audio.Select(Options.KeywordSoundsOnly ? "Default keyword sound" : "Alert sound",ref sound,false)) { Options.Sound=sound; Changed(); }
        ImGui.SetNextItemWidth(160);
        if (ImGui.SliderInt("Cooldown per speaker (seconds)",ref cooldown,0,120)) { Options.Cooldown=cooldown; Changed(); }
        if (ImGui.Checkbox("Quiet in combat",ref combat)) { Options.QuietCombat=combat; Changed(); }
        ImGui.SameLine();
        if (ImGui.Checkbox("Quiet during cutscenes",ref cut)) { Options.QuietCutscene=cut; Changed(); }
        if (Options.KeywordSoundsOnly) ImGui.TextWrapped("Keyword sounds only. The first matching phrase with a specific sound or None wins. Change this in Mentions and keywords.");
        else ImGui.TextWrapped("One sound per message. Character overrides come first, then names, phrases in list order, scenes, targets and the default. Mute silences all.");
        ImGui.SetNextItemWidth(230);
        ImGui.InputText("Character",ref person,64); ImGui.SameLine();
        if (ImGui.Button("Use target") && targets.Target is { ObjectKind: ObjectKind.Pc } pc)
            person=pc.Name.TextValue;
        ImGui.SameLine();
        if (ImGui.Button("Add priority") && person.Trim().Length > 0)
        {
            var name = config.Current(person.Trim());
            if (!Options.Contacts.ContainsKey(name)) Options.Contacts[name]=new Contact { Priority=true };
            person="";
            Changed();
        }
        string? remove = null;
        foreach (var (name,c) in Options.Contacts)
        {
            ImGui.PushID(name);
            ImGui.TextUnformatted(name);
            bool priority=c.Priority, muted=c.Muted;
            int tone=c.Sound;
            if (ImGui.Checkbox("Priority",ref priority)) { c.Priority=priority; Changed(); }
            ImGui.SameLine();
            if (ImGui.Checkbox("Mute",ref muted)) { c.Muted=muted; Changed(); }
            if (!Options.KeywordSoundsOnly) ImGui.SameLine();
            if (!Options.KeywordSoundsOnly && audio.Select("Sound",ref tone,true,Options.Sound)) { c.Sound=tone; Changed(); }
            ImGui.SameLine();
            if (ImGui.SmallButton("Remove")) remove=name;
            ImGui.PopID();
        }
        if (remove != null) { Options.Contacts.Remove(remove); Changed(); }
    }

    private void Activity()
    {
        ImGui.TextUnformatted("Awaiting a direct tell reply   /   session only");
        string? dismiss=null;
        foreach (var (name,when) in log.Signals.Awaiting)
        {
            if (ImGui.SmallButton("Dismiss##"+name)) dismiss=name;
            ImGui.SameLine(); ImGui.TextUnformatted($"{when:HH:mm:ss} UTC   {name}");
        }
        if (dismiss != null) log.Signals.Awaiting.Remove(dismiss);
        ImGui.Separator();
        if (ImGui.Button("Clear recent alerts")) log.Signals.Inbox.Clear();
        foreach (var n in log.Signals.Inbox.Reverse())
            ImGui.TextUnformatted($"{n.Time:HH:mm:ss} UTC   {n.Reason}   {n.Sender}");
    }
}
