namespace RepoForge.Ui;

/// <summary>A <see cref="CheckBox"/> drawn as a titled option with a short explanation.</summary>
internal sealed class ForgeCheck : CheckBox
{
    private bool _hover;

    public string Hint { get; init; } = "";

    public ForgeCheck()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = false;
        Cursor = Cursors.Hand;
    }

    private int TextLeft => Theme.S(this, 40);

    public int HeightFor(int width)
    {
        var available = new Size(Math.Max(1, width - TextLeft - Theme.S(this, 12)), int.MaxValue);
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
        var title = TextRenderer.MeasureText(Text, Fonts.For(this, FontRole.Button), available, flags).Height;
        var hint = TextRenderer.MeasureText(Hint, Fonts.For(this, FontRole.Small), available, flags).Height;
        return Math.Max(Theme.S(this, 56), title + hint + Theme.S(this, 20));
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var parent = Parent?.BackColor ?? Theme.Surface;
        g.Clear(parent);
        var back = _hover && Enabled ? Theme.Subtle : parent;
        Theme.Box(g, ClientRectangle, Theme.S(this, Theme.Radius), back, Focused && ShowFocusCues ? Theme.Accent : back);

        var box = new Rectangle(Theme.S(this, 12), Theme.S(this, 10), Theme.S(this, 18), Theme.S(this, 18));
        var accent = Enabled ? Theme.Accent : Theme.AccentDisabled;
        Theme.Box(g, box, Theme.S(this, 5), Checked ? accent : Theme.Surface, Checked ? accent : Theme.BorderStrong);
        if (Checked) SvgIcon.Draw(g, "check", Rectangle.Inflate(box, -Theme.S(this, 2), -Theme.S(this, 2)), Color.White, 3.5f);

        var width = Math.Max(1, Width - TextLeft - Theme.S(this, 12));
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
        var titleFont = Fonts.For(this, FontRole.Button);
        var titleHeight = TextRenderer.MeasureText(g, Text, titleFont, new Size(width, int.MaxValue), flags).Height;
        var top = Theme.S(this, 10);
        TextRenderer.DrawText(g, Text, titleFont, new Rectangle(TextLeft, top, width, titleHeight), Enabled ? Theme.Text : Theme.Faint, flags);
        TextRenderer.DrawText(g, Hint, Fonts.For(this, FontRole.Small), new Rectangle(TextLeft, top + titleHeight + Theme.S(this, 2), width, Height), Theme.Muted, flags);
    }
}
