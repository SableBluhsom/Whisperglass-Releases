using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Whisperglass;

internal sealed class PageViewport
{
    private readonly VirtualRows rows = new();
    private string[]? source;
    private float width, font, spacing, controls, bottom;
    internal int First { get; private set; }
    internal int Drawn { get; private set; }

    internal void Begin(string[] lines, float extra = 0)
    {
        float available = Math.Max(1, ImGui.GetContentRegionAvail().X);
        float size = ImGui.GetTextLineHeight();
        float gap = ImGui.GetTextLineHeightWithSpacing() - size;
        if (source != lines || width != available || font != size || spacing != gap || controls != extra)
        {
            source = lines;
            width = available;
            font = size;
            spacing = gap;
            controls = extra;
            rows.Reset(lines.Length, size);
            for (int i = 0; i < lines.Length; i++)
                rows.Measure(i, ImGui.CalcTextSize(lines[i], false, width).Y + spacing + controls);
        }
        float scroll = ImGui.GetScrollY();
        float origin = ImGui.GetCursorPosY();
        bottom = scroll + ImGui.GetWindowHeight() + size;
        First = Math.Max(0, rows.First(scroll - origin) - 1);
        Drawn = 0;
        if (First > 0) ImGui.SetCursorPosY(origin + rows.Top(First));
    }

    internal bool More => First + Drawn < rows.Count && ImGui.GetCursorPosY() < bottom;
    internal void Record(float before) => rows.Measure(First + Drawn++, ImGui.GetCursorPosY() - before);

    internal void End()
    {
        int next = First + Drawn;
        if (next < rows.Count)
            ImGui.Dummy(new Vector2(1, Math.Max(0, rows.Total - rows.Top(next) - spacing)));
    }
}
