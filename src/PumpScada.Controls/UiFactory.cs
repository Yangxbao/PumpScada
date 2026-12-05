namespace PumpScada.Controls;

/// <summary>
/// 统一的控件工厂：把 WinForms 原生控件的深色样式集中在这里，
/// 页面上只需要 UiFactory.Label(...) 一行，避免到处复制颜色代码。
/// </summary>
public static class UiFactory
{
    public static Label Label(string text, float size = 9f, Color? color = null, FontStyle style = FontStyle.Regular)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            Font = Theme.Font(size, style),
            ForeColor = color ?? Theme.Text,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
    }

    public static Label ValueLabel(string text, float size = 10f, Color? color = null)
    {
        var label = Label(text, size, color ?? Theme.Accent, FontStyle.Bold);
        label.AutoSize = false;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.Dock = DockStyle.Fill;
        return label;
    }

    public static Button Button(string text, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            Height = 30,
            Width = 84,
            FlatStyle = FlatStyle.Flat,
            Font = Theme.Font(9f),
            ForeColor = Theme.Text,
            BackColor = primary ? Color.FromArgb(0, 108, 168) : Theme.PanelLight,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            Margin = new Padding(4, 2, 4, 2)
        };

        button.FlatAppearance.BorderColor = primary ? Theme.Accent : Theme.Border;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(0, 132, 200) : Color.FromArgb(24, 58, 96);
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(0, 90, 140);
        return button;
    }

    public static TextBox TextBox(string text = "")
    {
        return new TextBox
        {
            Text = text,
            BackColor = Color.FromArgb(8, 18, 34),
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.Font(9f),
            Width = 160
        };
    }

    public static ComboBox ComboBox()
    {
        var box = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(8, 18, 34),
            ForeColor = Theme.Text,
            Font = Theme.Font(9f),
            Width = 160
        };
        return box;
    }

    public static void StyleGrid(DataGridView grid)
    {
        grid.BackgroundColor = Theme.Panel;
        grid.BorderStyle = BorderStyle.None;
        grid.GridColor = Color.FromArgb(28, 58, 90);
        grid.EnableHeadersVisualStyles = false;
        grid.RowHeadersVisible = false;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.ReadOnly = true;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.ColumnHeadersHeight = 32;
        grid.RowTemplate.Height = 28;
        grid.Font = Theme.Font(9f);

        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(14, 34, 60);
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text;
        grid.ColumnHeadersDefaultCellStyle.Font = Theme.Font(9f, FontStyle.Bold);
        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(14, 34, 60);

        grid.DefaultCellStyle.BackColor = Theme.Panel;
        grid.DefaultCellStyle.ForeColor = Theme.Text;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(18, 66, 110);
        grid.DefaultCellStyle.SelectionForeColor = Color.White;
        grid.DefaultCellStyle.Font = Theme.Font(9f);
    }

    public static TableLayoutPanel Table(int columns, int rows)
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = columns,
            RowCount = rows,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        return table;
    }
}
