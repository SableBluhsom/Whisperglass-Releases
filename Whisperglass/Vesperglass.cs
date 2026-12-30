using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Whisperglass;

internal readonly struct Vesperglass : IDisposable
{
    private const uint Silver = 0xfffff2f9, Iris = 0xfff9acd3, Edge = 0xff7f4262;
    private static readonly (ImGuiCol Slot, uint Colour)[] Palette =
    [
        (ImGuiCol.Text, Silver), (ImGuiCol.TextDisabled, 0xffc899b1),
        (ImGuiCol.WindowBg, 0xfa17080e), (ImGuiCol.PopupBg, 0xff24101a),
        (ImGuiCol.Border, Edge), (ImGuiCol.Separator, Edge),
        (ImGuiCol.TitleBg, 0xff2f1421), (ImGuiCol.TitleBgActive, 0xff552643),
        (ImGuiCol.TitleBgCollapsed, 0xef301521),
        (ImGuiCol.FrameBg, 0xff301922), (ImGuiCol.FrameBgHovered, 0xff49263b),
        (ImGuiCol.FrameBgActive, 0xff573049), (ImGuiCol.CheckMark, Iris),
        (ImGuiCol.Button, 0xff432031), (ImGuiCol.ButtonHovered, 0xff6c3351),
        (ImGuiCol.ButtonActive, 0xff864161), (ImGuiCol.Header, 0xff3a1a2e),
        (ImGuiCol.HeaderHovered, 0xff61324d), (ImGuiCol.HeaderActive, 0xff75405b),
        (ImGuiCol.SliderGrab, 0xffd98bb6), (ImGuiCol.SliderGrabActive, Silver),
        (ImGuiCol.ScrollbarBg, 0x6017080e), (ImGuiCol.ScrollbarGrab, Edge),
        (ImGuiCol.ScrollbarGrabHovered, 0xffbc78a1), (ImGuiCol.ScrollbarGrabActive, Iris),
        (ImGuiCol.ResizeGrip, Edge), (ImGuiCol.ResizeGripHovered, Iris),
        (ImGuiCol.ResizeGripActive, Silver), (ImGuiCol.TextSelectedBg, 0x98693453)
    ];

    private readonly bool applied;
    internal Vesperglass(bool enabled)
    {
        applied = enabled;
        if (!enabled) return;
        foreach (var item in Palette) ImGui.PushStyleColor(item.Slot, item.Colour);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 4f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 7f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 1f);
    }

    public void Dispose()
    {
        if (!applied) return;
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor(Palette.Length);
    }

    internal static void Help(string text)
    {
        bool hovered = ImGui.IsItemHovered();
        ImGui.SameLine();
        ImGui.TextDisabled("(?)");
        if (hovered || ImGui.IsItemHovered()) ImGui.SetTooltip(text);
    }

    internal static void Divider()
    {
        float width = ImGui.GetContentRegionAvail().X;
        float half = ImGui.GetTextLineHeightWithSpacing() * 0.25f;
        var p = ImGui.GetCursorScreenPos();
        var mid = p + new Vector2(width * 0.5f, half);
        var x = new Vector2(half * 1.6f, 0);
        var y = new Vector2(0, half);
        var line = new Vector2(width * 0.5f, 0);
        var draw = ImGui.GetWindowDrawList();
        draw.AddLine(mid - line, mid - x, Edge);
        draw.AddLine(mid + x, mid + line, Edge);
        draw.AddTriangleFilled(mid - x, mid - y, mid + x, Silver);
        draw.AddTriangleFilled(mid - x, mid + y, mid + x, Iris);
        ImGui.Dummy(new Vector2(0, Math.Max(0, half * 2 - ImGui.GetStyle().ItemSpacing.Y)));
    }

    internal static void Crest(Configuration config, string title)
    {
        if (!config.UseVesperglass || config.Compact) return;
        float unit = ImGui.GetFontSize();
        var p = ImGui.GetCursorScreenPos();
        float width = ImGui.GetContentRegionAvail().X;
        float text = ImGui.CalcTextSize(title).X;
        if (width < text + 5 * unit || ImGui.GetContentRegionAvail().Y < 6 * unit) return;
        var size = new Vector2(width, 2.45f * unit);
        ImGui.Dummy(size);
        if (!ImGui.IsItemVisible()) return;
        var draw = ImGui.GetWindowDrawList();
        var end = p + size;
        draw.AddRectFilledMultiColor(p, end, 0xff582741, 0x18301922, 0x0817080e, 0xff28111d);
        var c = p + new Vector2(1.38f, 1.2f) * unit;
        Vector2 Point(float x, float y) => c + new Vector2(x,y) * unit;
        var top = Point(0,-0.93f);
        var bottom = Point(0,0.93f);
        var left = Point(-0.63f,0);
        var right = Point(0.63f,0);
        draw.AddLine(top, left, Iris);
        draw.AddLine(top, right, Silver);
        draw.AddLine(left, bottom, Edge);
        draw.AddLine(right, bottom, Iris);
        var tip = Point(0,-0.65f);
        var basePoint = Point(0,0.66f);
        var a = Point(-0.39f,-0.06f);
        var b = Point(0.39f,-0.06f);
        draw.AddTriangleFilled(tip, a, c, Silver);
        draw.AddTriangleFilled(tip, c, b, Iris);
        draw.AddTriangleFilled(a, c, basePoint, 0xffc35998);
        draw.AddTriangleFilled(c, b, basePoint, 0xff84276e);
        draw.AddText(Point(1.1f,-0.5f), Silver, title);
        var finial = new Vector2(end.X - unit, c.Y);
        var dx = new Vector2(unit * 0.24f, 0);
        var dy = new Vector2(0, unit * 0.42f);
        draw.AddLine(Point(1.8f,0) + new Vector2(text,0), finial - dx, Edge);
        draw.AddTriangleFilled(finial - dy, finial - dx, finial + dx, Silver);
        draw.AddTriangleFilled(finial + dy, finial - dx, finial + dx, Iris);
        draw.AddLine(new Vector2(p.X,end.Y), end, Edge);
    }
}
