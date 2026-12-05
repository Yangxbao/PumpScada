using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

/// <summary>
/// 顶部导航条：自己算矩形、自己画，避免原生 TabControl 在深色主题下的白边和闪烁。
/// 用法：Items 添加页面标题，选中项变化时由外部切换页面容器。
/// </summary>
public class NavBar : Control
{
    private readonly List<string> _items = new();
    private int _selectedIndex;
    private int _hoverIndex = -1;

    public NavBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Background;
        Height = 46;
        Font = Theme.Font(10f);
        Cursor = Cursors.Hand;
    }

    public IReadOnlyList<string> Items => _items;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value < 0 || value >= _items.Count || _selectedIndex == value) return;
            _selectedIndex = value;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? SelectedIndexChanged;

    public void SetItems(params string[] items)
    {
        _items.Clear();
        _items.AddRange(items);
        _selectedIndex = 0;
        Invalidate();
    }

    private RectangleF GetItemBounds(int index)
    {
        var width = Width / (float)Math.Max(1, _items.Count);
        return new RectangleF(index * width, 0, width, Height);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var index = HitTest(e.Location);
        if (index == _hoverIndex) return;

        _hoverIndex = index;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverIndex = -1;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var index = HitTest(e.Location);
        if (index >= 0) SelectedIndex = index;
    }

    private int HitTest(Point point)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (GetItemBounds(i).Contains(point)) return i;
        }

        return -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g);

        using (var brush = new SolidBrush(Theme.Background))
        {
            g.FillRectangle(brush, ClientRectangle);
        }

        for (var i = 0; i < _items.Count; i++)
        {
            var bounds = GetItemBounds(i);
            var selected = i == _selectedIndex;

            if (selected)
            {
                using var brush = new LinearGradientBrush(bounds, Color.FromArgb(20, 66, 116), Color.FromArgb(7, 18, 34), 90f);
                g.FillRectangle(brush, bounds);
            }
            else if (i == _hoverIndex)
            {
                using var brush = new SolidBrush(Color.FromArgb(14, 32, 56));
                g.FillRectangle(brush, bounds);
            }

            var font = Theme.Font(10f, selected ? FontStyle.Bold : FontStyle.Regular);
            var size = g.MeasureString(_items[i], font);
            using (var brush = new SolidBrush(selected ? Theme.Text : Theme.TextDim))
            {
                g.DrawString(_items[i], font, brush,
                    bounds.X + (bounds.Width - size.Width) / 2f,
                    bounds.Y + (bounds.Height - size.Height) / 2f - 2);
            }

            if (selected)
            {
                using var pen = new Pen(Theme.Accent, 2.5f);
                g.DrawLine(pen, bounds.X + 18, bounds.Bottom - 1, bounds.Right - 18, bounds.Bottom - 1);
            }
        }

        using var border = new Pen(Color.FromArgb(70, Theme.Border), 1f);
        g.DrawLine(border, 0, Height - 1, Width, Height - 1);
    }
}
