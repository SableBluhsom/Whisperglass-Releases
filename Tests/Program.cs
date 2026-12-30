using Whisperglass;
using Whisperglass.SeFunctions;
using Dalamud.Game.Text;

if (args.Contains("--scale")) { Scale.Run(); return; }
if (args.Contains("--benchmark")) { Benchmark.Run(); return; }

void Check(bool ok, string title)
{
    if (!ok) throw new Exception(title);
    Console.WriteLine("PASS " + title);
}

var appearance = new Configuration { Opacity = 0.75f, FontScale = 1.25f };
var firstPin = new Configuration.WindowConfiguration();
var secondPin = new Configuration.WindowConfiguration();
Check(appearance.UseVesperglass && !appearance.Compact, "Vesperglass defaults");
Check(appearance.Reading(firstPin) == appearance.Reading(null), "Existing pins inherit reading preferences");
firstPin.Opacity = 0;
firstPin.FontScale = 2;
Check(appearance.Reading(firstPin) == (0f, 2f) && appearance.Reading(secondPin) == (0.75f, 1.25f),
    "Independent pin reading settings including transparency");
firstPin.Opacity = 3;
firstPin.FontScale = -1;
Check(appearance.Reading(firstPin) == (1f, 0.5f), "Clamp out-of-range reading settings");
firstPin.Opacity = float.NaN;
firstPin.FontScale = float.PositiveInfinity;
Check(appearance.Reading(firstPin) == (0.6f, 1f), "Reject nonfinite reading settings");
firstPin.Opacity = firstPin.FontScale = null;
appearance.FontScale = 1.5f;
Check(appearance.Reading(firstPin) == (0.75f, 1.5f), "Reset follows subsequent global changes");

var dark = new Configuration.Style { Color = 0xffdb0c11 };
Check(dark.ReadableColor == dark.Color && dark.HistoryAlpha == 160 && dark.Background(0.6f) == 0.6f,
    "Legacy styles preserve colour, history fade and background");
dark.Brightness = 0.5f;
Check(dark.ReadableColor == 0xffed8688u && dark.Color == 0xffdb0c11 && dark.HistoryAlpha == 208,
    "Brighten dark blue without modifying the base colour");
dark.Brightness = 1;
dark.BackgroundOpacity = 0.95f;
Check(dark.ReadableColor == 0xffffffff && dark.HistoryAlpha == 255 && dark.Background(0.6f) == 0.95f,
    "Full brightness and custom background opacity");
dark.BackgroundOpacity = 0;
Check(dark.Background(0.6f) == 0, "Explicit transparent background");
firstPin.PlayerNames.Add("Ava Moon");
Check(firstPin.ToggleSelf("Bea Bloom") && firstPin.PlayerNames.Count == 2 && secondPin.PlayerNames.Count == 0,
    "Add self to one pinned window");
Check(firstPin.ToggleSelf("Bea Bloom") && firstPin.PlayerNames.SetEquals(new[] { "Ava Moon" }),
    "Remove self while preserving the other speaker");
Check(!firstPin.ToggleSelf("") && firstPin.PlayerNames.Count == 1, "Ignore unavailable player name");

var mainView = new Configuration();
string[] singleSpeaker = new string[1], bothSpeakers = new string[2];
string[] Speakers(string? target, string? self) => mainView.MainSpeakers(target, self, singleSpeaker, bothSpeakers);
Check(Speakers("A", "B").SequenceEqual(new[] { "A" }), "Main defaults to target only");
mainView.IncludeSelf = true;
Check(Speakers("A", "B").SequenceEqual(new[] { "A", "B" }) && mainView.Windows.Count == 0,
    "Self joins the main view without creating a pin");
Check(Speakers("C", "B").SequenceEqual(new[] { "C", "B" }), "Self follows target changes");
Check(Speakers("B", "B").Length == 1 && Speakers(null, "B").Single() == "B" && Speakers(null, "").Length == 0,
    "Handle self target, no target and logout");
mainView.Renames["Old"] = "B";
Check(Speakers("Old", "B").Length == 1, "Linked self is shown once");
mainView.IncludeSelf = false;
Check(Speakers("A", "B").Single() == "A", "Remove self in place");
mainView.LockParticipants(true, "Original");
Check(mainView.ConversationTarget("New") == "Original" && mainView.ConversationTarget(null) == "Original",
    "Participant lock preserves target across selection changes");
mainView.LockParticipants(true, null);
Check(mainView.ConversationTarget("New") == null, "Lock an archive-only conversation");
mainView.LockParticipants(false, null);
Check(mainView.ConversationTarget("New") == "New", "Unlock resumes target following");
mainView.MainGroup.Opacity = 0.85f;
Check(mainView.MainBackground(dark) == 0.85f && mainView.MainBackground(null) == 0.85f,
    "Main opacity overrides every speaker background");
mainView.MainGroup.Opacity = null;
Check(mainView.MainBackground(dark) == 0f && mainView.MainBackground(null) == 0.6f,
    "Return to character and global background");
var visibility = new PluginState { Visible = true };
firstPin.visible = false;
Check(visibility.MainOpen && visibility.Visible, "Closing a pin leaves main open");
visibility.MainOpen = false;
Check(visibility.Visible, "Main close leaves the pin draw loop enabled");
visibility.Visible = true;
Check(visibility.MainOpen, "Reopening restores main window");

var members = new ParticipantActions();
var offlinePin = new Configuration.WindowConfiguration { PlayerNames = new SortedSet<string> { "A", "Old", "B" } };
var untouchedPin = new Configuration.WindowConfiguration { PlayerNames = new SortedSet<string> { "B" } };
Check(members.Remove(mainView, offlinePin, "B") && offlinePin.PlayerNames.SetEquals(new[] { "A" }),
    "Remove an offline speaker and linked previous name without a target");
Check(untouchedPin.PlayerNames.Contains("B") && mainView.Renames["Old"] == "B", "Removal is local to one pin");
Check(!members.Remove(mainView, offlinePin, "Missing") && members.Restore(offlinePin)
    && offlinePin.PlayerNames.SetEquals(new[] { "A", "Old", "B" }), "Undo restores exact membership");
Check(!members.Restore(offlinePin), "Undo is consumed once");
untouchedPin.Unread = 3;
untouchedPin.PulseUntil = 45;
Check(members.Remove(mainView, untouchedPin, "B") && untouchedPin.visible && untouchedPin.PlayerNames.Count == 0
    && untouchedPin.Unread == 0 && untouchedPin.PulseUntil == 0, "Empty pin stays open without stale alerts");
members.Dismiss("A");
Check(members.Follow("A") == null && members.Follow("A") == null, "Dismiss present target without retargeting");
Check(members.Follow("C") == "C" && members.Follow("A") == "A", "Changing target resumes normal following");

