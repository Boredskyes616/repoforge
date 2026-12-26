using System.Diagnostics.CodeAnalysis;
using System.Drawing.Drawing2D;

namespace RepoForge.Controls;

internal enum ButtonVariant
{
    Primary,
    Secondary,
    Tertiary,
    Destructive
}

internal sealed class ModernButton : Control, IButtonControl
{
    private ButtonVariant _variant = ButtonVariant.Secondary;
    private AppIcon? _icon;
    private bool _hovered;
    private bool _pressed;
    private bool _focused;
    private bool _isDefault;
    private int _iconSize = 14;
    private int _horizontalPadding = 14;
    private bool _compact;

    public event EventHandler? Clicked;

    public ButtonVariant Variant
    {
        get => _variant;
        set { _variant = value; Invalidate(); }
    }

    public AppIcon? Icon
    {
        get => _icon;
        set { _icon = value; UpdatePreferredSize(); Invalidate(); }
    }

    public int IconSize
    {
        get => _iconSize;
        set { _iconSize = value; Invalidate(); }
    }

    public bool Compact
    {
        get => _compact;
        set
        {
            _compact = value;
            _horizontalPadding = value ? 10 : 14;
            Font = Theme.BodyFont(value ? 8.5f : 9f, _variant == ButtonVariant.Primary ? FontStyle.Bold : FontStyle.Regular);
            UpdatePreferredSize();
            Invalidate();
        }
    }

    public DialogResult DialogResult { get; set; } = DialogResult.None;

    public void NotifyDefault(bool value)
    {
        if (_isDefault == value) return;
        _isDefault = value;
        Invalidate();
    }

