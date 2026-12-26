namespace RepoForge.Ui;

internal enum ButtonKind { Primary, Secondary, Tertiary, Destructive }

/// <summary>A standard <see cref="Button"/> (same events and keyboard behaviour) with the RepoForge look.</summary>
internal sealed class ForgeButton : Button
{
    private bool _hover, _pressed;
    private string? _icon;

    public ButtonKind Kind { get; init; } = ButtonKind.Secondary;
    public string? IconName { get => _icon; set { _icon = value; Invalidate(); } }

    public ForgeButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
    }

    /// <summary>Width needed for the icon, caption and horizontal padding.</summary>
    public int IdealWidth
    {
        get
        {
            var text = Text.Length == 0 ? 0 : TextRenderer.MeasureText(Text, Fonts.For(this, FontRole.Button), Size.Empty, TextFormatFlags.NoPadding).Width;
            var icon = IconName is null ? 0 : Theme.S(this, 16) + (text > 0 ? Theme.S(this, 8) : 0);
            return text == 0 ? Theme.S(this, Theme.ControlHeight) : text + icon + Theme.S(this, 32);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _pressed = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { _pressed = true; Invalidate(); } base.OnKeyDown(e); }
    protected override void OnKeyUp(KeyEventArgs e) { _pressed = false; Invalidate(); base.OnKeyUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { _hover = _pressed = false; Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var parent = Parent?.BackColor ?? Theme.Surface;
        g.Clear(parent);

        var (fill, border, ink) = Kind switch
        {
            ButtonKind.Primary => !Enabled ? (Theme.AccentDisabled, Theme.AccentDisabled, Color.FromArgb(150, 92, 40))
                : (_pressed ? Theme.AccentPressed : _hover ? Theme.AccentHover : Theme.Accent,
                   _pressed ? Theme.AccentPressed : _hover ? Theme.AccentHover : Theme.Accent, Color.White),
            ButtonKind.Destructive => !Enabled ? (Theme.Subtle, Theme.Border, Theme.Faint)
                : (_pressed ? Color.FromArgb(249, 218, 218) : _hover ? Theme.DangerSoft : Theme.Surface, Color.FromArgb(236, 190, 190), Theme.Danger),
            ButtonKind.Tertiary => (_pressed ? Theme.Pressed : _hover ? Theme.Hover : parent,
                   _pressed ? Theme.Pressed : _hover ? Theme.Hover : parent, Enabled ? Theme.Muted : Theme.Faint),
            _ => !Enabled ? (Theme.Subtle, Theme.Border, Theme.Faint)
                : (_pressed ? Theme.Pressed : _hover ? Theme.Hover : Theme.Surface, Theme.BorderStrong, Theme.Text)
        };
        Theme.Box(g, ClientRectangle, Theme.S(this, Theme.Radius), fill, border);
        if (Focused && ShowFocusCues)
        {
            var ring = Rectangle.Inflate(ClientRectangle, -Theme.S(this, 3), -Theme.S(this, 3));
            using var path = Theme.Rounded(ring, Theme.S(this, Theme.Radius - 2));
            using var pen = new Pen(Kind == ButtonKind.Primary ? Color.White : Theme.Accent, Theme.S(this, 2));
            g.DrawPath(pen, path);
        }

        var font = Fonts.For(this, FontRole.Button);
        var textSize = Text.Length == 0 ? Size.Empty : TextRenderer.MeasureText(g, Text, font, Size.Empty, TextFormatFlags.NoPadding);
        var iconSize = IconName is null ? 0 : Theme.S(this, 16);
        var gap = IconName is not null && Text.Length > 0 ? Theme.S(this, 8) : 0;
        var x = (Width - (iconSize + gap + textSize.Width)) / 2;
        if (IconName is not null) SvgIcon.Draw(g, IconName, new Rectangle(x, (Height - iconSize) / 2, iconSize, iconSize), ink, 2f);
        if (Text.Length > 0)
            TextRenderer.DrawText(g, Text, font, new Rectangle(x + iconSize + gap, 0, textSize.Width + 2, Height), ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }
}