var root = Directory.CreateTempSubdirectory("whisperglass-test-").FullName;
var src = Directory.CreateDirectory(Path.Combine(root, "copy")).FullName;
var path = Path.Combine(src, "Ava Moon-Rose.log");
var time = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
const string a = "Ava Moon-Rose", b = "Bea Bloom", c = "Ava Moon";
var lines = new[] {
    "[2025-01-01 00:00:00 ST] Ava Moon-Rose: First",
    "[2025-01-01 00:00:00 ST] Ava Moon-Rose: Second",
    "[2025-01-01 00:00:01 ST] Ava Moon-Rose: Second",
    "[2025-01-01 00:00:02 ST] >> Bea Bloom: secret",
    "[2025-01-01 00:00:03 ST] You wave.",
    "invalid"
};
File.WriteAllLines(path, lines);
File.WriteAllLines(Path.Combine(src, a + ", " + b + ".log"), lines);
File.WriteAllLines(Path.Combine(Directory.CreateDirectory(Path.Combine(src,"global")).FullName,"day.log"), lines);
File.WriteAllLines(Path.Combine(src,b + ".log"), new[] { lines[3] });
var stamp = File.GetLastWriteTimeUtc(path);
var original = File.ReadAllBytes(path);
var migration = Path.Combine(root, "migration");
var origin = Directory.CreateDirectory(Path.Combine(migration, "Snooper Logs")).FullName;
var destination = Path.Combine(migration, "Whisperglass Logs");
var sourceLog = Path.Combine(origin, a + ".log");
File.WriteAllLines(sourceLog, new[] { lines[0], lines[0], lines[1], lines[3] });
File.WriteAllLines(Path.Combine(origin, b + ".log"), new[] { lines[3] });
var originalBytes = File.ReadAllBytes(sourceLog);
using (var merge = new Archive(destination))
{
    merge.Add(new ChatEntry(a, "First", XivChatType.Say, time.AddMilliseconds(10), false));
    merge.Add(new ChatEntry(a, "Second", XivChatType.Say, time.AddMilliseconds(20), false), key: "scene/42");
    merge.Add(new ChatEntry(b, "secret", XivChatType.TellOutgoing, time.AddSeconds(2), false), a);
    var summary = merge.ImportAll(default, _ => {});
    Check(summary.StartsWith("Imported 1 ") && merge.Recent(a).Count() == 4,
        "Skip live, scene and mirrored tell overlap but retain same-second repeats: " + summary);
    Check(merge.ImportAll(default, _ => {}).StartsWith("Imported 0 "), "Repeated automatic transfer is idempotent");
    Check(File.ReadAllBytes(sourceLog).SequenceEqual(originalBytes), "Full transfer leaves originals intact");
    File.AppendAllLines(sourceLog, Enumerable.Range(1,300).Select(i => lines[2] + i));
    using var pause = new CancellationTokenSource();
    try { merge.ImportAll(pause.Token, _ => pause.Cancel()); }
    catch (OperationCanceledException) { }
    merge.ImportAll(default, _ => {});
    Check(merge.Recent(a,500).Count() == 304, "Resume committed batches without losing or duplicating records");
}
File.WriteAllText(Path.Combine(destination, "ImportSnooper.once"), "");
Check(Archive.PrepareTransfer(destination) && !Archive.PrepareTransfer(destination), "One-shot migration request is consumed once");
using (var snapshot = new Archive(Directory.GetDirectories(destination, "BeforeImport-*").Single()))
    Check(snapshot.Recent(a,500).Count() == 304, "Pre-merge backup opens with original records");
var reordered = Directory.CreateDirectory(Path.Combine(root, "reordered")).FullName;
var moving = Path.Combine(reordered, a + ".log");
using (var shift = new Archive(Path.Combine(root,"shifted")))
{
    File.WriteAllLines(moving,new[]{lines[0],lines[1]});
    shift.Import(reordered,default);
    File.WriteAllLines(moving,new[]{lines[1],lines[0],lines[0]});
    Check(shift.Import(reordered,default).StartsWith("Imported 1 ") && shift.Recent(a).Count() == 3,
        "Shifted source rows do not duplicate history or collapse genuine repeats");
    Check(shift.Import(reordered,default).StartsWith("Imported 0 "), "Stable repeat import after a source edit");
}
var filteredRoot = Path.Combine(root, "filtered");
using (var limited = new Archive(filteredRoot))
{
    var cap = HistoryFilter.Create(a.ToUpperInvariant(), "", "", 2);
    Check(limited.Import(src,default,cap,true).StartsWith("Selected 2 messages from 1 file") &&
        !limited.Recent(a).Any(), "preview counts one file without writing");
    Check(limited.Import(src,default,cap).StartsWith("Imported 2 ") &&
        limited.Recent(a).All(m => m.Ticks >= time.AddSeconds(2).Ticks), "newest messages only");
    Check(limited.Import(src,default,HistoryFilter.Create(a,"2025-01-01","2025-01-01",0)).StartsWith("Imported 3 "),
        "widening range reuses original row identities");
    Check(limited.Import(src,default,HistoryFilter.Create(a,"2025-01-02","",0),true).StartsWith("Selected 0 "),
        "exclude earlier dates");
    Check(limited.Import(src,default,HistoryFilter.Create("Missing Person","","",3)).StartsWith("No matching"),
        "unknown name never imports everyone");
    Check(limited.Search("",false,0,new(),default,HistoryFilter.Create(b,"","",0)).Single().Body == "secret",
        "exact participant search");
    Check(limited.Search("",false,0,new(),default,HistoryFilter.Create(a,"","2024-12-31",0)).Count == 0,
        "archive date bounds");
    try { HistoryFilter.Create("", "2025-02-30", "", 1); throw new Exception(); }
    catch (ArgumentException) { Check(true, "invalid date rejected"); }
    try { HistoryFilter.Create("", "2025-02-01", "2025-01-01", 1); throw new Exception(); }
    catch (ArgumentException) { Check(true, "reversed dates rejected"); }
}
var large = Directory.CreateDirectory(Path.Combine(root, "large")).FullName;
File.WriteAllLines(Path.Combine(large, a + ".log"), Enumerable.Range(0, 350)
    .Select(i => $"[{time.AddSeconds(i):yyyy-MM-dd HH:mm:ss} ST] {a}: message {i}"));
