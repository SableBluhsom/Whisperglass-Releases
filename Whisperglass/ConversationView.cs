using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Whisperglass;

internal sealed class ConversationView
{
    private readonly VirtualRows layout = new();
    private Dictionary<ChatEntry,float> measured = new();
    private List<ChatEntry> visible = new();
    private object? source;
    private ChatEntry? last;
    private int length;
    private bool combine;
    private int lastChannel = -1;
    private string term = "";
    private long version = -1;
    private float width, line;
    private bool follow;
    private int premeasure;

    internal void Draw(ICollection<ChatEntry> entries, ChatEntry? tail, bool join, string filter,
        ChatLog log, Configuration config, Func<ChatEntry,string> format, Action<ChatEntry,string> render,
        bool jump, bool scene = false, int channel = -1, int unread = 0)
    {
        float space = ImGui.GetContentRegionAvail().X;
        float step = ImGui.GetTextLineHeightWithSpacing();
        float scroll = ImGui.GetScrollY();
        float max = ImGui.GetScrollMaxY();
        bool atEnd = max - scroll <= 2;
        bool resized = width != space || line != step || version != log.LayoutVersion;
        bool changed = channel != lastChannel || source != entries || length != entries.Count || last != tail || combine != join || filter != term;
        if (resized || changed)
        {
            bool reset = resized || filter != term || channel != lastChannel;
            lastChannel = channel;
            width = space;
            line = step;
            version = log.LayoutVersion;
            term = filter;
            source = entries;
            length = entries.Count;
            last = tail;
            combine = join;
            IEnumerable<ChatEntry> input = join ? Posts.Join(entries, config.Resonance.ExtraOoc) : entries;
            visible = input.Where(e => (channel < 0 || (int)e.Type == channel) && log.Signals.Visible(e) && (scene || config.AllowedChatTypes.Contains(e.Type)) &&
                (term.Length == 0 || e.Format(config.Display(e.Sender)).Contains(term,StringComparison.OrdinalIgnoreCase))).ToList();
            layout.Reset(visible.Count, step);
            var keep = new Dictionary<ChatEntry,float>();
            if (!reset)
                for (int i=0;i<visible.Count;i++)
                    if (measured.TryGetValue(visible[i], out float h))
                    {
                        keep[visible[i]] = h;
                        layout.Measure(i,h);
                    }
            measured = keep;
            premeasure = visible.Count - 1;
            if (changed && scene && atEnd) jump = true;
            if (reset && atEnd) jump = true;
        }

        float origin = ImGui.GetCursorPosY();
        float viewport = ImGui.GetWindowHeight();
        if (space > 0)
        {
            int budget = 24;
            while (premeasure >= 0 && budget-- > 0)
            {
                int i = premeasure--;
                var entry = visible[i];
                if (measured.ContainsKey(entry)) continue;
                float h = ImGui.CalcTextSize(format(entry), false, space).Y + step - ImGui.GetTextLineHeight();
                layout.Measure(i,h);
                measured[entry] = h;
            }
        }
        if (visible.Count == 0) { follow = false; return; }
        int first = Math.Max(0, layout.First(scroll - origin) - 1);
        float top = origin + layout.Top(first);
        if (first > 0) ImGui.SetCursorPosY(top);
        int index = first;
        while (index < visible.Count && ImGui.GetCursorPosY() < scroll + viewport + step)
        {
            var entry = visible[index];
            float before = ImGui.GetCursorPosY();
            render(entry, term);
            float height = ImGui.GetCursorPosY() - before;
            if (height > 0)
            {
                measured[entry] = height;
                layout.Measure(index,height);
            }
            index++;
            log.Drawn++;
        }
        if (index < visible.Count)
        {
            float remaining = layout.Total - layout.Top(index);
            ImGui.Dummy(new Vector2(1, Math.Max(0, remaining - (step - ImGui.GetTextLineHeight()))));
        }
        if (unread > 0)
        {
            ImGui.SetScrollY(origin + layout.Top(Math.Max(0, visible.Count - unread)));
            follow = false;
            return;
        }
        if (jump || (follow && atEnd))
            ImGui.SetScrollHereY(1);
        follow = (jump || (follow && atEnd)) && premeasure >= 0;
        log.Available += visible.Count;
    }
}
