namespace RepoForge.Ui;

/// <summary>Rounded, focus-aware frame around a native <see cref="TextBox"/>, which keeps all normal editing behaviour.</summary>
internal sealed class TextField : Control
{
    private readonly TextBox _box;

    public TextField(TextBox box)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        _box = box;
        _box.BorderStyle = BorderStyle.None;
        _box.BackColor = Theme.Surface;
        _box.ForeColor = Theme.Text;
        _box.GotFocus += (_, _) => Invalidate();
        _box.LostFocus += (_, _) => Invalidate();
        Controls.Add(_box);
        Cursor = Cursors.IBeam;
    }

    protected override void OnMouseDown(MouseEventArgs e) { _box.Focus(); base.OnMouseDown(e); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var font = Fonts.For(this, FontRole.Body);
        if (!ReferenceEquals(_box.Font, font)) _box.Font = font;
        var pad = Theme.S(this, 12);
        _box.SetBounds(pad, (Height - _box.PreferredHeight) / 2, Math.Max(1, Width - pad * 2), _box.PreferredHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Surface);
        Theme.Box(e.Graphics, ClientRectangle, Theme.S(this, Theme.Radius), Theme.Surface,
            _box.Focused ? Theme.Accent : Theme.BorderStrong);
    }
}
