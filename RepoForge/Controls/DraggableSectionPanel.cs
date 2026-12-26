using System.Drawing.Drawing2D;

namespace RepoForge.Controls;

internal sealed class DraggableSectionPanel : Panel
{
    private readonly Panel _header;
    private readonly Panel _grip;
    private readonly Panel _chevron;
    private readonly FlowLayoutPanel _headerActions;
    private readonly Panel _bodyContainer;
    private readonly string _title;
    private readonly string _description;
    private readonly AppIcon _icon;
    private bool _expanded = true;
    private bool _isDragging;
    private bool _gripHovered;
    private bool _chevronHovered;
    private Point _dragStartPoint;
    private bool _pointerDownOnDragZone;

    public string SectionId { get; }
    public bool Expanded => _expanded;
    public Control Body => _bodyContainer;
    public int ExpandedBodyHeight { get; set; } = 160;
    public bool StretchWhenLast { get; set; }

    public event EventHandler? ExpandedChanged;
    public event Action<DraggableSectionPanel>? DragInitiated;
    public event Action<DraggableSectionPanel, int>? KeyboardMoveRequested;

    public DraggableSectionPanel(
        string sectionId,
        string title,
        string description,
        AppIcon icon,
        bool initiallyExpanded = true)
    {
        SectionId = sectionId;
        _title = title;
        _description = description;
        _icon = icon;
        _expanded = initiallyExpanded;

        Theme.EnableDoubleBuffer(this);
        BackColor = Theme.BgCanvas;
        Padding = new Padding(1, 1, 1, 2);

        _header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 56,
            BackColor = Theme.BgSurface,
            Cursor = Cursors.Default
        };
        Theme.EnableDoubleBuffer(_header);

        _grip = new Panel
        {
            Width = 28,
            Height = 28,
            BackColor = Theme.BgSurface,
            Cursor = Cursors.SizeAll,
            TabStop = true
        };
        Theme.EnableDoubleBuffer(_grip);
        _grip.Paint += PaintGrip;
        _grip.MouseEnter += (_, _) => { _gripHovered = true; _grip.Invalidate(); };
        _grip.MouseLeave += (_, _) => { _gripHovered = false; _grip.Invalidate(); };
        _grip.GotFocus += (_, _) => _grip.Invalidate();
        _grip.LostFocus += (_, _) => _grip.Invalidate();
        _grip.KeyDown += (_, e) =>
        {
            if (e.Alt && e.KeyCode == Keys.Up)
            {
                e.Handled = true;
                KeyboardMoveRequested?.Invoke(this, -1);
            }
            else if (e.Alt && e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                KeyboardMoveRequested?.Invoke(this, 1);
            }
        };
        WireDragSource(_grip);
        WireDragSource(_header);

