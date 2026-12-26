namespace RepoForge.Ui;

/// <summary>Slim indeterminate progress indicator (the replacement for the marquee ProgressBar).</summary>
internal sealed class ProgressLine : Control
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 25 };
    private float _phase;
    private Color _idle = Theme.Border;

    public ProgressLine()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.ProgressBar;
        _timer.Tick += (_, _) => { _phase = (_phase + .012f) % 1f; Invalidate(); };
    }

    public void Start() { _phase = 0; _timer.Start(); Invalidate(); }
    public void Stop(Color finalColor) { _timer.Stop(); _idle = finalColor; Invalidate(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        var radius = Height / 2;
        var track = _timer.Enabled ? Theme.Border : _idle;
        Theme.Box(g, ClientRectangle, radius, track, track);
        if (!_timer.Enabled) return;
        var chunk = Width / 4;
        var x = (int)(_phase * (Width + chunk)) - chunk;
        var bar = Rectangle.Intersect(new Rectangle(x, 0, chunk, Height), ClientRectangle);
        if (bar.Width > 1) Theme.Box(g, bar, radius, Theme.Accent, Theme.Accent);
    }
}
