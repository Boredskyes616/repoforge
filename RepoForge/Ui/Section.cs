namespace RepoForge.Ui;

/// <summary>Content hosted inside a <see cref="Section"/>; it reports the height it needs for a width.</summary>
internal abstract class SectionBody : Panel
{
    protected SectionBody()
    {
        DoubleBuffered = true;
        BackColor = Theme.Surface;
    }

    public abstract int HeightFor(int width);
}

/// <summary>A collapsible card. Its header is the drag handle; the body is never draggable.</summary>
internal sealed class Section : Control
{
    private readonly ForgeButton _chevron = new() { Kind = ButtonKind.Tertiary, IconName = "chevron-down" };
    private readonly string _title, _subtitle, _icon;
    private Point _down;
    private bool _pressed, _dragging, _hoverHeader, _expanded = true;

    public string Id { get; }
    public SectionBody Body { get; }
    /// <summary>Whether the body should fill spare height when the section ends a column.</summary>
    public bool Stretch { get; init; }
    public bool IsDragging => _dragging;

    public event Action<Section>? ExpandedChanged;
    public event Action<Section, Point>? DragMoved;   // screen coordinates
    public event Action<Section, bool>? DragEnded;    // true = dropped, false = cancelled
    public event Action<Section, int>? MoveRequested; // keyboard: -1 up, +1 down

    public Section(string id, string title, string subtitle, string icon, SectionBody body)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Id = id;
        _title = title;
        _subtitle = subtitle;
        _icon = icon;
        Body = body;
        BackColor = Theme.Surface;
        AccessibleName = title;
        Controls.Add(_chevron);
        Controls.Add(body);
        _chevron.Click += (_, _) => Expanded = !Expanded;
        _chevron.PreviewKeyDown += (_, e) => { if (e.Control && e.KeyCode is Keys.Up or Keys.Down) e.IsInputKey = true; };
        _chevron.KeyDown += (_, e) =>
        {
            if (!e.Control || e.KeyCode is not (Keys.Up or Keys.Down)) return;
            e.Handled = true;
            MoveRequested?.Invoke(this, e.KeyCode == Keys.Up ? -1 : 1);
        };
        _chevron.AccessibleName = "Collapse " + title;
    }

    public bool Expanded
    {
        get => _expanded;
        set
        {
            if (_expanded == value) return;
            // Move focus out before hiding the body so it is not left on an invisible control.
            if (!value && Body.ContainsFocus) _chevron.Focus();
            _expanded = value;
            Body.Visible = value;
            _chevron.IconName = value ? "chevron-down" : "chevron-right";
            _chevron.AccessibleName = (value ? "Collapse " : "Expand ") + _title;
            Invalidate();
            ExpandedChanged?.Invoke(this);
        }
    }

    private int HeaderHeight => Theme.S(this, 72);
    private int Side => Theme.S(this, Theme.Space3);

    public int HeightFor(int width) =>
        Expanded ? HeaderHeight + Body.HeightFor(width - Side * 2) + Side : HeaderHeight;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var size = Theme.S(this, 32);
        _chevron.SetBounds(Width - size - Theme.S(this, Theme.Space2), (HeaderHeight - size) / 2, size, size);
        Body.SetBounds(Side, HeaderHeight, Math.Max(1, Width - Side * 2), Math.Max(0, Height - HeaderHeight - Side));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Canvas);
        Theme.Box(g, ClientRectangle, Theme.S(this, Theme.CardRadius), Theme.Surface, _dragging ? Theme.Accent : Theme.Border);

        var grip = Theme.S(this, 16);
        SvgIcon.Draw(g, "grip-vertical", new Rectangle(Theme.S(this, 8), (HeaderHeight - grip) / 2, grip, grip),
            _hoverHeader || _dragging ? Theme.Muted : Theme.BorderStrong, 2f);

        var tile = new Rectangle(Theme.S(this, 32), (HeaderHeight - Theme.S(this, 32)) / 2, Theme.S(this, 32), Theme.S(this, 32));
        Theme.Box(g, tile, Theme.S(this, Theme.Radius), Theme.AccentSoft, Theme.AccentSoft);
        SvgIcon.Draw(g, _icon, Rectangle.Inflate(tile, -Theme.S(this, 7), -Theme.S(this, 7)), Theme.AccentPressed, 2f);

        var x = Theme.S(this, 76);
        var width = Math.Max(1, Width - x - Theme.S(this, 56));
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, _title, Fonts.For(this, FontRole.Title), new Rectangle(x, Theme.S(this, 17), width, Theme.S(this, 22)), Theme.Text, flags);
        TextRenderer.DrawText(g, _subtitle, Fonts.For(this, FontRole.Small), new Rectangle(x, Theme.S(this, 40), width, Theme.S(this, 18)), Theme.Muted, flags);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || e.Y >= HeaderHeight) return;
        _pressed = true;
        _down = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hover = e.Y < HeaderHeight;
        if (hover != _hoverHeader) { _hoverHeader = hover; Invalidate(); }
        Cursor = _dragging ? Cursors.SizeAll : hover ? Cursors.Hand : Cursors.Default;
        if (!_pressed) return;
        if (!_dragging)
        {
            var threshold = SystemInformation.DragSize;
            if (Math.Abs(e.X - _down.X) < threshold.Width && Math.Abs(e.Y - _down.Y) < threshold.Height) return;
            _dragging = true;
            Cursor = Cursors.SizeAll;
            Invalidate();
        }
        DragMoved?.Invoke(this, PointToScreen(e.Location));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_pressed || e.Button != MouseButtons.Left) return;
        var wasDragging = _dragging;
        EndDrag(dropped: true);
        if (!wasDragging && ClientRectangle.Contains(e.Location) && e.Y < HeaderHeight) Expanded = !Expanded;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverHeader) { _hoverHeader = false; Invalidate(); }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        // Capture is also released by a normal mouse-up, so decide after that message has been handled.
        if (_pressed && IsHandleCreated) BeginInvoke(() => { if (_pressed) EndDrag(dropped: false); });
    }

    public void EndDrag(bool dropped)
    {
        var wasDragging = _dragging;
        _pressed = _dragging = false;
        if (!wasDragging) return;
        Cursor = Cursors.Default;
        Invalidate();
        DragEnded?.Invoke(this, dropped);
    }
}