using (var history = new Archive(Path.Combine(root, "window")))
{
    history.Import(large, default);
    var recent = history.Recent(a).ToList();
    Check(recent.Count == 300 && recent.First().Body == "message 349" && recent.Last().Body == "message 50",
        "window retrieves newest 300");
    Check(history.Search("",false,0,new(),default,HistoryFilter.Create(a,"2025-01-01","2025-01-01",0)).First().Body == "message 349",
        "filtered search newest first");
}
var config = new Configuration();
config.Renames[a] = c;
var pin = new Configuration.WindowConfiguration { PlayerNames = new SortedSet<string>{c,b} };
config.Windows[0] = pin;
using (var db = new Archive(root))
{
    Check(db.Import(src, default).StartsWith("Imported 5 "), "read character files and ignore aggregate copies");
    Check(db.Import(src, default).StartsWith("Imported 0 "), "repeat import");
    Check(File.ReadAllBytes(path).SequenceEqual(original) && stamp == File.GetLastWriteTimeUtc(path), "source unchanged");
    Check(db.Recent(a).Count() == 5 && db.Recent(b).Single().Body == "secret", "outgoing tell participants");
    Check(db.Recent(a).First().Body == "You wave.", "standard emote");
    var list = db.Search(c, false, 0, config.Renames, default);
    Check(list.Count == 5, "search linked name");
    Check(db.Search("",false,0,config.Renames,default,HistoryFilter.Create(c.ToLowerInvariant(),"","",0)).Count == 5,
        "linked participant filter ignores case");
    Check(!db.Recent("Unknown Name").Any(), "empty history for new targets");
    Check(db.Search("SECOND", false, 0, new(), default).Count == 2, "case insensitive search");
    list[0].Star = true;
    list[1].Note = "violet";
    Check(db.Save(list[0]) && db.Save(list[1]), "save annotations");
}
using (var chat = new ChatLog(config, root, null!))
{
    chat.Get(pin.PlayerNames);
    chat.FlushForTests();
    Check(chat.Get(pin.PlayerNames).Count == 5, "linked history and group deduplication");
    chat.Add(a, new ChatEntry(a,"new",XivChatType.Say, DateTime.UtcNow,false));
    Check(pin.Unread == 1 && chat.Get(pin.PlayerNames).Count == 6, "unread in pinned renamed group");
    config.EnableLogging = false;
    chat.Add(b, new ChatEntry(b,"temporary",XivChatType.Say,DateTime.UtcNow,false));
    Check(chat.Get(pin.PlayerNames).Count == 7 && !chat.Store.Search("temporary",false,0,new(),default).Any(), "session-only capture");
    Check(chat.Store.Search("",true,0,new(),default).Count == 1, "bookmark persistence");
    Check(chat.Store.Search("violet",false,0,new(),default).Count == 1, "note persistence");
    for (int i = 0; i < 55; i++)
        chat.Store.Add(new ChatEntry(a, "page " + i, XivChatType.Say, DateTime.UtcNow.AddSeconds(i), false));
    Check(chat.Store.Search("page ",false,1,new(),default).Count == 5, "search pagination");
    Check(chat.Store.Prune(0,time.AddYears(1)) == 0, "default keeps history");
    Check(chat.Store.Prune(30,time.AddYears(1)) == 3, "protect bookmarks and notes");
}
var docs = Path.Combine(root, "Documents");
var snooper = Directory.CreateDirectory(Path.Combine(docs, "Snooper Logs")).FullName;
File.WriteAllText(Path.Combine(snooper, "sentinel.log"), "unchanged");
var originalDb = Path.Combine(root, "Whisperglass.db");
var before = File.ReadAllBytes(originalDb);
using (File.Open(originalDb, FileMode.Open, FileAccess.Read, FileShare.None))
{
    try { Archive.PrepareFolder(root, docs); throw new Exception("copied locked database"); }
    catch (IOException) { Check(!File.Exists(Path.Combine(docs, "Whisperglass Logs", "Whisperglass.db")), "locked migration deferred"); }
}
var target = Archive.PrepareFolder(root, docs);
Check(target == Path.Combine(docs, "Whisperglass Logs"), "sibling archive folder");
using (var migrated = new Archive(target))
{
    Check(migrated.Search("",true,0,new(),default).Count == 1 &&
        migrated.Search("violet",false,0,new(),default).Count == 1, "upgrade preserves bookmarks and notes");
    migrated.Add(new ChatEntry(a, "after upgrade", XivChatType.Say, DateTime.UtcNow, false));
}
using (var reopened = new Archive(Archive.PrepareFolder(root, docs)))
    Check(reopened.Search("after upgrade",false,0,new(),default).Count == 1, "upgrade never overwrites newer data");
Check(before.SequenceEqual(File.ReadAllBytes(originalDb)), "old database remains unchanged");
Check(Directory.GetFiles(snooper).Length == 1 && File.ReadAllText(Path.Combine(snooper,"sentinel.log")) == "unchanged", "Snooper isolation");
var sceneFolder = Path.Combine(root, "scenes");
var sceneConfig = new Configuration();
sceneConfig.Renames[a] = c;
ChatEntry Post(string author, string body, int seconds, XivChatType type = XivChatType.Say) =>
    new(author, body, type, time.AddSeconds(seconds), false);
using (var reader = new Archive(Path.Combine(root,"reader")))
{
    reader.Add(Post(c,"unrelated",999));
    for (int i=0;i<325;i++) reader.Add(Post(a,"line-" + i,i/80), a);
    reader.Add(Post(b,"old-name",4));
    reader.Add(Post(c,"counterpart",5,XivChatType.TellOutgoing),b);
    reader.SaveNote(a,"unchanged");
    var firstPage = reader.ReadHistory([a,b],null,default);
    Check(firstPage.Lines.Length == 50 && firstPage.Lines[0].EndsWith("counterpart") &&
        firstPage.Lines[1].EndsWith("old-name"),"Read-only history includes linked speakers and tell counterparts");
    var all = firstPage.Lines.ToList();
    var cursor = firstPage.Older;
    reader.Add(Post(a,"arrived later",10));
    while (cursor != null && all.Count <= 327)
    {
        var older = reader.ReadHistory([a,b],cursor,default);
        all.AddRange(older.Lines);
        cursor = older.Older;
    }
    Check(all.Count == 327 && all.Distinct().Count() == 327 && all.Last().EndsWith("line-0") &&
        !all.Any(l => l.Contains("arrived later") || l.Contains("unrelated")),
        "Stable pages across identical timestamps, live arrivals and duplicate participant keys");
    Check(reader.ReadHistory([b],null,default).Lines.Length == 2 &&
        reader.ReadHistory(["Absent Speaker"],null,default).Lines.Length == 0,
        "Rare and empty histories are independent");
    Check(reader.NoteFor(a) == "unchanged" && reader.Recent(a,500).Count() == 326,
        "History browsing preserves messages and notes");
    try { reader.ReadHistory([a],null,new CancellationToken(true)); throw new Exception("History was not cancelled"); }
    catch (OperationCanceledException) { Check(true,"Closing a reader cancels its lookup"); }
}
using (var intelligence = new Archive(Path.Combine(root,"intelligence")))
{
    intelligence.Add(Post(a,"opening",0));
    intelligence.Add(Post(b,"other channel",1,XivChatType.Party));
    long anchor = intelligence.Add(Post(a,"middle",2));
    intelligence.Add(Post(b,"same channel",3));
    intelligence.Add(Post(a,"later",1900));
    var around = intelligence.Context(anchor,default);
    Check(around.Length == 3 && around[1].StartsWith("> ") && around[2].EndsWith("same channel"),
        "Context includes nearby same-channel messages in order");
    Check(intelligence.Search("channel",false,0,new(),default,null,(int)XivChatType.Party).Single().Body == "other channel",
        "Archive search combines channel and keyword");
    Check(intelligence.ReadHistory([a],null,default,"MID").Lines.Single().EndsWith("middle"),
        "Search within archived history");
    Check(intelligence.ReadHistory([a],null,default).Lines.Any(line=>line.Contains("Earlier session")),
        "Conversation session break after thirty minutes");
    var tell = intelligence.Add(Post(a,"private",4,XivChatType.TellIncoming));
    intelligence.Add(Post(b,"unrelated",5,XivChatType.TellIncoming));
    Check(intelligence.Context(tell,default).Length == 1,"Context isolates private correspondents");
    Check(intelligence.Context(-1,default).Length == 0,"Expired results have no context");
}
var libraryOptions = new Configuration();
libraryOptions.Favorites.Add(a);
libraryOptions.Searches["Events"] = new Configuration.SavedSearch { Term="arrival", Character=a, Bookmarks=true, Channel=(int)XivChatType.Party, From="2025-01-01" };
var readOptions = System.Text.Json.JsonSerializer.Deserialize<Configuration>(System.Text.Json.JsonSerializer.Serialize(libraryOptions))!;
Check(readOptions.Favorites.Contains(a) && readOptions.Searches["Events"].Channel == (int)XivChatType.Party &&
    readOptions.Searches["Events"].Bookmarks && readOptions.Searches["Events"].Term == "arrival","Favorites and saved search fields survive reload");
