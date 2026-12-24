using System;
using System.Collections.Generic;
using Godot;

namespace WeaponCrafting;

// The live numbers as bars. The tick is where the bar stood before the change: green for a gain, red for a cost.
public partial class StatBars : Control
{
    private const int Row = 34;
    private List<StatRow> _rows;

    public void Show(List<StatRow> rows)
    {
        Visible = rows.Count > 0;
        if (ReferenceEquals(rows, _rows)) return;
        _rows = rows; CustomMinimumSize = new(236, rows.Count * Row); QueueRedraw();
    }

    public override void _Draw()
    {
        if (_rows == null) return;
        var font = GetThemeDefaultFont(); float wide = Size.X;
        for (int i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i]; float y = i * Row, now = (float)Math.Clamp(r.Now, 0, 1) * wide, was = (float)Math.Clamp(r.Was, 0, 1) * wide;
            DrawString(font, new(0, y + 14), r.Name, HorizontalAlignment.Left, wide, 14, new Color("d8d8d2"));
            DrawString(font, new(0, y + 14), r.Text, HorizontalAlignment.Right, wide, 14, Colors.White);
            DrawRect(new(0, y + 19, wide, 8), new Color(1, 1, 1, 0.12f));
            DrawRect(new(0, y + 19, Math.Min(now, was), 8), new Color("8fb4c9"));
            if (Math.Abs(now - was) < 0.5f) continue;
            DrawRect(new(Math.Min(now, was), y + 19, Math.Abs(now - was), 8), now > was != r.Less ? new Color("7ddc7a") : new Color("f0644e"));
            DrawRect(new(was - 1, y + 16, 2, 14), Colors.White);
        }
    }
}
