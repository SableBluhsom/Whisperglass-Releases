using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Whisperglass;

public partial class ChatEntry
{
    internal HighlightedLine? Highlights;
    internal (string Name, Configuration.TimestampType Mode, Configuration.TimestampTimezone Zone, DateTime Date) FormatKey;
    internal string? Formatted;
    internal int PrefixLength;
}

internal sealed class HighlightedLine
{
    private readonly List<(string Text, uint Color, bool Continue)> runs = new();
    private string text = "", filter = "";
    private int version;
    private float width, font;

    internal void Draw(string full, ChatEntry entry, string term = "", int prefix = 0)
    {
        float space = Math.Max(1,ImGui.GetContentRegionAvail().X);
        float size = ImGui.GetTextLineHeight();
        if (term != filter || width != space || version != entry.RuleVersion || text != full || size != font)
        {
            width = space; font = size; text = full; version = entry.RuleVersion;
            filter = term;
            Build(entry, prefix);
        }
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        foreach (var run in runs)
        {
            if (run.Continue) ImGui.SameLine(0,0);
            if (run.Color != 0) ImGui.PushStyleColor(ImGuiCol.Text,run.Color);
            ImGui.TextUnformatted(run.Text);
            if (run.Color != 0) ImGui.PopStyleColor();
        }
        ImGui.PopStyleVar();
    }

    private void Build(ChatEntry entry, int prefix)
    {
        runs.Clear();
        int offset = text.Length - entry.Message.Length;
        var marks = entry.Marks;
        if (filter.Length > 0)
        {
            offset = 0;
            marks = new();
            int at = prefix;
            while ((at = text.IndexOf(filter, at, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                marks.Add(new SpanColor(at, filter.Length, 0xff82ceffu));
                at += filter.Length;
            }
        }
        int start = 0;
        while (start < text.Length)
        {
            int end = text.IndexOf('\n',start);
            if (end < 0) end = text.Length;
            if (end == start) { runs.Add((" ",0,false)); start++; continue; }
            if (ImGui.CalcTextSize(text[start..end]).X > width)
            {
                int low = start, high = end;
                while (low+1 < high)
                {
                    int middle = (low+high)/2;
                    if (ImGui.CalcTextSize(text[start..middle]).X <= width) low = middle;
                    else high = middle;
                }
                int split = text.LastIndexOf(' ',low,low-start+1);
                end = split > start ? split+1 : Math.Max(start+1,low);
                if (end < text.Length && char.IsLowSurrogate(text[end])) end++;
            }
            int pos = start;
            foreach (var mark in marks!)
            {
                int left = Math.Max(start,offset + mark.Start);
                int right = Math.Min(end,offset + mark.Start + mark.Length);
                if (left >= right) continue;
                if (pos < left) runs.Add((text[pos..left],0,pos != start));
                runs.Add((text[left..right],mark.Color,left != start));
                pos = right;
            }
            if (pos < end) runs.Add((text[pos..end],0,pos != start));
            start = end;
            if (start < text.Length && text[start] == '\n') start++;
        }
    }
}