using (var recentReaders = new ChatLog(new Configuration(),Path.Combine(root,"recents"),null!))
{
    for(int i=0;i<25;i++) recentReaders.RememberReader("Reader " + i);
    recentReaders.RememberReader("Reader 18");
    Check(recentReaders.RecentReaders.Count == 12 && recentReaders.RecentReaders[0] == "Reader 18" &&
        recentReaders.RecentReaders.Distinct().Count()==12,"Recent history capped and deduplicated");
}
var layouts = new Configuration();
layouts.MainGroup.Channel = (int)XivChatType.Yell;
Check(layouts.SavePreset("Evening",new[] {a,b},null,a) && !layouts.SavePreset("Evening",new[]{c},null,c),
    "Named presets preserve an existing entry");
Check(!layouts.SavePreset("Empty",Array.Empty<string>(),null,a) && !layouts.SavePreset("#bad",new[]{b},null,a),
    "Reject empty and unsafe preset names");
var restoredLayouts = System.Text.Json.JsonSerializer.Deserialize<Configuration>(System.Text.Json.JsonSerializer.Serialize(layouts))!;
var evening = restoredLayouts.Presets["Evening"];
var privatePin = new Configuration.WindowConfiguration { Unread = 6, Locked = true, Opacity = 0.8f };
restoredLayouts.LoadPreset(evening,privatePin,c);
Check(privatePin.PlayerNames.SetEquals(new[] {b,c}) && privatePin.Shows(XivChatType.Yell) &&
    !privatePin.Shows(XivChatType.Say) && privatePin.Unread == 0 && privatePin.Locked && privatePin.Opacity == 0.8f,
    "Pin restores self for the current character without changing its appearance");
restoredLayouts.LoadPreset(evening,null,c);
Check(restoredLayouts.IncludeSelf && restoredLayouts.ParticipantsLocked && restoredLayouts.MainGroup.PlayerNames.SetEquals(new[]{b}) &&
    restoredLayouts.ConversationTarget("Unrelated") == null, "Main preset stays in place without target changes");
privatePin.PlayerNames.Clear();
Check(evening.Speakers.Single() == b && restoredLayouts.MainGroup.PlayerNames.Contains(b),
    "Preset and restored conversations do not share editable memberships");
restoredLayouts.Windows[1] = privatePin;
privatePin.PlayerNames.Add(b);
restoredLayouts.Windows[2] = new Configuration.WindowConfiguration {PlayerNames = new SortedSet<string>{b}};
using (var filtered = new ChatLog(restoredLayouts,Path.Combine(root,"channel-check"),null!))
{
    filtered.Add(b,Post(b,"only all",0));
    filtered.Add(b,Post(b,"also yell",1,XivChatType.Yell));
    filtered.FlushForTests();
    Check(privatePin.Unread == 1 && restoredLayouts.Windows[2].Unread == 2 &&
        filtered.Store.Recent(b).Count() == 2,"Independent channel views count unread without filtering archived messages");
}
var originalPost = Post(a,"The door opens (+)",0);
var parts = new[] { originalPost, Post(b,"Who is there?",1), Post(a,"(+) slowly.",3) };
var reconstructed = Posts.Join(parts);
Check(reconstructed.Count == 2 && reconstructed[0].Message == "The door opens slowly." &&
    reconstructed[1].Sender == b && originalPost.Message.EndsWith("(+)"), "join across speakers without changing originals");
Check(Posts.Join(new[]{Post(a,"[1/3] first",1), Post(a,"[2/3] next",2), Post(a,"[3/3] last",3)})
    .Single().Message == "first next last", "numbered posts");
Check(Posts.Join(new[]{Post(a,"[1/3] first",1), Post(a,"[3/3] last",3)}).Count == 2, "missing part remains separate");
Check(Posts.Join(new[]{originalPost, Post(a,"late",181)}).Count == 2, "continuation expires");
Check(Posts.Join(new[]{originalPost, Post(a,"other",1,XivChatType.CustomEmote)}).Count == 2, "channel boundary");
Check(Posts.Join(new[]{Post(a,"test >>",1,XivChatType.TellIncoming),Post(a,"next",2,XivChatType.TellIncoming)}).Count == 2,
    "private messages stay separate");
Check(Posts.Join(new[]{Post(a,"one",1), Post(a,"two",2)}).Count == 2,"ordinary messages stay separate");

