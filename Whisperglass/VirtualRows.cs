using System;
using System.Collections.Generic;

namespace Whisperglass;

internal sealed class VirtualRows
{
    private float[] starts = [0];
    private float[] heights = [];
    private int dirty;
    internal int Count => heights.Length;
    internal float Total => Top(Count);

    internal void Reset(int count, float estimate)
    {
        heights = new float[count];
        Array.Fill(heights, Math.Max(1, estimate));
        starts = new float[count + 1];
        dirty = 0;
    }

    internal void Measure(int index, float height)
    {
        height = Math.Max(1, height);
        if (height == heights[index]) return;
        heights[index] = height;
        dirty = Math.Min(index, dirty);
    }

    internal float Top(int index)
    {
        while (dirty < index)
        {
            starts[dirty+1] = starts[dirty] + heights[dirty];
            dirty++;
        }
        return starts[index];
    }

    internal int First(float offset)
    {
        if (offset <= 0) return 0;
        if (offset >= Total) return Count;
        int pos = Array.BinarySearch(starts, offset);
        return pos >= 0 ? pos : ~pos - 1;
    }
}