    public ModernButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = Theme.BgSurface;
        Font = Theme.BodyFont(9f, FontStyle.Regular);
        Height = 36;
    }

    [AllowNull]
    public override string Text
    {
        get => base.Text;
        set { base.Text = value ?? string.Empty; UpdatePreferredSize(); Invalidate(); }
    }

    public void UpdatePreferredSize()
    {
        var scale = Theme.DpiScale(this);
        var height = (int)Math.Round((_compact ? 30 : 36) * scale);
        var hPad = (int)Math.Round((_variant == ButtonVariant.Primary ? 18 : _horizontalPadding) * scale);
        var gap = _icon.HasValue && !string.IsNullOrEmpty(Text) ? (int)Math.Round((_compact ? 5 : 7) * scale) : 0;
        var iconW = _icon.HasValue ? (int)Math.Round(_iconSize * scale) : 0;
        var textSize = string.IsNullOrEmpty(Text)
            ? Size.Empty
            : TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, height), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        Width = hPad * 2 + iconW + gap + textSize.Width + 2;
        Height = height;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdatePreferredSize();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdatePreferredSize();
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        _pressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (Enabled && e.Button == MouseButtons.Left)
        {
            Focus();
            _pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (Enabled && _pressed && e.Button == MouseButtons.Left)
        {
            _pressed = false;
            var inside = ClientRectangle.Contains(e.Location);
            Invalidate();
            if (inside) PerformClick();
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _focused = true;
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _focused = false;
        _pressed = false;
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
        {
            e.Handled = true;
            PerformClick();
        }
    }

    public void PerformClick()
    {
        if (!Enabled) return;
        OnClick(EventArgs.Empty);
        Clicked?.Invoke(this, EventArgs.Empty);
        if (DialogResult != DialogResult.None && FindForm() is Form form)
        {
            form.DialogResult = DialogResult;
            form.Close();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.BgSurface);

        var (bg, border, fg) = ResolveColors();
        var scale = Theme.DpiScale(this);
        var radius = Theme.RadiusMd * scale;

        if ((_focused || _isDefault) && Enabled)
        {
            var ringRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using var ringPath = Theme.CreateRoundedRect(ringRect, radius + 1.5f);
            using var ringPen = new Pen(Theme.AccentRing, 2.5f);
            g.DrawPath(ringPen, ringPath);
        }

        var inset = 2f;
        var rect = new RectangleF(inset, inset, Width - inset * 2f - 0.5f, Height - inset * 2f - 0.5f);
        using var path = Theme.CreateRoundedRect(rect, radius);

        if (bg.A > 0)
        {
            using var fillBrush = new SolidBrush(bg);
            g.FillPath(fillBrush, path);
        }

        if (border.A > 0)
        {
            using var borderPen = new Pen(border, 1f);
            g.DrawPath(borderPen, path);
        }

        var iconSz = _icon.HasValue ? _iconSize * scale : 0f;
        var gap = _icon.HasValue && !string.IsNullOrEmpty(Text) ? (_compact ? 5f : 7f) * scale : 0f;
        var textSize = string.IsNullOrEmpty(Text)
            ? Size.Empty
            : TextRenderer.MeasureText(Text, Font, Size, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        var contentWidth = iconSz + gap + textSize.Width;
        var startX = (Width - contentWidth) / 2f;

        if (_icon.HasValue)
        {
            var iconRect = new RectangleF(startX, (Height - iconSz) / 2f, iconSz, iconSz);
            RepoForgeIcons.Draw(g, _icon.Value, iconRect, fg);
            startX += iconSz + gap;
        }

        if (!string.IsNullOrEmpty(Text))
        {
            var textRect = new Rectangle((int)Math.Round(startX), 0, textSize.Width + 4, Height);
            TextRenderer.DrawText(
                g, Text, Font, textRect, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    private (Color bg, Color border, Color fg) ResolveColors()
    {
        if (!Enabled)
        {
            return _variant switch
            {
                ButtonVariant.Primary => (Theme.AccentBtnDisabled, Theme.AccentBtnDisabled, Color.White),
                ButtonVariant.Tertiary => (Color.Transparent, Color.Transparent, Theme.TextDisabled),
                _ => (Theme.BgSubtle, Theme.BorderSubtle, Theme.TextDisabled)
            };
        }

        return _variant switch
        {
            ButtonVariant.Primary => _pressed
                ? (Theme.AccentBtnActive, Theme.AccentBtnActive, Color.White)
                : _hovered
                    ? (Theme.AccentBtnHover, Theme.AccentBtnHover, Color.White)
                    : (Theme.AccentBtn, Theme.AccentBtn, Color.White),

            ButtonVariant.Destructive => _pressed
                ? (Theme.DangerBgActive, Theme.DangerBorderHover, Theme.DangerText)
                : _hovered
                    ? (Theme.DangerBgHover, Theme.DangerBorderHover, Theme.DangerText)
                    : (Theme.DangerBg, Theme.DangerBorder, Theme.DangerText),

            ButtonVariant.Tertiary => _pressed
                ? (Theme.BgPressed, Color.Transparent, Theme.TextPrimary)
                : _hovered
                    ? (Theme.BgSubtle, Color.Transparent, Theme.TextPrimary)
                    : (Color.Transparent, Color.Transparent, Theme.TextSecondary),

            _ => _pressed
                ? (Theme.BgPressed, Theme.BorderStrong, Theme.TextPrimary)
                : _hovered
                    ? (Theme.BgHover, Theme.BorderStrong, Theme.TextPrimary)
                    : (Theme.BgSurface, Theme.BorderDefault, Theme.TextPrimary)
        };
    }
}

internal sealed class ModernTextBox : Control
{
    private readonly TextBox _inner;
    private bool _hovered;
    private bool _focused;

    public new event EventHandler? TextChanged;

    [AllowNull]
    public override string Text
    {
        get => _inner.Text;
        set => _inner.Text = value ?? string.Empty;
    }

    public string PlaceholderText
    {
        get => _inner.PlaceholderText;
        set => _inner.PlaceholderText = value;
    }

    public bool Monospace
    {
        set => _inner.Font = value ? Theme.MonoFont(8.75f) : Theme.BodyFont(9f);
    }

    public bool ReadOnly
    {
        get => _inner.ReadOnly;
        set { _inner.ReadOnly = value; Invalidate(); }
    }

    public ModernTextBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.BgSurface;
        Height = 36;
        Cursor = Cursors.IBeam;

        _inner = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Theme.BgSurface,
            ForeColor = Theme.TextPrimary,
            Font = Theme.BodyFont(9f)
        };
        _inner.TextChanged += (_, e) => TextChanged?.Invoke(this, e);
        _inner.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        _inner.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        _inner.MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
        _inner.MouseLeave += (_, _) => { _hovered = false; Invalidate(); };

        Controls.Add(_inner);
    }

    public void Clear() => _inner.Clear();

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var scale = Theme.DpiScale(this);
        var padX = (int)Math.Round(12 * scale);
        var innerH = _inner.PreferredHeight;
        _inner.SetBounds(padX, Math.Max(4, (Height - innerH) / 2), Math.Max(10, Width - padX * 2), innerH);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _inner.Focus();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        _inner.Enabled = Enabled;
        _inner.BackColor = Enabled ? Theme.BgSurface : Theme.BgSubtle;
        _inner.ForeColor = Enabled ? Theme.TextPrimary : Theme.TextDisabled;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.BgSurface);

        var scale = Theme.DpiScale(this);
        var radius = Theme.RadiusMd * scale;

        if (_focused && Enabled)
        {
            var ringRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using var ringPath = Theme.CreateRoundedRect(ringRect, radius + 1.5f);
            using var ringPen = new Pen(Theme.AccentRing, 2.5f);
            g.DrawPath(ringPen, ringPath);
        }

        var rect = new RectangleF(2f, 2f, Width - 4.5f, Height - 4.5f);
        var bg = Enabled ? Theme.BgSurface : Theme.BgSubtle;
        var border = _focused && Enabled
            ? Theme.Accent
            : _hovered && Enabled
                ? Theme.BorderStrong
                : Theme.BorderDefault;

        using var path = Theme.CreateRoundedRect(rect, radius);
        using var fill = new SolidBrush(bg);
        using var pen = new Pen(border, 1f);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);
    }
}