using (var chat = new ChatLog(sceneConfig, sceneFolder, null!))
{
    var rec = chat.Recorder;
    var scene = chat.Store.CreateScene("Bridge at dusk", a);
    var second = chat.Store.CreateScene("Later", b);
    Check(scene.Id != second.Id && scene.Id > 0, "unique scene identities");
    rec.ChangeMember(scene, c, true);
    Check(scene.Members.Count == 1, "linked participants are unique");
    chat.Add(a, Post(a,"before",0));
    rec.Start(scene);
    try { rec.Start(second); throw new Exception(); }
    catch (InvalidOperationException) { Check(true, "only one scene can record"); }
    chat.Add(b, Post(b,"unlisted",1));
    chat.Add(c, Post(c,"hello",2));
    rec.ChangeMember(scene,b,true);
    chat.Add(b, Post(b,"reply",3,XivChatType.CustomEmote));
    chat.Add(b, Post(b,"private",4,XivChatType.TellIncoming));
    chat.Add(b, Post(b,"party",5,XivChatType.Party));
    chat.Add(b, Post(b,"outgoing",6,XivChatType.TellOutgoing),a);
    rec.ChangeMember(scene,b,false);
    chat.Add(b,Post(b,"removed",7));
    rec.Pause();
    chat.Add(c,Post(c,"paused",8));
    chat.FlushForTests();
    chat.Store.Import(src,default);
    chat.FlushForTests();
    Check(chat.Store.Transcript(scene,0).Select(m => m.Body).SequenceEqual(new[]{"reply","hello"}),
        "participant, channel, removal, import and pause boundaries");
    Check(!chat.Store.Transcript(second,0).Any(),"separate transcripts");
    chat.Store.SaveNote(b,"character note");
    chat.Store.SaveNote(b,"updated note");
    Check(chat.Store.NoteFor(a) == "" && chat.Store.NoteFor(b) == "updated note","independent character notes");
    sceneConfig.EnableLogging = false;
    try { rec.Start(scene); throw new Exception(); }
    catch (InvalidOperationException) { Check(true,"respects disabled logging"); }
    sceneConfig.EnableLogging = true;
    rec.Start(scene);
    chat.Add(c,Post(c,"continued",9));
}
using (var chat = new ChatLog(sceneConfig, sceneFolder, null!))
{
    var scene = chat.Store.Scenes().Single(s => s.Title == "Bridge at dusk");
    Check(chat.Recorder.Active == null && scene.Members.SequenceEqual(new[]{a}) &&
        chat.Store.Transcript(scene,0).Count == 3,"reload preserves history and starts paused");
    Check(chat.Store.NoteFor(b) == "updated note","character note persists");
    chat.Recorder.Start(scene);
    for(int i=0;i<101;i++) chat.Add(c,Post(c,"post"+i,10+i));
    chat.FlushForTests();
    Check(chat.Store.Transcript(scene,0).Count == 101 && chat.Store.Transcript(scene,1).Count == 4,
        "scene pagination");
    chat.Recorder.Finish(scene);
    chat.FlushForTests();
    Check(chat.Recorder.Active == null && chat.Store.Scenes().Single(s => s.Id == scene.Id).Ended > 0,
        "end stops recording permanently");
    try { chat.Recorder.Start(scene); throw new Exception(); }
    catch (InvalidOperationException) { Check(true,"ended scene stays closed"); }
    var version = chat.CacheVersion;
    chat.Store.Prune(1,time.AddDays(4));
    chat.Refresh();
    Check(chat.CacheVersion > version, "transcript refresh signal after pruning");
    Check(!chat.Store.Transcript(scene,0).Any() && chat.Store.NoteFor(b) == "updated note","retention removes scene messages without removing character notes");
}
var channelFolder = Directory.CreateDirectory(Path.Combine(root, "channels")).FullName;
using (var legacy = new LiteDB.LiteDatabase(Path.Combine(channelFolder, "Whisperglass.db")))
{
    legacy.GetCollection("scenes").Insert(new LiteDB.BsonDocument
    {
        ["_id"] = 1, ["Title"] = "Legacy", ["Members"] = new LiteDB.BsonArray { a }
    });
}
using (var chat = new ChatLog(new Configuration(), channelFolder, null!))
{
    var scene = chat.Store.Scenes().Single();
    var rec = chat.Recorder;
    Check(scene.Selected(XivChatType.Say) && scene.Selected(XivChatType.StandardEmote) &&
        !scene.Selected(XivChatType.Party) && !scene.Selected(XivChatType.Yell), "legacy scene defaults");
    rec.Start(scene);
    chat.Add(a, Post(a, "before", 0, XivChatType.Party));
    rec.SetChannel(scene, XivChatType.Party, true);
    rec.SetChannel(scene, XivChatType.Yell, true);
    rec.SetChannel(scene, XivChatType.Say, false);
    rec.SetChannel(scene, XivChatType.CustomEmote, false);
    chat.Add(a, Post(a, "party", 1, XivChatType.Party));
    chat.Add(a, Post(a, "cross", 2, XivChatType.CrossParty));
    chat.Add(a, Post(a, "yell", 3, XivChatType.Yell));
    chat.Add(b, Post(b, "stranger", 4, XivChatType.Party));
    chat.Add(a, Post(a, "excluded", 5, XivChatType.Say));
    chat.Add(a, Post(a, "excluded", 6, XivChatType.StandardEmote));
    rec.SetChannel(scene, XivChatType.Yell, false);
    chat.Add(a, Post(a, "after", 7, XivChatType.Yell));
    chat.FlushForTests();
    Check(chat.Store.Transcript(scene,0).Select(m => m.Body).SequenceEqual(new[]{"yell","cross","party"}),
        "live selection, participant boundaries and cross-world party");
    Check(chat.Store.CreateScene("Independent",a).Channels.Count == 2 &&
        !chat.Store.Scenes().First().Selected(XivChatType.Party), "independent scene channels");
    try { rec.SetChannel(scene, XivChatType.TellIncoming, true); throw new Exception(); }
    catch (InvalidOperationException) { Check(true, "private tells unavailable"); }
}
var allowed = new Configuration();
using (var chat = new ChatLog(allowed, channelFolder, null!))
{
    var scene = chat.Store.Scenes().Single(s => s.Title == "Legacy");
    var rec = chat.Recorder;
    Check(scene.Channels.Count == 1 && scene.Selected(XivChatType.Party), "channel selections persist");
    rec.Start(scene);
    allowed.AllowedChatTypes.Remove(XivChatType.Party);
    Check(rec.KeyFor(Post(a,"excluded",10,XivChatType.CrossParty)) == "", "global channel setting wins");
    rec.SetChannel(scene, XivChatType.Ls2, true);
    Check(rec.KeyFor(Post(a,"only LS2",11,XivChatType.Ls2)) == scene.Key &&
        rec.KeyFor(Post(a,"not LS1",12,XivChatType.Ls1)) == "", "individual linkshell selection");
    rec.SetChannel(scene, XivChatType.Ls2, false);
    Check(rec.Active == null, "no enabled channels pauses recording");
    rec.Finish(scene);
    try { rec.SetChannel(scene,XivChatType.Yell,true); throw new Exception(); }
    catch (InvalidOperationException) { Check(true, "ended selections locked"); }
}
Check(Posts.Join(new[]{Post(a,"one (+)",1,XivChatType.Party), Post(a,"two",2,XivChatType.Party)}).Single().Message == "one two"
    && Posts.Join(new[]{Post(a,"one (+)",1,XivChatType.Party),Post(a,"two",2,XivChatType.Yell)}).Count == 2,
    "party continuations stay in their channel");
var viewport = new VirtualRows();
viewport.Reset(30000, 20);
viewport.Measure(10, 60);
Check(viewport.First(0) == 0 && viewport.First(199) == 9 && viewport.First(200) == 10 &&
    viewport.First(259) == 10 && viewport.First(260) == 11, "wrapped row boundaries");
Check(viewport.Total == 600040 && viewport.First(4000+500) - viewport.First(4000) == 25,
    "500 pixel viewport needs 25 of 30000 uniform rows");
viewport.Reset(0, 20);
Check(viewport.First(0) == 0 && viewport.Total == 0, "empty viewport");

using (var directory = new Archive(Path.Combine(root, "directory")))
{
    directory.Add(Post(a, "private text", 1), b);
    directory.Add(Post(a, "more", 2));
    directory.Add(Post(c, "other", 3));
    Check(directory.ParticipantNames(default).SequenceEqual(new[] { c, a, b }),
        "Directory lists distinct senders and tell counterparts without messages or blanks");
    bool cancelled = false;
    try { directory.ParticipantNames(new CancellationToken(true)); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled, "Directory loading can be cancelled on unload");
}

var picker = new Configuration();
picker.Renames["Earlier Name"] = a;
picker.Styles[a] = new Configuration.Style { Nickname = "Blue" };
string[] archivedNames = ["Earlier Name", a, b];
Check(ArchiveSpeakers.Match(archivedNames, picker, " bLuE ").Single() == a,
    "Nickname search returns one current speaker across linked names");
Check(ArchiveSpeakers.Match(archivedNames, picker, "earl").Single() == a &&
    ArchiveSpeakers.Match(archivedNames, picker, "").Count == 2, "Browse and search prior archived names");
var partialNames = new[] { "Vala Moon", "Valant Rose", "Other Star" };
var nameFilter = new Configuration();
var shortlist = ArchiveSpeakers.Match(partialNames,nameFilter," vAlA ");
Check(shortlist.Count == 2 && ArchiveSpeakers.ResolveHistory(shortlist,"Vala") == null,
    "Partial history command asks for a choice on ambiguous names");
Check(ArchiveSpeakers.ResolveHistory(ArchiveSpeakers.Match(partialNames,nameFilter,"moo"),"moo") == "Vala Moon",
    "Unique partial player name opens read-only history directly");
Check(ArchiveSpeakers.ResolveHistory(shortlist,"VALA MOON") == "Vala Moon" &&
    ArchiveSpeakers.ResolveHistory(new List<string>{"Vala Moon"},"") == null,
    "Full names take priority and blank history lookup never auto-opens");
Check(ArchiveSpeakers.ResolveHistory(ArchiveSpeakers.Match(archivedNames,picker,"Blue"),"blue") == a &&
    ArchiveSpeakers.ResolveHistory(ArchiveSpeakers.Match(archivedNames,picker,"missing"),"missing") == null &&
    picker.MainGroup.PlayerNames.Count == 0 && picker.Windows.Count == 0,
    "Nickname lookup and no-match lookup never change memberships");
