namespace RepoForge.Ui;

/// <summary>
/// Layout manager for the sections: one or two responsive columns, vertical scrolling, drag-and-drop
/// rearranging with a drop indicator, and persistence through <see cref="LayoutState"/>.
/// Sections are always placed by this class, so they can never overlap or be dragged out of reach.
/// </summary>
internal sealed class SectionHost : Panel
{
    private const int TwoColumnWidth = 960;

    private readonly Dictionary<string, Section> _sections = new();
    private readonly Panel _indicator = new() { BackColor = Theme.Accent, Visible = false };
    private readonly System.Windows.Forms.Timer _autoScroll = new() { Interval = 30 };
    private readonly string _layoutPath;
    private Section? _dragged;
    private (int? Column, string? BeforeId)? _drop;
    private bool _arranging;

    public LayoutState State { get; }
    public int Columns { get; private set; } = 2;

    public SectionHost(LayoutState state, string layoutPath)
    {
        State = state;
        _layoutPath = layoutPath;
        DoubleBuffered = true;
        AutoScroll = true;
        BackColor = Theme.Canvas;
        Controls.Add(_indicator);
        _autoScroll.Tick += (_, _) => ScrollNearEdge();
        State.Load(layoutPath);
    }

    public void AddSection(Section section)
    {
        _sections.Add(section.Id, section);
        section.Expanded = State.Get(section.Id).Expanded;
        section.ExpandedChanged += s => { State.Get(s.Id).Expanded = s.Expanded; Save(); Arrange(); };
        section.DragMoved += OnDragMoved;
        section.DragEnded += OnDragEnded;
        section.MoveRequested += MoveByKeyboard;
        Controls.Add(section);
    }

    public void SetAllExpanded(bool expanded)
    {
        foreach (var section in _sections.Values) section.Expanded = expanded;
    }

    public void ResetLayout()
    {
        State.Reset();
        SetAllExpanded(true);
        Save();
        AutoScrollPosition = Point.Empty;
        Arrange();
    }

    public void CancelDrag() => _dragged?.EndDrag(dropped: false);

    private void Save() => State.Save(_layoutPath);

    private IEnumerable<Section> Ordered(int? column = null) => State.Slots
        .Where(slot => (column is null || slot.Column == column) && _sections.ContainsKey(slot.Id))
        .Select(slot => _sections[slot.Id]);

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Arrange();
    }

    public void Arrange()
    {
        if (_arranging || _sections.Count == 0 || ClientSize.Width <= 0) return;
        _arranging = true;
        try
        {
            // A second pass is needed when the scroll bar appears or disappears and changes the width.
            for (var pass = 0; pass < 2; pass++)
            {
                var width = ClientSize.Width;
                ArrangeOnce();
                if (ClientSize.Width == width) break;
            }
        }
        finally { _arranging = false; }
    }

    private void ArrangeOnce()
    {
        var pad = Theme.S(this, Theme.Space3);
        var gap = Theme.S(this, Theme.Space2);
        Columns = ClientSize.Width >= Theme.S(this, TwoColumnWidth) ? 2 : 1;
        var columnWidth = Math.Max(1, (ClientSize.Width - pad * 2 - gap * (Columns - 1)) / Columns);
        var offset = AutoScrollPosition.Y;
        var bottom = 0;

        for (var column = 0; column < Columns; column++)
        {
            var sections = Ordered(Columns == 1 ? null : column).ToList();
            var x = pad + column * (columnWidth + gap);
            var y = pad;
            foreach (var section in sections)
            {
                var height = section.HeightFor(columnWidth);
                if (section.Stretch && section.Expanded && section == sections[^1])
                    height = Math.Max(height, ClientSize.Height - y - pad);
                section.SetBounds(x, y + offset, columnWidth, height);
                section.PerformLayout();
                y += height + gap;
            }
            bottom = Math.Max(bottom, y - gap + pad);
        }
        AutoScrollMinSize = new Size(0, bottom);
    }

    private void OnDragMoved(Section section, Point screen)
    {
        _dragged = section;
        _autoScroll.Start();
        UpdateDropTarget(PointToClient(screen));
    }

    private void UpdateDropTarget(Point point)
    {
        if (_dragged is null) return;
        // Releasing outside the section area cancels the move.
        if (!ClientRectangle.Contains(point)) { _drop = null; _indicator.Visible = false; return; }

        var gap = Theme.S(this, Theme.Space2);
        var pad = Theme.S(this, Theme.Space3);
        int? column = Columns == 1 ? null : point.X < ClientSize.Width / 2 ? 0 : 1;
        var others = Ordered(column).Where(s => s != _dragged).ToList();
        var before = others.FirstOrDefault(s => point.Y < s.Top + s.Height / 2);
        _drop = (column, before?.Id);

        var thickness = Theme.S(this, 4);
        var columnWidth = _dragged.Width;
        var x = pad + (column ?? 0) * (columnWidth + gap);
        var y = before is not null ? before.Top - gap / 2 - thickness / 2
            : others.Count > 0 ? others[^1].Bottom + gap / 2 - thickness / 2
            : pad + AutoScrollPosition.Y;
        _indicator.SetBounds(x, y, columnWidth, thickness);
        _indicator.Visible = true;
        _indicator.BringToFront();
    }

    private void ScrollNearEdge()
    {
        if (_dragged is null || !_dragged.IsDragging) { _autoScroll.Stop(); return; }
        var point = PointToClient(Cursor.Position);
        var edge = Theme.S(this, 48);
        var step = point.Y < edge ? -Theme.S(this, 16) : point.Y > ClientSize.Height - edge ? Theme.S(this, 16) : 0;
        if (step == 0 || point.X < 0 || point.X > ClientSize.Width) return;
        AutoScrollPosition = new Point(0, Math.Max(0, -AutoScrollPosition.Y + step));
        UpdateDropTarget(point);
    }

    private void OnDragEnded(Section section, bool dropped)
    {
        _autoScroll.Stop();
        _indicator.Visible = false;
        if (dropped && _drop is { } drop)
        {
            State.Move(section.Id, drop.Column, drop.BeforeId);
            Save();
            Arrange();
        }
        _drop = null;
        _dragged = null;
    }

    private void MoveByKeyboard(Section section, int direction)
    {
        int? column = Columns == 1 ? null : State.Get(section.Id).Column;
        var siblings = Ordered(column).ToList();
        var index = siblings.IndexOf(section);
        var target = index + direction;
        if (target < 0 || target >= siblings.Count) return;
        var beforeId = direction < 0 ? siblings[target].Id : target + 1 < siblings.Count ? siblings[target + 1].Id : null;
        State.Move(section.Id, column, beforeId);
        Save();
        Arrange();
        ScrollControlIntoView(section);
    }

    protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _autoScroll.Dispose();
        base.Dispose(disposing);
    }
}
