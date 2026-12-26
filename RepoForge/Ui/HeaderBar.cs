namespace RepoForge.Ui;

/// <summary>Brand on the left; layout menu and the primary build actions on the right.</summary>
internal sealed class HeaderBar : Control
{
    private readonly ForgeButton _build, _cancel, _layout;
    private readonly Icon _icon;
    private Bitmap? _mark;

    public HeaderBar(Icon icon, ForgeButton build, ForgeButton cancel, ForgeButton layout)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Theme.Surface;
        Dock = DockStyle.Top;
        _icon = icon;
        _build = build;
        _cancel = cancel;
        _layout = layout;
        Controls.AddRange(new Control[] { layout, cancel, build });
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var height = Theme.S(this, Theme.ControlHeight);
        var gap = Theme.S(this, Theme.Space1);
        var y = (Height - height) / 2;
        var x = Width - Theme.S(this, Theme.Space3);
        var buildWidth = Math.Max(Theme.S(this, 160), _build.IdealWidth);
        _build.SetBounds(x -= buildWidth, y, buildWidth, height);
        _cancel.SetBounds(x -= gap + _cancel.IdealWidth, y, _cancel.IdealWidth, height);
        _layout.SetBounds(x -= gap + _layout.IdealWidth, y, _layout.IdealWidth, height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Surface);
        using (var line = new Pen(Theme.Border)) g.DrawLine(line, 0, Height - 1, Width, Height - 1);

        var size = Theme.S(this, 40);
        if (_mark?.Width != size)
        {
            _mark?.Dispose();
            using var sized = new Icon(_icon, size, size);
            using var bitmap = sized.ToBitmap();
            _mark = new Bitmap(bitmap, size, size);
        }
        var x = Theme.S(this, Theme.Space3);
        g.DrawImageUnscaled(_mark, x, (Height - size) / 2);

        x += size + Theme.S(this, 12);
        var width = Math.Max(1, _layout.Left - x - Theme.S(this, Theme.Space2));
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, "RepoForge", Fonts.For(this, FontRole.Brand), new Rectangle(x, Theme.S(this, 14), width, Theme.S(this, 28)), Theme.Text, flags);
        TextRenderer.DrawText(g, "Build any repository into a finished application", Fonts.For(this, FontRole.Small),
            new Rectangle(x, Theme.S(this, 43), width, Theme.S(this, 18)), Theme.Muted, flags);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _mark?.Dispose();
        base.Dispose(disposing);
    }
}