var joined = new List<string>();
var dedup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
ICollection<string> Resolve(string? targetName) => picker.WithArchived(
    picker.MainSpeakers(targetName, "Current Player", singleSpeaker, bothSpeakers), joined, dedup);
Check(ArchiveSpeakers.Add(picker, null, Resolve(null), a, "Current Player") &&
    Resolve(null).Single() == a && picker.Windows.Count == 0, "Add offline speaker without target or new pin");
Check(Resolve("Earlier Name").Count == 1 && Resolve(b).SequenceEqual(new[] { b, a }),
    "Archived members remain when targeting someone else without duplicating a linked target");
Check(!ArchiveSpeakers.Add(picker, null, Resolve(null), "Earlier Name", "Current Player"),
    "Duplicate previous name ignored");
var separate = new Configuration.WindowConfiguration();
Check(ArchiveSpeakers.Add(picker, separate, separate.PlayerNames, b, "Current Player") &&
    separate.PlayerNames.SetEquals(new[] { b }) && Resolve(null).Single() == a,
    "Archive additions to a pin leave the main window alone");
Check(ArchiveSpeakers.Add(picker, null, Resolve(null), "Current Player", "Current Player") &&
    picker.IncludeSelf && picker.MainGroup.PlayerNames.Count == 1, "Self from archive uses the existing self toggle");
var undoAddition = new ParticipantActions();
Check(undoAddition.Remove(picker, picker.MainGroup, a) && !Resolve(null).Contains(a) &&
    undoAddition.Restore(picker.MainGroup) && Resolve(null).Contains(a), "Remove and undo main archive membership");
var restoredPicker = System.Text.Json.JsonSerializer.Deserialize<Configuration>(
    System.Text.Json.JsonSerializer.Serialize(picker));
Check(restoredPicker!.MainGroup.PlayerNames.Contains(a), "Main archive membership survives configuration serialization");

var safety = Path.Combine(root, "safety");
using (var check = new Archive(safety))
{
    check.Add(Post(a, "preserved", 1));
    check.SaveNote(a, "kept");
    var sampleScene = check.CreateScene("Safe", a);
    check.Add(Post(b, "recorded", 2), key: sampleScene.Key);
    var stage = Protection.Stage(check);
    check.Add(Post(a, "after snapshot", 3));
    Protection.Publish(stage, true, default);
    var copy = Protection.List(safety).Single();
    Check(Protection.Verify(copy, default) == 2, "Verified point-in-time checkpoint");
    var recovered = Protection.Recover(copy, safety, default);
    using var reopenedCopy = new Archive(recovered);
    Check(reopenedCopy.NoteFor(a) == "kept" && reopenedCopy.Transcript(reopenedCopy.Scenes().Single(),0).Single().Body == "recorded"
        && check.Recent(a).Count() == 2, "Recover notes and scene transcript without replacing active archive");
}

var protectionTest = Path.Combine(root, "rotation");
using (var archive = new Archive(protectionTest))
{
    var marked = Post(a,"marked",1);
    archive.Add(marked, a);
    var bookmark = archive.Recent(a).Single();
    bookmark.Note = "saved annotation";
    bookmark.Star = true;
    archive.Save(bookmark);
    Check(Protection.Due(protectionTest, DateTime.UtcNow), "Initial backup due");
    Protection.Publish(Protection.Stage(archive),false,default);
    string manual = Protection.List(protectionTest).Single();
    for (int i=0;i<5;i++) Protection.Publish(Protection.Stage(archive),true,default);
    var backups = Protection.List(protectionTest);
    Check(backups.Length == 4 && backups.Contains(manual), "Rotate only the three daily backups and preserve manual copies");
    Check(!Protection.Due(protectionTest,DateTime.UtcNow) && Protection.Due(protectionTest,DateTime.UtcNow.AddDays(2)),
        "Daily schedule avoids repeated backups on reload");
    using (var copy = new Archive(Protection.Recover(manual, protectionTest, default)))
        Check(copy.Recent(a).Single() is { Star:true, Note:"saved annotation" }, "Bookmark and annotation recovery");
    using (var damage = File.OpenWrite(Path.Combine(manual, Protection.Database))) damage.SetLength(8192);
    try { Protection.Recover(manual,protectionTest,default); throw new Exception("Corrupt snapshot accepted"); }
    catch (InvalidDataException) { Check(archive.Recent(a).Single().Star, "Reject corruption without changing live records"); }
    var stage = Protection.Stage(archive);
    try { Protection.Publish(stage,true,new CancellationToken(true)); throw new Exception("Cancelled snapshot published"); }
    catch (OperationCanceledException) { Protection.DiscardStage(stage); }
    Check(!Directory.Exists(stage) && Protection.List(protectionTest).Length == 4, "Interrupted snapshot never replaces a completed one");
}
var scheduledRoot = Path.Combine(root,"schedule");
var scheduledFolder = Path.Combine(scheduledRoot,"Whisperglass Logs");
var previousFolder = Directory.CreateDirectory(Path.Combine(scheduledRoot,"previous")).FullName;
using (var seed = new Archive(scheduledFolder)) seed.Add(Post(a,"recoverable",1));
using (var daily = new ChatLog(new Configuration(),scheduledFolder,null!,previousFolder))
{
    daily.FlushForTests();
    Check(SpinWait.SpinUntil(()=>!daily.Busy,TimeSpan.FromSeconds(10)) && daily.Backups.Length == 1,
        "Scheduled backup completes without a manual request");
}
File.Move(Path.Combine(scheduledFolder,Protection.Database),Path.Combine(scheduledRoot,"missing.db"));
using (var missing = new ChatLog(new Configuration(),scheduledFolder,null!,previousFolder))
{
    Check(SpinWait.SpinUntil(()=>missing.WriteFailed && missing.Backups.Length == 1 && !missing.Busy,TimeSpan.FromSeconds(5))
        && !File.Exists(Path.Combine(scheduledFolder,Protection.Database)), "Missing archive never becomes an empty replacement");
    Check(missing.Maintain(ChatLog.Operation.Recover,missing.Backups.Single()) &&
        SpinWait.SpinUntil(()=>!missing.Busy,TimeSpan.FromSeconds(10)) &&
        Directory.GetDirectories(scheduledFolder,"Recovered-*").Length == 1, "Recovery works when the active database cannot open");
}
var interruptedRoot = Path.Combine(root,"interrupted");
using (var beforeCrash = new Archive(interruptedRoot))
{
    var savedScene = beforeCrash.CreateScene("Interrupted",a);
    beforeCrash.SetRecording(savedScene.Id);
    beforeCrash.Add(Post(a,"captured",1),key:savedScene.Key);
}
using (var afterCrash = new ChatLog(new Configuration(),interruptedRoot,null!))
{
    afterCrash.FlushForTests();
    var scene = afterCrash.Store.Scenes().Single();
    Check(afterCrash.InterruptedScene == scene.Id && afterCrash.Recorder.Active == null &&
        afterCrash.Store.Transcript(scene,0).Count == 1,"Interrupted scene reopens paused with its transcript");
    afterCrash.Recorder.Start(scene);
    afterCrash.FlushForTests();
    Check(afterCrash.Store.PendingScene() == scene.Id && afterCrash.InterruptedScene == 0, "Explicit resume updates the recovery marker");
}
using (var clean = new Archive(interruptedRoot))
    Check(clean.PendingScene() == 0,"Normal unload clears active marker");