internal sealed class ModernComboBox : Control
{
    private readonly ComboBox _inner;
    private bool _hovered;
    private bool _focused;

    public event EventHandler? SelectedIndexChanged;

    public ComboBox.ObjectCollection Items => _inner.Items;

    public int SelectedIndex
    {
        get => _inner.SelectedIndex;
        set { _inner.SelectedIndex = value; Invalidate(); }
    }

    public object? SelectedItem => _inner.SelectedItem;

    public ModernComboBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.BgSurface;
        Height = 36;
        Cursor = Cursors.Hand;

        _inner = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            DrawMode = DrawMode.OwnerDrawFixed,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.BgSurface,
            ForeColor = Theme.TextPrimary,
            Font = Theme.BodyFont(9f),
            ItemHeight = 28,
            IntegralHeight = false
        };

        _inner.DrawItem += OnDrawItem;
        _inner.SelectedIndexChanged += (_, e) => { Invalidate(); SelectedIndexChanged?.Invoke(this, e); };
        _inner.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        _inner.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        _inner.MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
        _inner.MouseLeave += (_, _) => { _hovered = false; Invalidate(); };

        Controls.Add(_inner);
    }

    private void OnDrawItem(object? sender, DrawItemEventArgs e)
    {
        var g = e.Graphics;
        var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        var bg = selected ? Theme.AccentSoft : Theme.BgSurface;
        using var bgBrush = new SolidBrush(bg);
        g.FillRectangle(bgBrush, e.Bounds);

        if (e.Index >= 0 && e.Index < _inner.Items.Count)
        {
            var text = _inner.Items[e.Index]?.ToString() ?? string.Empty;
            var fg = selected ? Theme.TextPrimary : Theme.TextSecondary;
            var textRect = new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height);
            TextRenderer.DrawText(
                g, text, _inner.Font, textRect, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var scale = Theme.DpiScale(this);
        var inset = (int)Math.Round(6 * scale);
        _inner.ItemHeight = (int)Math.Round(28 * scale);
        _inner.SetBounds(inset, Math.Max(4, (Height - _inner.Height) / 2), Math.Max(10, Width - inset * 2 - 22), _inner.Height);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (Enabled)
        {
            _inner.Focus();
            _inner.DroppedDown = !_inner.DroppedDown;
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        _inner.Enabled = Enabled;
        _inner.BackColor = Enabled ? Theme.BgSurface : Theme.BgSubtle;
        _inner.ForeColor = Enabled ? Theme.TextPrimary : Theme.TextDisabled;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.BgSurface);

        var scale = Theme.DpiScale(this);
        var radius = Theme.RadiusMd * scale;

        if (_focused && Enabled)
        {
            var ringRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using var ringPath = Theme.CreateRoundedRect(ringRect, radius + 1.5f);
            using var ringPen = new Pen(Theme.AccentRing, 2.5f);
            g.DrawPath(ringPen, ringPath);
        }

        var rect = new RectangleF(2f, 2f, Width - 4.5f, Height - 4.5f);
        var bg = Enabled ? Theme.BgSurface : Theme.BgSubtle;
        var border = _focused && Enabled
            ? Theme.Accent
            : _hovered && Enabled
                ? Theme.BorderStrong
                : Theme.BorderDefault;

        using var path = Theme.CreateRoundedRect(rect, radius);
        using var fill = new SolidBrush(bg);
        using var pen = new Pen(border, 1f);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        // Clean right-side chevron (covers native combo button cleanly)
        var chevronAreaX = Width - (int)Math.Round(30 * scale);
        using var coverBrush = new SolidBrush(bg);
        g.FillRectangle(coverBrush, chevronAreaX, 4, (int)Math.Round(25 * scale), Height - 8);

        var cSize = 14f * scale;
        var cRect = new RectangleF(Width - 24f * scale, (Height - cSize) / 2f, cSize, cSize);
        RepoForgeIcons.Draw(g, AppIcon.ChevronDown, cRect, Enabled ? Theme.TextMuted : Theme.TextDisabled);
    }
}

