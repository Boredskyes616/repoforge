namespace RepoForge.Ui;

/// <summary>
/// Flat drop-down list exposing the parts of the ComboBox API the app uses
/// (Items, SelectedIndex, SelectedItem). Supports mouse and keyboard.
/// </summary>
internal sealed class ForgeSelect : Control
{
    private readonly ContextMenuStrip _menu = new() { ShowImageMargin = false, ShowCheckMargin = false };
    private int _selectedIndex = -1;
    private bool _hover;

    public List<object> Items { get; } = new();
    public string EmptyText { get; init; } = "None available";
    public event EventHandler? SelectedIndexChanged;

    public int SelectedIndex
    {
        get => _selectedIndex < Items.Count ? _selectedIndex : -1;
        set
        {
            if (value < -1 || value >= Items.Count) throw new ArgumentOutOfRangeException(nameof(value));
            if (_selectedIndex == value) return;
            _selectedIndex = value;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public object? SelectedItem => SelectedIndex >= 0 ? Items[SelectedIndex] : null;

    public ForgeSelect()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.ComboBox;
    }

    private void Open()
    {
        if (Items.Count == 0) return;
        _menu.Items.Clear();
        _menu.Font = Fonts.For(this, FontRole.Body);
        _menu.BackColor = Theme.Surface;
        for (var i = 0; i < Items.Count; i++)
        {
            var index = i;
            var item = new ToolStripMenuItem(Items[i].ToString())
            {
                AutoSize = false,
                Size = new Size(Width - Theme.S(this, 4), Theme.S(this, 32)),
                ForeColor = Theme.Text,
                BackColor = i == SelectedIndex ? Theme.AccentSoft : Theme.Surface
            };
            item.Click += (_, _) => SelectedIndex = index;
            _menu.Items.Add(item);
        }
        _menu.Show(this, new Point(0, Height + Theme.S(this, 4)));
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter || (e.Alt && e.KeyCode == Keys.Down)) { Open(); e.Handled = true; }
        else if (e.KeyCode == Keys.Down && SelectedIndex < Items.Count - 1) { SelectedIndex++; e.Handled = true; }
        else if (e.KeyCode == Keys.Up && SelectedIndex > 0) { SelectedIndex--; e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) Open(); base.OnMouseDown(e); }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _menu.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        Theme.Box(g, ClientRectangle, Theme.S(this, Theme.Radius), _hover ? Theme.Subtle : Theme.Surface,
            Focused ? Theme.Accent : Theme.BorderStrong);
        var icon = Theme.S(this, 16);
        var pad = Theme.S(this, 12);
        SvgIcon.Draw(g, "chevron-down", new Rectangle(Width - pad - icon, (Height - icon) / 2, icon, icon), Theme.Muted);
        TextRenderer.DrawText(g, SelectedItem?.ToString() ?? EmptyText, Fonts.For(this, FontRole.Body),
            new Rectangle(pad, 0, Width - pad * 3 - icon, Height), SelectedItem is null ? Theme.Faint : Theme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }
}