var guarded = new Configuration { ResultBudgetMs = 200 };
Check(guarded.ResultBudget == 2, "Cap the queue pump budget");
guarded.ResultBudgetMs = float.NaN;
Check(guarded.ResultBudget == 0.55, "Invalid queue pump budget falls back safely");

var perf = Path.Combine(root, "perf");
using (var db = new Archive(perf))
    db.Add(Post(a, "existing", 1));
using (var chat = new ChatLog(new Configuration(),perf,null!))
{
    using var gate = new ManualResetEventSlim();
    using var entered = new ManualResetEventSlim();
    int main = Environment.CurrentManagedThreadId, applyThread = 0, dbThread = 0;
    chat.Submit(db => {
        entered.Set();
        if (!gate.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
        return Environment.CurrentManagedThreadId;
    }, id => { dbThread = id; applyThread = Environment.CurrentManagedThreadId; }, e => throw new Exception(e));
    if (!entered.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
    try
    {
        chat.Get(new[]{a});
        chat.Add(a, Post(a, "while loading", 2));
        Check(chat.Completed == 0 && chat.Get(new[]{a}).Single().Message == "while loading",
            "blocked storage leaves incoming messages immediately visible");
    }
    finally { gate.Set(); }
    chat.FlushForTests();
    Check(main == applyThread && main != dbThread, "database off-thread, response on caller");
    Check(chat.Get(new[]{a}).Select(e=>e.Message).SequenceEqual(new[]{"existing","while loading"}),
        "arrivals survive history completion in order");
    chat.Add(b, Post(b, "new before read", 3));
    var pair = new[]{a,b};
    chat.Get(pair);
    chat.FlushForTests();
    var ready = chat.Get(pair);
    Check(ready.Count == 3, "live events already in history are not duplicated");
    long merges = chat.Merges;
    for(int i=0;i<100;i++) chat.Get(pair);
    Check(chat.Merges == merges && ReferenceEquals(ready,chat.Get(pair)), "reuse unchanged group");
    var mutable = new[] {a};
    Check(chat.Get(mutable).Count == 2,"First target history");
    mutable[0] = b;
    Check(chat.Get(mutable).Count == 1,"Reused target array never returns the last speaker");
    chat.Get(pair);
    chat.Add("Other Speaker", Post("Other Speaker","unrelated",4));
    Check(ReferenceEquals(ready,chat.Get(pair)), "unrelated chat does not invalidate group");
    chat.Add(a,Post(a,"changed",5));
    Check(chat.Get(pair).Count == 4 && chat.Merges == merges+1,"rebuild changed group once");
    chat.Resize(16,25);
    for(int i=0;i<400;i++) chat.Add(a,Post(a,"burst"+i,10+i));
    Check(chat.Get(new[]{a}).Count == 25, "bounded live buffer");
    for(int i=0;i<38;i++) chat.Add("Actor "+i,Post("Actor "+i,"evict",500+i));
    Check(chat.Buffered == 16,"character cache eviction");
}
using (var db = new Archive(perf))
    Check(db.Recent(a).First().Body == "burst399" && db.Recent("Actor 37").Count() == 1,
        "shutdown drains queued writes even after eviction");
using (var chat = new ChatLog(new Configuration { CharacterLimit=16, EnableLogging=false }, perf,null!))
{
    var crowd=Enumerable.Range(0,20).Select(i => "Actor "+i).ToArray();
    for (int round=0;round<4;round++) { chat.Get(crowd); chat.FlushForTests(); }
    var stable=chat.Get(crowd);
    Check(stable.Count==20 && chat.Loading==0 && ReferenceEquals(stable,chat.Get(crowd)),
        "oversized group does not thrash the cache");
    chat.Add(a,Post(a,"session-only",720));
    chat.Refresh();
    chat.Get(new[]{a});
    chat.FlushForTests();
    Check(chat.Get(new[]{a}).Any(e=>e.Message=="session-only"), "cache refresh preserves recent unsaved chat");
}
var options = new Configuration();
options.Styles[a] = new Configuration.Style { Nickname = "Moon" };
var signals = new Resonance(options);
signals.ChangePlayer(a);
var rs = options.Resonance;
rs.Keywords.Add(new Keyword { Text="bridge", ExactCase=true, Whole=true, Color=123 });
rs.Keywords.Add(new Keyword { Text="Moon", Color=456 });
var example = Post(b,"Moon, meet at the bridge. Moonlight BRIDGE",0);
signals.Analyze(example);
Check(example.Marks?.Count == 2 && example.Marks[0].Start == 0 && example.Marks[1].Color == 123,
    "nickname, whole word, case and overlapping rule priority");
var spans = example.Marks;
signals.Analyze(example);
Check(ReferenceEquals(spans,example.Marks),"reuse highlights on repeat draw");
Check(signals.Receive(example,null,false,false,false,0)==null && signals.Inbox.Count==1,"quiet defaults");
rs.Popups=true;
Check(signals.Receive(example,null,false,false,false,1)?.Reason=="Mention","mention popup");
Check(signals.Receive(example,null,false,false,false,500)==null,"cooldown");
Check(signals.Receive(example,null,false,true,false,7000)==null &&
    signals.Receive(example,null,false,false,true,8000)==null,"combat and cutscene suppression");
Check(signals.Receive(Post(a,"bridge",0),null,false,false,false,9000)?.Reason=="Keyword" &&
    signals.Receive(new ChatEntry(b,"bridge",XivChatType.Say,time,true),null,false,false,false,9000)==null,
    "alert on live self matches but never history");
Check(signals.Receive(Post(b,"bridge",0),null,false,false,false,9000)?.Reason=="Keyword","cooldown expiry");
rs.KeywordSoundsOnly=false;
rs.Contacts[b] = new Contact {Priority=true,Sound=3};
Check(signals.Receive(Post(b,"ordinary",0),null,false,false,false,15000)?.Sound == Whisperglass.SeFunctions.Sounds.Sound03,
    "individual sound override");
rs.Contacts[b].Muted=true;
Check(signals.Receive(example,null,true,false,false,23000)==null,"mute overrides target and mentions");
rs.Contacts.Clear();
signals.Receive(Post(b,"sent",0,XivChatType.TellOutgoing),null,false,false,false,24000);
Check(signals.Awaiting.ContainsKey(b),"outgoing tell tracked");
signals.Receive(Post(b,"received",0,XivChatType.TellIncoming),null,false,false,false,25000);
Check(!signals.Awaiting.ContainsKey(b),"incoming reply clears pending tell");
rs.ExtraOoc="//";
rs.View=1;
Check(new[]{"((note))","[[note]]","(OOC) note","OOC: note","// note"}.All(t=>!signals.Visible(Post(b,t,0))) &&
    signals.Visible(Post(b,"She smiles (quietly).",0)),"IC view and custom OOC prefix");
rs.View=2;
Check(signals.Visible(Post(b,"((test))",0)) && !signals.Visible(Post(b,"test",0)),"OOC view");
rs.View=0;
using(var chat=new ChatLog(options,Path.Combine(root,"resonance"),null!))
{
    var scene=chat.Store.CreateScene("Private rehearsal",b);
    chat.Recorder.Options(scene,true,false,true,29);
    chat.Recorder.Start(scene);
    var ooc=Post(b,"// note",0);
    chat.Add(b,ooc);
    chat.Add(b,Post(b,"in scene",1));
    chat.FlushForTests();
    Check(chat.Store.Recent(b).Count()==2 && chat.Store.Transcript(scene,0).Single().Body=="in scene",
        "scene excludes OOC without deleting archive originals");
    Check(chat.Store.Scenes().Single().Sound == 29, "scene sound survives save");
    Check(chat.Store.Scenes().Single().ExcludeOoc && chat.Store.Scenes().Single().NotifyPosts,"scene settings persist");
    Check(signals.Receive(Post(b,"ordinary",0),scene,false,false,false,30000)?.Reason=="Scene" &&
        signals.Activity.ContainsKey(b),"scene alerts and participant activity");
    chat.Recorder.Options(scene,false,true,false);
    Check(signals.Receive(example,scene,true,false,false,40000)==null,"scene mute");
}
for(int i=0;i<100;i++) signals.Receive(example,null,false,false,false,50000+i);
Check(signals.Inbox.Count==50,"bounded alert history");
rs.Popups=false;
rs.Pulse=true;
Check(signals.Receive(example,null,false,false,false,69000)?.Pulse == true,
    "independent pinned title indicator");
signals.ChangePlayer("");
Check(signals.Inbox.Count==0 && signals.Activity.Count==0,"session clears at logout");
var soundConfig = new Configuration { SoundAlerts = Sounds.Ring };
var rules = soundConfig.Resonance;
rules.Cooldown = 0;
rules.Popups = true;
rules.Sound = 3;
rules.FullNameSound = 17;
rules.NicknameSound = 18;
rules.Keywords.Add(new Keyword { Text="rose", Sound=19 });
rules.Keywords.Add(new Keyword { Text="thorn", Sound=20 });
rules.Keywords.Add(new Keyword { Text="silent", Sound=0 });
rules.Keywords.Add(new Keyword { Text="default", Sound=-1 });
rules.Keywords.Add(new Keyword { Text="visual", Notify=false, Sound=21 });
soundConfig.Styles[a] = new Configuration.Style { Nickname = "Moon" };
var mixer = new Resonance(soundConfig);
mixer.ChangePlayer(a);
long clock = 0;
Sounds? Tone(string message, bool target=false, Scene? scene=null) =>
    mixer.Receive(Post(b,message,0),scene,target,false,false,clock)?.Sound;
Check(Enumerable.Range(0,SoundsExtensions.Last+1).All(i => SoundsExtensions.FromIdx(i).ToIdx()==i), "sound choices round trip");
Check(rules.KeywordSoundsOnly && Tone("ordinary",true)==null, "ordinary target chat silent by default");
var visualScene = new Scene { NotifyPosts=true, Sound=29 };
rules.Contacts[b] = new Contact { Priority=true, Sound=26 };
rules.Cooldown=5;
Check(mixer.Receive(Post(b,"ordinary",0),visualScene,true,false,false,clock) is { Sound: Sounds.None, Popup:true },
    "priority and scene notifications stay visual");
Check(Tone("rose "+a,true,visualScene)==Sounds.LevelUp, "keyword ignores overlapping mention, speaker and scene tones and visual cooldown");
rules.Cooldown=0;
Check(Tone("visual",true,visualScene)==Sounds.None && Tone("silent",true,visualScene)==Sounds.None &&
    Tone("default",true,visualScene)==Sounds.Sound03, "only enabled keyword rules get the keyword fallback");
rules.Contacts.Clear();
Check(Tone(a,true)==Sounds.None && Tone("Moon")==Sounds.None && Tone("roses",true)==null, "name-only and partial whole-word matches stay silent");
Check(mixer.Receive(Post(a,"rose",0),null,false,false,false,clock)?.Sound==Sounds.LevelUp,
    "own keywords remain audible in keyword-only mode");
Check(soundConfig.AllowedChatTypes.All(channel =>
    mixer.Receive(Post(b,"rose",0,channel),null,false,false,false,clock)?.Sound==Sounds.LevelUp),
    "keyword matching across all enabled chat types");
rules.KeywordSoundsOnly=false;
Check(Tone(a)==Sounds.Gem && Tone("Moon")==Sounds.GruntAngry, "separate full name and nickname");
Check(Tone("rose")==Sounds.LevelUp && Tone("thorn")==Sounds.PeasantAngry, "independent phrases");
Check(Tone("thorn rose")==Sounds.LevelUp && Tone("rose "+a)==Sounds.Gem, "one sound in rule priority order");
Check(Tone("default")==Sounds.Sound03 && Tone("ordinary",true)==Sounds.Ring, "default and custom target sound");
Check(Tone("silent",true)==Sounds.None && Tone("visual")==null, "silence and highlight-only phrases");
var soundingScene = new Scene { NotifyPosts=true, Sound=29 };
Check(Tone("post",true,soundingScene)==Sounds.TrapCard && Tone("rose",true,soundingScene)==Sounds.LevelUp, "scene precedence");
rules.Keywords.Add(new Keyword { Text="gold", Sound=35 });
int beforeOwn = mixer.Inbox.Count;
Check(mixer.Receive(Post(a,"gold gold",0),soundingScene,true,false,false,0)?.Sound == Sounds.Gold &&
    mixer.Inbox.Count == beforeOwn+1, "one own keyword alert even for repeated matches");
Check(mixer.Receive(Post(a,"ordinary",0),soundingScene,true,false,false,0)==null &&
    mixer.Receive(Post(a,"visual",0),null,false,false,false,0)==null, "no self target, scene or highlight-only alerts");
Check(mixer.Receive(Post(a,"Moon",0,XivChatType.Party),null,false,false,false,0)?.Sound==Sounds.GruntAngry &&
    mixer.Receive(Post(a,a,0,XivChatType.Yell),null,false,false,false,0)?.Sound==Sounds.Gem, "own nickname and name in party and yell");
rules.AlertOnOwnMatches=false;
Check(mixer.Receive(Post(a,"gold",0),null,false,false,false,0)==null && Tone("gold")==Sounds.Gold, "own match opt-out");
rules.AlertOnOwnMatches=true;
rules.Cooldown=5;
clock = 10000;
Check(mixer.Receive(Post(b,"gold",0,XivChatType.TellOutgoing),null,false,false,false,clock++)?.Sound==Sounds.Gold &&
    mixer.Awaiting.ContainsKey(b) && mixer.Inbox.Last().Sender==a &&
    mixer.Receive(Post(a,"gold",0),null,false,false,false,clock++)==null &&
    mixer.Receive(Post(b,"gold",0,XivChatType.TellIncoming),null,false,false,false,clock++)?.Sound==Sounds.Gold,
    "outgoing keyword uses own cooldown and preserves recipient reply alerts");
rules.Cooldown=0;
Check(mixer.Receive(Post(a,"gold",0),new Scene { MuteAlerts=true },false,false,false,clock)==null &&
    mixer.Receive(Post(a,"gold",0),null,false,true,false,clock)==null, "own matches respect mute and quiet mode");
rules.Contacts[b] = new Contact { Sound=26, Priority=true };
Check(Tone("rose",true,soundingScene)==Sounds.Warcraft339, "custom contact overrides overlapping matches");
rules.Contacts[b].Muted=true;
Check(Tone("rose",true,soundingScene)==null, "mute silences custom contact");
Check(new Keyword().Sound==-1 && new Scene().Sound==-1 && new ResonanceSettings().FullNameSound==-1, "legacy choices inherit");
Directory.Delete(root, true);