        _chevron = new Panel
        {
            Width = 28,
            Height = 28,
            BackColor = Theme.BgSurface,
            Cursor = Cursors.Hand,
            TabStop = true
        };
        Theme.EnableDoubleBuffer(_chevron);
        _chevron.Paint += PaintChevron;
        _chevron.MouseEnter += (_, _) => { _chevronHovered = true; _chevron.Invalidate(); };
        _chevron.MouseLeave += (_, _) => { _chevronHovered = false; _chevron.Invalidate(); };
        _chevron.Click += (_, _) => ToggleExpanded();
        _chevron.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                ToggleExpanded();
            }
        };

        _headerActions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.BgSurface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        _header.Paint += PaintHeader;
        _header.Layout += (_, _) => LayoutHeaderControls();
        _header.Controls.Add(_grip);
        _header.Controls.Add(_headerActions);
        _header.Controls.Add(_chevron);

        _bodyContainer = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.BgSurface,
            Padding = new Padding(24, 20, 24, 22),
            Visible = _expanded
        };
        Theme.EnableDoubleBuffer(_bodyContainer);

        Controls.Add(_bodyContainer);
        Controls.Add(_header);
    }

    public void AddHeaderAction(Control control)
    {
        control.Margin = new Padding(4, 0, 0, 0);
        _headerActions.Controls.Add(control);
        LayoutHeaderControls();
    }

    public void SetExpanded(bool value, bool raiseEvent = true)
    {
        if (_expanded == value) return;
        _expanded = value;
        _bodyContainer.Visible = _expanded;
        _header.Invalidate();
        _chevron.Invalidate();
        Invalidate();
        if (raiseEvent) ExpandedChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleExpanded() => SetExpanded(!_expanded);

    public void SetDraggingVisual(bool dragging)
    {
        _isDragging = dragging;
        Invalidate();
    }

    public int ComputePreferredHeight(int availableExtraHeight = 0)
    {
        var scale = Theme.DpiScale(this);
        var headerH = (int)Math.Round(56 * scale);
        if (!_expanded) return headerH + 3;
        var bodyH = (int)Math.Round(ExpandedBodyHeight * scale);
        if (StretchWhenLast && availableExtraHeight > 0)
        {
            bodyH += availableExtraHeight;
        }
        return headerH + bodyH + 3;
    }

    private void WireDragSource(Control control)
    {
        control.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                _pointerDownOnDragZone = true;
                _dragStartPoint = e.Location;
            }
        };
        control.MouseUp += (_, _) => _pointerDownOnDragZone = false;
        control.MouseMove += (_, e) =>
        {
            if (!_pointerDownOnDragZone || e.Button != MouseButtons.Left) return;
            var dragSize = SystemInformation.DragSize;
            var rect = new Rectangle(
                _dragStartPoint.X - dragSize.Width / 2,
                _dragStartPoint.Y - dragSize.Height / 2,
                dragSize.Width,
                dragSize.Height);

            if (!rect.Contains(e.Location))
            {
                _pointerDownOnDragZone = false;
                DragInitiated?.Invoke(this);
            }
        };
    }

    private void LayoutHeaderControls()
    {
        var scale = Theme.DpiScale(this);
        var h = (int)Math.Round(56 * scale);
        if (_header.Height != h) _header.Height = h;

        var padX = (int)Math.Round(16 * scale);
        var gripSize = (int)Math.Round(28 * scale);
        _grip.SetBounds(padX - (int)Math.Round(4 * scale), (h - gripSize) / 2, gripSize, gripSize);

        var chevSize = (int)Math.Round(28 * scale);
        _chevron.SetBounds(_header.Width - padX - chevSize, (h - chevSize) / 2, chevSize, chevSize);

        var actionsH = _headerActions.PreferredSize.Height;
        var actionsW = _headerActions.PreferredSize.Width;
        _headerActions.SetBounds(
            _chevron.Left - (int)Math.Round(8 * scale) - actionsW,
            (h - actionsH) / 2,
            actionsW,
            actionsH);
    }

    private void PaintGrip(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.BgSurface);

        if (_gripHovered || _grip.Focused)
        {
            using var bgPath = Theme.CreateRoundedRect(new RectangleF(1, 1, _grip.Width - 2, _grip.Height - 2), 5f);
            using var bgBrush = new SolidBrush(Theme.BgSubtle);
            g.FillPath(bgBrush, bgPath);
        }

        var iconSize = Math.Min(15f, _grip.Width * 0.56f);
        var rect = new RectangleF((_grip.Width - iconSize) / 2f, (_grip.Height - iconSize) / 2f, iconSize, iconSize);
        RepoForgeIcons.Draw(g, AppIcon.GripVertical, rect, _gripHovered ? Theme.TextSecondary : Theme.TextDisabled);
    }

    private void PaintChevron(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.BgSurface);

        if (_chevronHovered || _chevron.Focused)
        {
            using var bgPath = Theme.CreateRoundedRect(new RectangleF(1, 1, _chevron.Width - 2, _chevron.Height - 2), 5f);
            using var bgBrush = new SolidBrush(Theme.BgSubtle);
            g.FillPath(bgBrush, bgPath);
        }

        var iconSize = Math.Min(16f, _chevron.Width * 0.58f);
        var rect = new RectangleF((_chevron.Width - iconSize) / 2f, (_chevron.Height - iconSize) / 2f, iconSize, iconSize);
        RepoForgeIcons.Draw(
            g,
            _expanded ? AppIcon.ChevronDown : AppIcon.ChevronRight,
            rect,
            _chevronHovered ? Theme.TextPrimary : Theme.TextMuted);
    }

    private void PaintHeader(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.BgSurface);

        var scale = Theme.DpiScale(this);
        var iconSize = 16f * scale;
        var iconX = _grip.Right + 10f * scale;
        RepoForgeIcons.Draw(g, _icon, new RectangleF(iconX, (_header.Height - iconSize) / 2f, iconSize, iconSize), Theme.TextSecondary);

        var textX = (int)Math.Round(iconX + iconSize + 10f * scale);
        var maxRight = (_headerActions.Controls.Count > 0 ? _headerActions.Left : _chevron.Left) - (int)Math.Round(12 * scale);

        using var titleFont = Theme.DisplayFont(10.5f, FontStyle.Bold);
        var titleSize = TextRenderer.MeasureText(_title, titleFont, new Size(int.MaxValue, _header.Height),
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, _title, titleFont,
            new Rectangle(textX, 0, Math.Max(0, Math.Min(titleSize.Width + 2, maxRight - textX)), _header.Height),
            Theme.TextPrimary,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        var descX = textX + titleSize.Width + (int)Math.Round(12 * scale);
        if (descX + 60 < maxRight && !string.IsNullOrWhiteSpace(_description))
        {
            using var descFont = Theme.BodyFont(8.75f);
            TextRenderer.DrawText(g, _description, descFont,
                new Rectangle(descX, 0, maxRight - descX, _header.Height),
                Theme.TextMuted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        if (_expanded)
        {
            using var dividerPen = new Pen(Theme.BorderSubtle, 1f);
            g.DrawLine(dividerPen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var scale = Theme.DpiScale(this);
        var border = _isDragging ? Theme.Accent : Theme.BorderSubtle;
        var cardRect = new Rectangle(0, 0, Width, Height);
        Theme.DrawRoundedCard(e.Graphics, cardRect, Theme.RadiusLg * scale, Theme.BgSurface, border, drawShadow: true);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var scale = Theme.DpiScale(this);
        var bodyPadX = (int)Math.Round(24 * scale);
        var bodyPadTop = (int)Math.Round(20 * scale);
        var bodyPadBottom = (int)Math.Round(22 * scale);
        _bodyContainer.Padding = new Padding(bodyPadX, bodyPadTop, bodyPadX, bodyPadBottom);
        _header.Region = null;
        UpdateRoundedRegion();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateRoundedRegion();
    }

    private void UpdateRoundedRegion()
    {
        if (Width <= 2 || Height <= 2) return;
        var scale = Theme.DpiScale(this);
        var r = Theme.RadiusLg * scale;
        using var clip = Theme.CreateRoundedRect(new RectangleF(0, 0, Width - 0.5f, Height - 0.5f), r);
        var old = Region;
        Region = new Region(clip);
        old?.Dispose();
    }
}

internal sealed class DraggableSectionHost : Panel
{
    private readonly List<DraggableSectionPanel> _sections = [];
    private DraggableSectionPanel? _dragging;
    private int _dropIndex = -1;
    private Control? _introHeader;
    private const int MaxContentWidthAt96 = 1120;

    public event EventHandler? OrderChanged;

    public IReadOnlyList<string> SectionOrder => _sections.Select(s => s.SectionId).ToList();

    public DraggableSectionHost()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        AutoScroll = true;
        AllowDrop = true;
        BackColor = Theme.BgCanvas;
    }

    public void SetIntroHeader(Control intro)
    {
        _introHeader = intro;
        Controls.Add(intro);
    }

    public void AddSection(DraggableSectionPanel section)
    {
        _sections.Add(section);
        section.ExpandedChanged += (_, _) => ReflowSections();
        section.DragInitiated += BeginSectionDrag;
        section.KeyboardMoveRequested += MoveSectionByOffset;
        section.AllowDrop = true;
        section.DragOver += HandleDragOver;
        section.DragDrop += HandleDragDrop;
        Controls.Add(section);
    }

    public void ApplyOrder(IEnumerable<string> orderIds)
    {
        var map = _sections.ToDictionary(s => s.SectionId, StringComparer.OrdinalIgnoreCase);
        var reordered = new List<DraggableSectionPanel>();
        foreach (var id in orderIds)
        {
            if (map.TryGetValue(id, out var section) && !reordered.Contains(section))
            {
                reordered.Add(section);
            }
        }
        foreach (var section in _sections)
        {
            if (!reordered.Contains(section)) reordered.Add(section);
        }
        _sections.Clear();
        _sections.AddRange(reordered);
        ReflowSections();
    }

    public void ReflowSections()
    {
        if (_sections.Count == 0) return;

        var scale = Theme.DpiScale(this);
        var gap = (int)Math.Round(Theme.Space16 * scale);
        var padX = (int)Math.Round(Theme.Space24 * scale);
        var padTop = (int)Math.Round(Theme.Space24 * scale);
        var padBottom = (int)Math.Round(Theme.Space40 * scale);
        var maxW = (int)Math.Round(MaxContentWidthAt96 * scale);

        var scrollW = VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0;
        var availW = Math.Max(320, ClientSize.Width - padX * 2 - scrollW);
        var contentW = Math.Min(maxW, availW);
        var left = Math.Max(padX, (ClientSize.Width - contentW) / 2);

        SuspendLayout();
        var y = padTop + AutoScrollPosition.Y;

        if (_introHeader is not null)
        {
            var introH = (int)Math.Round(30 * scale);
            _introHeader.SetBounds(left, y, contentW, introH);
            y += introH + (int)Math.Round(Theme.Space12 * scale);
        }

        // Compute extra space to give to the last stretchable expanded section (Build Activity).
        var baseTotal = _sections.Sum(s => s.ComputePreferredHeight(0)) + gap * Math.Max(0, _sections.Count - 1);
        var headerOffset = y - AutoScrollPosition.Y;
        var extra = Math.Max(0, ClientSize.Height - headerOffset - padBottom - baseTotal);

        var stretchSection = _sections.LastOrDefault(s => s.Expanded && s.StretchWhenLast);

        foreach (var section in _sections)
        {
            var h = section.ComputePreferredHeight(section == stretchSection ? extra : 0);
            section.SetBounds(left, y, contentW, h);
            y += h + gap;
        }

        ResumeLayout(true);
        Invalidate();
    }

    private void BeginSectionDrag(DraggableSectionPanel section)
    {
        _dragging = section;
        _dropIndex = _sections.IndexOf(section);
        section.SetDraggingVisual(true);
        try
        {
            DoDragDrop(section.SectionId, DragDropEffects.Move);
        }
        finally
        {
            section.SetDraggingVisual(false);
            _dragging = null;
            _dropIndex = -1;
            Invalidate();
        }
    }

    private void MoveSectionByOffset(DraggableSectionPanel section, int offset)
    {
        var idx = _sections.IndexOf(section);
        var target = idx + offset;
        if (idx < 0 || target < 0 || target >= _sections.Count) return;

        _sections.RemoveAt(idx);
        _sections.Insert(target, section);
        ReflowSections();
        OrderChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        HandleDragOver(this, e);
    }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        HandleDragDrop(this, e);
    }

    private void HandleDragOver(object? sender, DragEventArgs e)
    {
        if (_dragging is null)
        {
            e.Effect = DragDropEffects.None;
            return;
        }

        e.Effect = DragDropEffects.Move;
        var clientPt = PointToClient(new Point(e.X, e.Y));
        var newIndex = _sections.Count;
        for (var i = 0; i < _sections.Count; i++)
        {
            var midY = _sections[i].Top + _sections[i].Height / 2;
            if (clientPt.Y < midY)
            {
                newIndex = i;
                break;
            }
        }

        if (_dropIndex != newIndex)
        {
            _dropIndex = newIndex;
            Invalidate();
        }
    }

    private void HandleDragDrop(object? sender, DragEventArgs e)
    {
        if (_dragging is null || _dropIndex < 0) return;

        var currentIndex = _sections.IndexOf(_dragging);
        if (currentIndex < 0) return;

        var targetIndex = _dropIndex;
        if (currentIndex < targetIndex) targetIndex--;
        targetIndex = Math.Clamp(targetIndex, 0, _sections.Count - 1);

        if (targetIndex != currentIndex)
        {
            _sections.RemoveAt(currentIndex);
            _sections.Insert(targetIndex, _dragging);
            ReflowSections();
            OrderChanged?.Invoke(this, EventArgs.Empty);
        }

        _dropIndex = -1;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_dragging is null || _dropIndex < 0 || _sections.Count == 0) return;

        var scale = Theme.DpiScale(this);
        var gap = (int)Math.Round(Theme.Space16 * scale);
        var lineX = _sections[0].Left;
        var lineW = _sections[0].Width;
        int lineY;
        if (_dropIndex == 0)
        {
            lineY = _sections[0].Top - gap / 2;
        }
        else if (_dropIndex >= _sections.Count)
        {
            var last = _sections[^1];
            lineY = last.Bottom + gap / 2;
        }
        else
        {
            var prev = _sections[_dropIndex - 1];
            var next = _sections[_dropIndex];
            lineY = (prev.Bottom + next.Top) / 2;
        }

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var linePen = new Pen(Theme.Accent, 2.5f);
        using var dotBrush = new SolidBrush(Theme.Accent);
        g.DrawLine(linePen, lineX, lineY, lineX + lineW, lineY);
        g.FillEllipse(dotBrush, lineX - 4f, lineY - 4f, 8f, 8f);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ReflowSections();
    }

    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        Invalidate();
    }
}