internal sealed class ModernCheckBox : Control
{
    private bool _checked;
    private string _description = string.Empty;
    private bool _hovered;
    private bool _focused;

    public event EventHandler? CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string Description
    {
        get => _description;
        set { _description = value; Invalidate(); }
    }

    public ModernCheckBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = Theme.BgSurface;
        Font = Theme.BodyFont(9f, FontStyle.Bold);
        Height = 52;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (Enabled && e.Button == MouseButtons.Left)
        {
            Focus();
            Checked = !Checked;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _focused = true;
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _focused = false;
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Enabled && e.KeyCode == Keys.Space)
        {
            e.Handled = true;
            Checked = !Checked;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.BgSurface);

        var scale = Theme.DpiScale(this);
        if (_hovered && Enabled)
        {
            using var hoverPath = Theme.CreateRoundedRect(new RectangleF(0, 0, Width - 1f, Height - 1f), Theme.RadiusMd * scale);
            using var hoverBrush = new SolidBrush(Theme.BgHover);
            g.FillPath(hoverBrush, hoverPath);
        }

        var boxSize = 16f * scale;
        var boxX = 8f * scale;
        var boxY = 9f * scale;
        var boxRect = new RectangleF(boxX, boxY, boxSize, boxSize);

        if (_focused && Enabled)
        {
            var ringRect = new RectangleF(boxX - 2f, boxY - 2f, boxSize + 4f, boxSize + 4f);
            using var ringPath = Theme.CreateRoundedRect(ringRect, (Theme.RadiusSm + 1) * scale);
            using var ringPen = new Pen(Theme.AccentRing, 2.5f);
            g.DrawPath(ringPen, ringPath);
        }

        using (var boxPath = Theme.CreateRoundedRect(boxRect, 4f * scale))
        {
            if (_checked)
            {
                var fillColor = Enabled ? Theme.AccentBtn : Theme.AccentBtnDisabled;
                using var fill = new SolidBrush(fillColor);
                g.FillPath(fill, boxPath);
                using var checkPen = new Pen(Color.White, Math.Max(1.6f, 2f * scale))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawLines(checkPen, [
                    new PointF(boxX + boxSize * 0.23f, boxY + boxSize * 0.53f),
                    new PointF(boxX + boxSize * 0.43f, boxY + boxSize * 0.73f),
                    new PointF(boxX + boxSize * 0.78f, boxY + boxSize * 0.30f)
                ]);
            }
            else
            {
                using var fill = new SolidBrush(Enabled ? Theme.BgSurface : Theme.BgSubtle);
                using var pen = new Pen(_hovered && Enabled ? Theme.Accent : Theme.BorderStrong, 1.4f);
                g.FillPath(fill, boxPath);
                g.DrawPath(pen, boxPath);
            }
        }

