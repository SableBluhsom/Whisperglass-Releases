using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Text;
using System.Numerics;
using System.IO;
using Dalamud.Interface.ImGuiFileDialog;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Whisperglass;

internal sealed class ArchiveWindow(Configuration config, ChatLog log, IDalamudPluginInterface host, IPluginLog logger) : IDisposable
{
    private readonly FileDialogManager browser = new();
    public bool Visible;
    private int section, playerPage, directoryMode;
    private int channel = -1;
    private string searchName = "";
    private static readonly (int Id,string Label)[] channels = Configuration.DefaultChatColors.Keys
        .Append(XivChatType.TellOutgoing).Distinct().Select(type => ((int)type,type.ToString())).ToArray();

    internal static bool ChannelPicker(string id, ref int selected)
    {
        string label = selected < 0 ? "All channels" : ((XivChatType)selected).ToString();
        ImGui.SetNextItemWidth(ImGui.GetFontSize()*11);
        if (!ImGui.BeginCombo(id,label)) return false;
        int before = selected;
        if (ImGui.Selectable("All channels",selected == -1)) selected = -1;
        foreach (var option in channels)
            if (ImGui.Selectable(option.Label,selected == option.Id)) selected = option.Id;
        ImGui.EndCombo();
        return selected != before;
    }
    private string player = "";
    private string? lastPlayer;
    private bool focusPlayer, openMatch, failed;
    private Task<string[]>? lookup;
    private string[]? directory;
    private List<string> matches = new();
    private long loadedAt, version = -1, requestedVersion;

    internal void OpenHistory(string name = "")
    {
        Visible = true;
        section = 0;
        directoryMode = 0;
        player = name;
        focusPlayer = true;
        openMatch = name.Length != 0;
        lastPlayer = null;
        LoadNames();
    }

    private void LoadNames(bool force = false)
    {
        if (lookup != null) return;
        if (!force && directory != null && version == log.CacheVersion &&
            Environment.TickCount64 - loadedAt < 60000) return;
        var token = stop.Token;
        failed = false;
        requestedVersion = log.CacheVersion;
        lookup = Task.Run(() => log.Store.ParticipantNames(token),token);
    }

    private void ShowPlayer(string name)
    {
        log.RequestHistory = name;
        Visible = false;
    }

