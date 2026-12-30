using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace Whisperglass;

internal sealed class HistoryWindows(ChatLog log, Configuration config) : IDisposable
{
    private sealed class Reader(string player, string[] names, int id, long? anchor) : IDisposable
    {
        internal readonly string Player = player;
        internal readonly long? Anchor = anchor;
        internal readonly string Title = (anchor == null ? $"History | {player}" : "Message context") + $"###WGHistory{id}";
        private string query = "", term = "";
        internal bool Open = true, Focus = true;
        private readonly CancellationTokenSource stop = new();
        private readonly List<Archive.Before?> pages = [null];
        private Task<(string[] Lines, Archive.Before? Older)>? pending;
        private Archive.Before? older;
        private string[] lines = [];
        private readonly PageViewport viewport = new();
        private int page, requested;
        private bool reset;
        private string error = "";

        internal void Load(ChatLog archive, int index)
        {
            var cursor = pages[index];
            requested = index;
            var token = stop.Token;
            string search = term;
            pending = Task.Run<(string[], Archive.Before?)>(() => Anchor is long key
                ? (archive.Store.Context(key,token), null)
                : archive.Store.ReadHistory(names, cursor, token, search), token);
        }

        internal bool Finished => pending == null || pending.IsCompleted;

        internal void Draw(ChatLog archive, int offset)
        {
            if (pending is { IsCompleted: true })
            {
                try
                {
                    (lines, older) = pending.GetAwaiter().GetResult();
                    page = requested;
                    reset = true;
                    error = "";
                }
                catch (Exception) { error = "Unable to read this page. Reopen history to retry."; }
                pending = null;
            }
            ImGui.SetNextWindowSize(ImGuiHelpers.ScaledVector2(600, 440), ImGuiCond.FirstUseEver);
            ImGui.SetNextWindowSizeConstraints(ImGuiHelpers.ScaledVector2(300, 150), new Vector2(float.MaxValue));
            if (Focus)
            {
                ImGui.SetNextWindowFocus();
                ImGui.SetNextWindowPos(ImGuiHelpers.ScaledVector2(90, 90) + ImGuiHelpers.ScaledVector2(32,32) * (offset % 8), ImGuiCond.FirstUseEver);
                Focus = false;
            }
            bool show = ImGui.Begin(Title, ref Open);
            try
            {
                if (!show) return;
                if (Anchor == null)
                {
                    ImGui.TextDisabled($"Read only  |  Page {page+1}  |  Newest first");
                    ImGui.BeginDisabled(pending != null);
                    ImGui.SetNextItemWidth(Math.Max(100, ImGui.GetContentRegionAvail().X - 9*ImGui.GetFontSize()));
                    bool enter = ImGui.InputTextWithHint("##within","Find in this history",ref query,128,ImGuiInputTextFlags.EnterReturnsTrue);
                    ImGui.SameLine();
                    bool search = ImGui.Button("Find") || enter;
                    ImGui.SameLine();
                    if (ImGui.Button("Clear")) { query = ""; search = true; }
                    ImGui.EndDisabled();
                    if (search && pending == null)
                    {
                        term = query.Trim();
                        pages.Clear();
                        pages.Add(null);
                        Load(archive,0);
                    }
                }
                else ImGui.TextDisabled("Read only  |  Same channel  |  Oldest first");

                if (pending != null) ImGui.TextUnformatted("Loading history...");
                else if (error.Length != 0) ImGui.TextUnformatted(error);
                else if (lines.Length == 0) ImGui.TextUnformatted(Anchor != null ? "Message no longer available." : term.Length > 0 ? "No matches in this history." : "No archived messages for this player.");
                else
                {
                    if (page > 0 && ImGui.Button("Newer")) Load(archive, page-1);
                    if (older != null)
                    {
                        if (page > 0) ImGui.SameLine();
                        if (ImGui.Button("Older") && pending == null)
                        {
                            if (pages.Count == page+1) pages.Add(older);
                            else pages[page+1] = older;
                            Load(archive, page+1);
                        }
                    }
                }
                ImGui.Separator();
                bool visible = ImGui.BeginChild("HistoryRows", Vector2.Zero);
                try
                {
                    if (!visible) return;
                    if (reset) { ImGui.SetScrollY(0); reset = false; }
                    ImGui.PushTextWrapPos(0);
                    try
                    {
                        viewport.Begin(lines);
                        while (viewport.More)
                        {
                            float before = ImGui.GetCursorPosY();
                            string line = lines[viewport.First + viewport.Drawn];
                            bool highlight = Anchor != null && line.StartsWith("> ",StringComparison.Ordinal);
                            if (highlight) ImGui.PushStyleColor(ImGuiCol.Text, 0xfff9acd3u);
                            ImGui.TextUnformatted(line);
                            if (highlight) ImGui.PopStyleColor();
                            viewport.Record(before);
                        }
                        viewport.End();
                    }
                    finally { ImGui.PopTextWrapPos(); }
                }
                finally { ImGui.EndChild(); }
            }
            finally { ImGui.End(); }
        }

        internal void Cancel() => stop.Cancel();
        public void Dispose()
        {
            stop.Cancel();
            try { pending?.GetAwaiter().GetResult(); }
            catch (Exception) { }
            stop.Dispose();
        }
    }

    private readonly List<Reader> windows = new();
    private int nextId;
    internal bool Visible => windows.Count > 0;

    internal void Draw()
    {
        if (log.RequestContext is long key)
        {
            log.RequestContext = null;
            var existing = windows.Find(w => w.Open && w.Anchor == key);
            if (existing != null) existing.Focus = true;
            else
            {
                var reader = new Reader("",[],nextId++,key);
                reader.Load(log,0);
                windows.Add(reader);
            }
        }
        if (log.RequestHistory is { } requested)
        {
            log.RequestHistory = null;
            string player = config.Current(requested);
            log.RememberReader(player);
            var existing = windows.Find(w => w.Open && w.Anchor == null && w.Player == player);
            if (existing != null) existing.Focus = true;
            else
            {
                var names = config.Renames.Where(p => p.Value == player).Select(p => p.Key).Append(player).ToArray();
                var reader = new Reader(player, names, nextId++,null);
                reader.Load(log, 0);
                windows.Add(reader);
            }
        }
        for (int i = windows.Count-1; i >= 0; i--)
        {
            var window = windows[i];
            if (window.Open) window.Draw(log, i);
            if (window.Open) continue;
            window.Cancel();
            if (!window.Finished) continue;
            window.Dispose();
            windows.RemoveAt(i);
        }
    }

    public void Dispose()
    {
        foreach (var window in windows) window.Cancel();
        foreach (var window in windows) window.Dispose();
    }
}