        var textX = (int)Math.Round(boxX + boxSize + 10f * scale);
        var textW = Math.Max(10, Width - textX - (int)Math.Round(8 * scale));

        var titleColor = Enabled ? Theme.TextPrimary : Theme.TextDisabled;
        var titleRect = new Rectangle(textX, (int)Math.Round(6 * scale), textW, (int)Math.Round(20 * scale));
        TextRenderer.DrawText(
            g, Text, Font, titleRect, titleColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (!string.IsNullOrEmpty(_description))
        {
            using var descFont = Theme.BodyFont(8.25f);
            var descColor = Enabled ? Theme.TextMuted : Theme.TextDisabled;
            var descRect = new Rectangle(textX, (int)Math.Round(26 * scale), textW, (int)Math.Round(18 * scale));
            TextRenderer.DrawText(
                g, _description, descFont, descRect, descColor,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }
}

internal enum ProgressVisualState
{
    Idle,
    Running,
    Succeeded,
    Failed
}

internal sealed class ModernProgressBar : Control
{
    private readonly System.Windows.Forms.Timer _timer;
    private ProgressVisualState _state = ProgressVisualState.Idle;
    private float _phase;

    public ProgressVisualState VisualState
    {
        get => _state;
        set
        {
            _state = value;
            if (value == ProgressVisualState.Running)
            {
                _phase = 0f;
                _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
            Invalidate();
        }
    }

    public ModernProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.BgSurface;
        Height = 6;
        _timer = new System.Windows.Forms.Timer { Interval = 16 };
        _timer.Tick += (_, _) =>
        {
            _phase += 0.018f;
            if (_phase > 1.35f) _phase = -0.35f;
            Invalidate();
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.BgSurface);

        var trackRect = new RectangleF(0, 0, Width, Height);
        var radius = Height / 2f;
        using var trackPath = Theme.CreateRoundedRect(trackRect, radius);
        using var trackBrush = new SolidBrush(Theme.BgSubtle);
        g.FillPath(trackBrush, trackPath);

        if (_state == ProgressVisualState.Idle) return;

        g.SetClip(trackPath);
        if (_state == ProgressVisualState.Running)
        {
            var barW = Width * 0.34f;
            var barX = _phase * Width;
            using var barPath = Theme.CreateRoundedRect(new RectangleF(barX, 0, barW, Height), radius);
            using var barBrush = new SolidBrush(Theme.Accent);
            g.FillPath(barBrush, barPath);
        }
        else
        {
            var color = _state == ProgressVisualState.Succeeded ? Theme.SuccessText : Theme.DangerText;
            using var barBrush = new SolidBrush(color);
            g.FillPath(barBrush, trackPath);
        }
        g.ResetClip();
    }
}

internal sealed class DetectionBanner : Control
{
    private string _detectedName = "Automatic";
    private string _detectedDescription = "Supports .NET, Node.js, Python, PHP, Java, Go, Rust, Docker and static sites";

    public void SetPlan(string name, string description)
    {
        _detectedName = string.IsNullOrWhiteSpace(name) ? "Automatic" : name.Trim();
        _detectedDescription = description;
        Invalidate();
    }

    public void Reset()
    {
        _detectedName = "Automatic";
        _detectedDescription = "Supports .NET, Node.js, Python, PHP, Java, Go, Rust, Docker and static sites";
        Invalidate();
    }

    public DetectionBanner()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.BgSurface;
        Height = 38;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.BgSurface);

        var scale = Theme.DpiScale(this);
        var rect = new RectangleF(0, 0, Width - 0.5f, Height - 0.5f);
        using var path = Theme.CreateRoundedRect(rect, Theme.RadiusMd * scale);
        using var brush = new SolidBrush(Theme.BgSubtle);
        g.FillPath(brush, path);

        var padX = (int)Math.Round(12 * scale);
        using var mutedFont = Theme.BodyFont(8.5f, FontStyle.Regular);
        using var boldFont = Theme.BodyFont(8.5f, FontStyle.Bold);

        var prefix = "Technology detection";
        var sep = "  /  ";
        var prefixSize = TextRenderer.MeasureText(prefix, mutedFont, Size, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        var sepSize = TextRenderer.MeasureText(sep, mutedFont, Size, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        var nameSize = TextRenderer.MeasureText(_detectedName, boldFont, Size, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        var x = padX;
        TextRenderer.DrawText(g, prefix, mutedFont, new Rectangle(x, 0, prefixSize.Width, Height), Theme.TextMuted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        x += prefixSize.Width;

        TextRenderer.DrawText(g, sep, mutedFont, new Rectangle(x, 0, sepSize.Width, Height), Theme.BorderStrong,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        x += sepSize.Width;

        TextRenderer.DrawText(g, _detectedName, boldFont, new Rectangle(x, 0, nameSize.Width + 2, Height), Theme.TextPrimary,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        x += nameSize.Width + (int)Math.Round(16 * scale);

        if (x < Width - padX)
        {
            var rightRect = new Rectangle(x, 0, Width - x - padX, Height);
            TextRenderer.DrawText(g, _detectedDescription, mutedFont, rightRect, Theme.TextSecondary,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }
}

internal enum DialogTone
{
    Info,
    Warning,
    Error,
    Success
}

internal sealed class ModernDialog : Form
{
    private ModernDialog(string title, string message, DialogTone tone)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.BgSurface;
        ForeColor = Theme.TextPrimary;
        Font = Theme.BodyFont(9.25f);
        Width = 460;
        MinimumSize = new Size(420, 190);
        AutoSize = false;

        var header = new Panel { Dock = DockStyle.Top, Height = 50, BackColor = Theme.BgSurface, Padding = new Padding(22, 0, 22, 0) };
        header.Paint += (_, e) =>
        {
            using var linePen = new Pen(Theme.BorderSubtle, 1f);
            e.Graphics.DrawLine(linePen, 0, header.Height - 1, header.Width, header.Height - 1);
            var (icon, color) = tone switch
            {
                DialogTone.Success => (AppIcon.CheckCircle, Theme.SuccessText),
                DialogTone.Warning => (AppIcon.AlertTriangle, Theme.WarningText),
                DialogTone.Error => (AppIcon.AlertCircle, Theme.DangerText),
                _ => (AppIcon.Info, Theme.TextSecondary)
            };
            RepoForgeIcons.Draw(e.Graphics, icon, new RectangleF(20, (header.Height - 18) / 2f, 18, 18), color);
            using var titleFont = Theme.DisplayFont(10.5f, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, title, titleFont, new Rectangle(48, 0, header.Width - 68, header.Height),
                Theme.TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        };

        var bodyLabel = new Label
        {
            Text = message,
            ForeColor = Theme.TextSecondary,
            Font = Theme.BodyFont(9.25f),
            AutoSize = false,
            Dock = DockStyle.Fill,
            Padding = new Padding(22, 16, 22, 16)
        };

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = Theme.BgCanvas };
        footer.Paint += (_, e) =>
        {
            using var linePen = new Pen(Theme.BorderSubtle, 1f);
            e.Graphics.DrawLine(linePen, 0, 0, footer.Width, 0);
        };

        var ok = new ModernButton
        {
            Text = "OK",
            Variant = ButtonVariant.Primary,
            DialogResult = DialogResult.OK
        };
        ok.UpdatePreferredSize();
        ok.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        ok.Location = new Point(footer.Width - ok.Width - 20, (footer.Height - ok.Height) / 2);
        footer.Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = ok;

        var preferredBodyHeight = Math.Max(68, TextRenderer.MeasureText(
            message, bodyLabel.Font, new Size(Width - 52, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + 36);
        ClientSize = new Size(Width - 16, header.Height + preferredBodyHeight + footer.Height);

        Controls.Add(bodyLabel);
        Controls.Add(footer);
        Controls.Add(header);
    }

    public static void Show(IWin32Window? owner, string title, string message, DialogTone tone = DialogTone.Info)
    {
        using var dlg = new ModernDialog(title, message, tone);
        dlg.ShowDialog(owner);
    }
}
