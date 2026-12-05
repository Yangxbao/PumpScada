using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

/// <summary>
/// 通用卡片容器：深色渐变底 + 发光边框 + 左上角标题。
/// 界面里所有"一块一块"的区域都用它，保证视觉统一。
/// </summary>
public class PanelCard : Panel
{
    private string _title = string.Empty;
    private string _subtitle = string.Empty;

    public PanelCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        Font = Theme.Font(9f);
        Padding = new Padding(12, 36, 12, 12);
    }

    [Category("外观")]
    public string Title
    {
        get => _title;
        set { _title = value; Invalidate(); }
    }

    [Category("外观")]
    public string Subtitle
    {
        get => _subtitle;
        set { _subtitle = value; Invalidate(); }
    }

    [Category("外观")]
    public Color AccentColor { get; set; } = Theme.Accent;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g);
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);

        using (var path = Theme.RoundedRect(rect, 6))
        using (var brush = new LinearGradientBrush(rect, Theme.PanelLight, Theme.BackgroundDeep, 90f))
        {
            g.FillPath(brush, path);
        }

        using (var pen = new Pen(Color.FromArgb(90, Theme.Border), 1f))
        using (var path = Theme.RoundedRect(rect, 6))
        {
            g.DrawPath(pen, path);
        }

        // 顶部标题条
        using (var pen = new Pen(Color.FromArgb(160, AccentColor), 2f))
        {
            g.DrawLine(pen, 10, 30, 46, 30);
        }

        using (var brush = new SolidBrush(Theme.Text))
        {
            g.DrawString(_title, Theme.Font(10f, FontStyle.Bold), brush, 10, 7);
        }

        if (!string.IsNullOrEmpty(_subtitle))
        {
            using var brush = new SolidBrush(Theme.TextDim);
            var size = g.MeasureString(_subtitle, Theme.Font(8f));
            g.DrawString(_subtitle, Theme.Font(8f), brush, Width - size.Width - 12, 10);
        }

        DrawCorners(g);
    }

    private void DrawCorners(Graphics g)
    {
        using var pen = new Pen(Color.FromArgb(200, AccentColor), 1.6f);
        const int len = 14;
        var r = new Rectangle(2, 2, Width - 5, Height - 5);
        g.DrawLine(pen, r.Left, r.Top, r.Left + len, r.Top);
        g.DrawLine(pen, r.Left, r.Top, r.Left, r.Top + len);
        g.DrawLine(pen, r.Right, r.Top, r.Right - len, r.Top);
        g.DrawLine(pen, r.Right, r.Top, r.Right, r.Top + len);
        g.DrawLine(pen, r.Left, r.Bottom, r.Left + len, r.Bottom);
        g.DrawLine(pen, r.Left, r.Bottom, r.Left, r.Bottom - len);
        g.DrawLine(pen, r.Right, r.Bottom, r.Right - len, r.Bottom);
        g.DrawLine(pen, r.Right, r.Bottom, r.Right, r.Bottom - len);
    }
}