    private void PlayerHistory()
    {
        const int perPage = 12;
        if (lookup is { IsCompleted: true })
        {
            try
            {
                directory = lookup.GetAwaiter().GetResult();
                loadedAt = Environment.TickCount64;
                version = requestedVersion;
            }
            catch (Exception) { failed = true; directory = null; }
            lookup = null;
            lastPlayer = null;
        }
        ImGui.TextUnformatted("Find a player");
        if (focusPlayer) { ImGui.SetKeyboardFocusHere(); focusPlayer = false; }
        ImGui.SetNextItemWidth(Math.Max(110, ImGui.GetContentRegionAvail().X - 6 * ImGui.GetFontSize()));
        string before = player;
        ImGui.InputTextWithHint("##findPlayer", "Type part of a name or nickname", ref player, 80);
        bool enter = (ImGui.IsItemActive() || ImGui.IsItemDeactivated()) &&
            (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false));
        if (before != player) openMatch = false;
        if (enter) openMatch = true;
        ImGui.SameLine();
        if (ImGui.Button("Refresh")) LoadNames(true);
        if (lookup != null) { ImGui.TextUnformatted("Loading player names..."); return; }
        if (failed || directory == null) { ImGui.TextUnformatted("Unable to read names. Choose Refresh to retry."); return; }
        int mode = directoryMode;
        ImGui.RadioButton("All",ref directoryMode,0);
        ImGui.SameLine();
        ImGui.RadioButton("Favorites",ref directoryMode,1);
        ImGui.SameLine();
        ImGui.RadioButton("Recent",ref directoryMode,2);
        if (mode != directoryMode) lastPlayer = null;
        if (lastPlayer != player)
        {
            lastPlayer = player;
            playerPage = 0;
            matches = ArchiveSpeakers.Match(directory,config,player);
            if (directoryMode == 1) matches.RemoveAll(name => !config.Favorites.Contains(name));
            if (directoryMode == 2)
            {
                var allowed = new HashSet<string>(matches);
                matches = log.RecentReaders.Where(allowed.Contains).ToList();
            }
        }
        if (openMatch)
        {
            openMatch = false;
            if (ArchiveSpeakers.ResolveHistory(matches, player) is string resolved)
            {
                ShowPlayer(resolved);
                return;
            }
        }
        if (matches.Count == 0)
        {
            ImGui.TextWrapped(directoryMode == 1 ? "Use Favorite beside a player in All to keep them here."
                : directoryMode == 2 ? "Open a player history to see it here this session."
                : directory.Length == 0 ? "No archived players yet. Open Manage to import Snooper history."
                : "No matching players. Try a shorter name or choose Refresh.");
            return;
        }
        ImGui.TextDisabled("Select a name to open read-only history.");
        if (matches.Count > perPage)
        {
            ImGui.TextUnformatted($"Page {playerPage+1} of {(matches.Count+perPage-1)/perPage}");
            if (playerPage > 0)
            {
                ImGui.SameLine();
                if (ImGui.Button("Previous")) playerPage--;
            }
            if ((playerPage+1)*perPage < matches.Count)
            {
                ImGui.SameLine();
                if (ImGui.Button("Next")) playerPage++;
            }
        }
        ImGui.Separator();
        int start = playerPage * perPage;
        for (int i = start; i < Math.Min(start+perPage,matches.Count); i++)
        {
            string name = matches[i];
            string nickname = config.Display(name);
            bool favorite = config.Favorites.Contains(name);
            if (ImGui.SmallButton((favorite ? "Unfavorite##" : "Favorite##") + name))
            {
                if (favorite) config.Favorites.Remove(name); else config.Favorites.Add(name);
                host.SavePluginConfig(config);
                lastPlayer = null;
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("Notes##" + name)) log.RequestNote = name;
            ImGui.SameLine();
            if (ImGui.Selectable(nickname == name ? name : $"{nickname}   ({name})"))
            {
                ShowPlayer(name);
                return;
            }
        }
    }
    private string query = "", folder = "", oldName = "", newName = "", status = "";
    private bool stars, confirm, allFiles, unlimited;
    private sealed class FilterFields
    {
        internal string Character = "", From = "", Through = "";
        internal bool Active => Character.Length + From.Length + Through.Length != 0;
    }
    private readonly FilterFields messageFilters = new(), importFilters = new();
    private int limit = 300;
    private (string Source, HistoryFilter Filter)? previewed;

    private void SetRange(FilterFields fields, int count)
    {
        var today = DateTime.UtcNow.Date;
        fields.From = count == 0 ? "" : today.AddDays(1 - count).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        fields.Through = count == 0 ? "" : today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        FilterChanged(fields);
    }

    private void FilterChanged(FilterFields fields)
    {
        if (fields == importFilters) previewed = null;
        else { page = 0; results.Clear(); lines = []; status = ""; }
    }

    private void ImportControls()
    {
        var character = importFilters.Character;
        if (character.Trim().Length == 0)
            ImGui.Checkbox("Include every character file in this folder", ref allFiles);
        else allFiles = false;
        ImGui.Checkbox("No message cap", ref unlimited);
        if (!unlimited)
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(130);
            ImGui.InputInt("Newest per file", ref limit);
        }
        var source = folder.Trim().Trim('"');
        if (source.Length == 0 || (!allFiles && character.Trim().Length == 0))
        {
            ImGui.TextUnformatted("Choose a folder and enter a full character name above, or select every file.");
            return;
        }
        if (!unlimited && limit < 1)
        {
            ImGui.TextUnformatted("Set a limit of at least one message.");
            return;
        }
        HistoryFilter filter;
        try { filter = HistoryFilter.Create(character, importFilters.From, importFilters.Through, unlimited ? 0 : limit); }
        catch (ArgumentException e) { ImGui.TextUnformatted(e.Message); return; }
        var selection = (source, filter);
        bool preview = ImGui.Button("Preview count");
        ImGui.SameLine();
        ImGui.BeginDisabled(previewed != selection);
        bool import = ImGui.Button("Import read-only");
        ImGui.EndDisabled();
        Vesperglass.Help("Preview the selected files and dates first.\nImport adds matching messages to Whisperglass and leaves the source files unchanged.");
        if (!preview && !import) return;
        previewed = null;
        work = Task.Run<Action>(() =>
        {
            var summary = log.Store.Import(source, stop.Token, filter, preview);
            return () =>
            {
                status = summary;
                if (!preview) log.Refresh();
                else if (summary.StartsWith("Selected ", StringComparison.Ordinal) &&
                         !summary.StartsWith("Selected 0 ", StringComparison.Ordinal)) previewed = selection;
            };
        });
    }
    private int days = config.RetentionDays, page;
    private List<Message> results = new();
    private string[] lines = [];
    private readonly PageViewport viewport = new();
    private readonly CancellationTokenSource stop = new();
    private Task<Action>? work;

    public void Dispose()
    {
        stop.Cancel();
        try { lookup?.GetAwaiter().GetResult(); }
        catch (Exception) { }
        try { work?.GetAwaiter().GetResult(); }
        catch (Exception) { }
        transfer?.Dispose();
        stop.Dispose();
    }

    private void Search(int index)
    {
        HistoryFilter filter;
        try { filter = HistoryFilter.Create(messageFilters.Character, messageFilters.From, messageFilters.Through, 0); }
        catch (ArgumentException e) { status = e.Message; return; }
        var term = query.Trim();
        var onlyStars = stars;
        int selectedChannel = channel;
        var links = new Dictionary<string,string>(config.Renames);
        work = Task.Run<Action>(() =>
        {
            var list = log.Store.Search(term, onlyStars, index, links, stop.Token, filter, selectedChannel);
            var formatted = list.Take(50).Select(m => m.Entry().ToTimedString()).ToArray();
            return () => { page = index; results = list; lines = formatted; status = $"Page {index + 1} · {Math.Min(50, list.Count)} results"; };
        });
    }

    private volatile string progress = "";
    private CancellationTokenSource? transfer;

    private void Transfer()
    {
        progress = "Checking Snooper history against live messages...";
        transfer = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        var token = transfer.Token;
        work = Task.Run<Action>(() =>
        {
            string summary;
            try { summary = log.Store.ImportAll(token, value => progress = value); }
            catch (OperationCanceledException) { summary = "Paused. Run again to resume. " + progress; }
            catch (Exception ex)
            {
                logger.Error($"Whisperglass import failed ({ex.GetType().Name}). {progress}");
                return () => status = "Import stopped. " + ex.Message;
            }
            logger.Information("Whisperglass Snooper transfer: " + summary);
            return () => status = summary;
        });
    }

    public void Draw()
    {
        if (log.Ready && log.TransferRequested && work == null)
        {
            log.TransferRequested = false;
            Transfer();
        }
        if (work is { IsCompleted: true })
        {
            try { work.GetAwaiter().GetResult()(); }
            catch (Exception e) { status = "Archive operation failed. " + e.Message; }
            work = null;
            if (transfer != null)
            {
                transfer.Dispose();
                transfer = null;
                log.Refresh();
                results.Clear(); lines = [];
                previewed = null;
            }
        }
        if (!Visible) return;
        browser.Draw();
        if (focusPlayer) ImGui.SetNextWindowFocus();
        ImGui.SetNextWindowSize(new Vector2(720, 660), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Whisperglass · Archive###WhisperglassArchive", ref Visible))
        {
            try
            {
                Vesperglass.Crest(config, "The Archive");
                if (log.WriteFailed) ImGui.TextUnformatted("Some messages could not be saved. Check the Dalamud log.");
                if (ImGui.RadioButton("Player history", ref section, 0)) OpenHistory();
                ImGui.SameLine();
                ImGui.RadioButton("Message search", ref section, 1);
                ImGui.SameLine();
                ImGui.RadioButton("Manage", ref section, 2);
                ImGui.Separator();
                if (section == 0) PlayerHistory();
                else if (transfer != null)
                {
                    ImGui.TextUnformatted(progress);
                    if (ImGui.Button("Pause import")) transfer.Cancel();
                }
                else if (work != null) ImGui.TextUnformatted("Working on the local archive...");
                else Controls();
            }
            catch (Exception e) { status = e.Message; }
        }
        ImGui.End();
    }

    private void Filters(FilterFields fields)
    {
        ImGui.TextDisabled("Optional full name and dates (UTC)");
        ImGui.SetNextItemWidth(240);
        if (ImGui.InputText("Full character name", ref fields.Character, 64)) FilterChanged(fields);
        ImGui.SameLine();
        if (ImGui.Button("Clear filters"))
        {
            fields.Character = "";
            if (fields == importFilters) allFiles = false;
            SetRange(fields, 0);
        }
        ImGui.SetNextItemWidth(118);
        if (ImGui.InputText("From", ref fields.From, 11)) FilterChanged(fields);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(118);
        if (ImGui.InputText("Through", ref fields.Through, 11)) FilterChanged(fields);
        ImGui.SameLine();
        ImGui.TextUnformatted("YYYY-MM-DD");
        if (ImGui.Button("Today")) SetRange(fields, 1);
        ImGui.SameLine();
        if (ImGui.Button("7 days")) SetRange(fields, 7);
        ImGui.SameLine();
        if (ImGui.Button("30 days")) SetRange(fields, 30);
        ImGui.SameLine();
        if (ImGui.Button("All dates")) SetRange(fields, 0);
        ImGui.Separator();
    }

    private void Manage()
    {
        if (ImGui.CollapsingHeader("Character renames"))
        {
            ImGui.InputText("Previous name", ref oldName, 64);
            ImGui.InputText("Current name", ref newName, 64);
            if (ImGui.Button("Link names"))
            {
                var a = oldName.Trim();
                var b = newName.Trim();
                if (a.Length == 0 || b.Length == 0 || a == b || config.Renames.ContainsKey(b))
                    status = "Enter two different names and use the latest name as the destination.";
                else
                {
                    foreach (var key in new List<string>(config.Renames.Keys))
                        if (config.Renames[key] == a) config.Renames[key] = b;
                    config.Renames[a] = b;
                    log.InvalidateGroups();
                    host.SavePluginConfig(config);
                    status = "Linked. Original records are preserved.";
                }
            }
            foreach (var link in new Dictionary<string,string>(config.Renames))
            {
                ImGui.TextUnformatted(link.Key + " > " + link.Value);
                ImGui.SameLine();
                if (ImGui.Button("Unlink##" + link.Key))
                {
                    config.Renames.Remove(link.Key);
                    log.InvalidateGroups();
                    host.SavePluginConfig(config);
                }
            }
        }
        if (ImGui.CollapsingHeader("Import and retention"))
        {
            ImGui.TextUnformatted("Saving to " + log.Folder);
            ImGui.TextWrapped("Imports every character log from the adjacent Snooper Logs folder, regardless of filters.");
            if (ImGui.Button("Import all Snooper history"))
            {
                Transfer();
                return;
            }
            Vesperglass.Help("Click once to import all Snooper character logs.\nYour original files stay untouched. Run again only to resume or pick up new messages.");
            ImGui.Separator();
            ImGui.TextUnformatted("Selective import from a copy of Snooper logs");
            ImGui.SetNextItemWidth(Math.Max(100, ImGui.GetContentRegionAvail().X - 110));
            ImGui.InputText("##SourceFolder", ref folder, 1024);
            ImGui.SameLine();
            if (ImGui.Button("Browse..."))
            {
                var sample = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Whisperglass", "LiveTest", "Sample");
                var start = Directory.Exists(folder) ? folder : Directory.Exists(sample) ? sample :
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                browser.OpenFolderDialog("Choose a Snooper log copy", (accepted, path) =>
                {
                    if (!accepted || string.IsNullOrWhiteSpace(path)) return;
                    folder = path;
                    status = "Folder selected. Preview the count before importing.";
                }, start, false);
            }
            Filters(importFilters);
            ImportControls();
            ImGui.Separator();
            if (ImGui.InputInt("Days to keep (0 = forever)", ref days)) confirm = false;
            ImGui.TextUnformatted("Pruning permanently removes older unmarked messages from Whisperglass only.");
            if (days > 0) ImGui.Checkbox("Confirm pruning now and daily", ref confirm);
            if (ImGui.Button("Apply retention"))
            {
                if (days < 0 || days > 36500 || (days > 0 && !confirm))
                    status = "Choose 0 to 36500 days and confirm any deletion.";
                else
                {
                    config.RetentionDays = days;
                    host.SavePluginConfig(config);
                    int requested = days;
                    confirm = false;
                    status = "Applying retention...";
                    log.Submit(db => db.Prune(requested, DateTime.UtcNow), count =>
                    {
                        if (count > 0) { log.Refresh(); results.Clear(); lines = []; }
                        status = $"Retention saved. Removed {count} messages.";
                    }, error => status = error);
                }
            }
            Vesperglass.Help("Zero keeps all history. A positive limit prunes old messages now and daily.\nBookmarks and messages with notes are kept. Snooper files are never pruned.");
        }
    }

    private void SavedSearches()
    {
        if (!ImGui.CollapsingHeader("Saved searches")) return;
        ImGui.InputTextWithHint("##saveSearch","Name this search",ref searchName,48);
        ImGui.SameLine();
        string label = searchName.Trim().Replace("#","");
        ImGui.BeginDisabled(label.Length == 0 || config.Searches.ContainsKey(label));
        if (ImGui.Button("Save search"))
        {
            config.Searches[label] = new Configuration.SavedSearch {
                Term=query, Bookmarks=stars, Channel=channel, Character=messageFilters.Character,
                From=messageFilters.From, Through=messageFilters.Through
            };
            host.SavePluginConfig(config);
            searchName = "";
        }
        ImGui.EndDisabled();
        string? remove = null;
        foreach (var pair in config.Searches)
        {
            if (ImGui.SmallButton("Remove##search"+pair.Key)) remove = pair.Key;
            ImGui.SameLine();
            if (ImGui.Selectable(pair.Key))
            {
                var value = pair.Value;
                query = value.Term;
                stars = value.Bookmarks;
                channel = value.Channel;
                messageFilters.Character = value.Character;
                messageFilters.From = value.From;
                messageFilters.Through = value.Through;
                Search(0);
            }
        }
        if (remove != null) { config.Searches.Remove(remove); host.SavePluginConfig(config); }
    }

    private void Controls()
    {
        if (section == 2)
        {
            Manage();
            ImGui.TextUnformatted(status);
            return;
        }
        if (ImGui.CollapsingHeader("Filter by exact name or date")) Filters(messageFilters);
        else if (messageFilters.Active) ImGui.TextUnformatted("Name or date filters active");
        ImGui.TextUnformatted("Search messages, names and notes");
        bool enter = ImGui.InputText("##query", ref query, 256, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        if (ImGui.Button("Search") || enter) Search(0);
        if (work != null) return;
        if (ChannelPicker("##searchChannel",ref channel)) { Search(0); return; }
        ImGui.SameLine();
        if (ImGui.Checkbox("Bookmarks only", ref stars)) { Search(0); return; }
        SavedSearches();
        if (work != null) return;
        if (page > 0)
        {
            if (ImGui.Button("Newer")) Search(page - 1);
            ImGui.SameLine();
        }
        if (results.Count > 50 && ImGui.Button("Older")) Search(page + 1);
        ImGui.TextUnformatted(status);
        ImGui.Separator();
        if (!ImGui.BeginChild("ArchiveResults", Vector2.Zero)) { ImGui.EndChild(); return; }
        viewport.Begin(lines, ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y);
        while (viewport.More)
        {
            float before = ImGui.GetCursorPosY();
            int row = viewport.First + viewport.Drawn;
            var m = results[row];
            ImGui.PushID(m.Id.ToString());
            ImGui.PushTextWrapPos(0);
            ImGui.TextUnformatted(lines[row]);
            ImGui.PopTextWrapPos();
            if (ImGui.SmallButton("Context")) log.RequestContext = m.Id;
            ImGui.SameLine();
            if (ImGui.SmallButton("History")) log.RequestHistory = m.Sender;
            ImGui.SameLine();
            if (ImGui.Button(m.Star ? "Unmark" : "Bookmark"))
            {
                m.Star = !m.Star;
                Save(m);
            }
            ImGui.SameLine();
            string note = m.Note;
            ImGui.SetNextItemWidth(Math.Max(65, ImGui.GetContentRegionAvail().X - 7 * ImGui.GetFontSize()));
            if (ImGui.InputText("##annotation", ref note, 1024)) m.Note = note;
            ImGui.SameLine();
            if (ImGui.Button("Save note")) Save(m);
            ImGui.Separator();
            ImGui.PopID();
            viewport.Record(before);
        }
        viewport.End();
        ImGui.EndChild();
    }

    private void Save(Message message)
    {
        var snapshot = message.Snapshot();
        status = "Saving...";
        log.Submit(db => db.Save(snapshot),
            ok => status = ok ? "Saved." : "Record no longer exists.", error => status = error);
    }
}
