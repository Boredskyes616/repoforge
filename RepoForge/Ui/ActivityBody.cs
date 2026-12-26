using System.Runtime.InteropServices;

namespace RepoForge.Ui;

internal enum ActivityState { Ready, Building, Succeeded, Failed, Cancelled }

/// <summary>State badge, status line, progress indicator and the live log.</summary>
internal sealed class ActivityBody : SectionBody
{
    private readonly Label _status;
    private readonly ProgressLine _progress;
    private readonly RichTextBox _log;
    private readonly ForgeButton _copyLog = new() { Text = "Copy Log", IconName = "copy", Kind = ButtonKind.Tertiary };
    private readonly ForgeButton _clearLog = new() { Text = "Clear Log", IconName = "trash-2", Kind = ButtonKind.Tertiary };
    private Rectangle _pill, _frame;
    private ActivityState _state = ActivityState.Ready;

    public ActivityBody(Label status, ProgressLine progress, RichTextBox log)
    {
        _status = status;
        _progress = progress;
        _log = log;
        _status.AutoSize = false;
        _status.AutoEllipsis = true;
        _status.UseMnemonic = false;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.ForeColor = Theme.Muted;
        _log.BorderStyle = BorderStyle.None;
        _log.ReadOnly = true;
        _log.DetectUrls = false;
        _log.BackColor = Theme.Subtle;
        _log.ForeColor = Theme.Text;
        _log.AccessibleName = "Build log";
        _log.GotFocus += (_, _) => Invalidate();
        _log.LostFocus += (_, _) => Invalidate();

        _copyLog.Click += (_, _) =>
        {
            if (_log.TextLength == 0) return;
            try { Clipboard.SetText(_log.Text); }
            catch (ExternalException) { /* Clipboard may be temporarily unavailable. */ }
        };
        _clearLog.Click += (_, _) => _log.Clear();

        Controls.AddRange(new Control[] { _status, _progress, _log, _copyLog, _clearLog });
        ResizeRedraw = true;
    }

    public ActivityState State => _state;

    public void SetState(ActivityState state)
    {
        _state = state;
        if (state == ActivityState.Building) _progress.Start();
        else _progress.Stop(state switch
        {
            ActivityState.Succeeded => Theme.Success,
            ActivityState.Failed => Theme.Danger,
            _ => Theme.Border
        });
        Invalidate();
    }

    public override int HeightFor(int width) => Theme.S(this, 320);

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var font = Fonts.For(this, FontRole.Body);
        if (!ReferenceEquals(_status.Font, font)) _status.Font = font;
        var code = Fonts.For(this, FontRole.Code);
        if (!ReferenceEquals(_log.Font, code)) _log.Font = code;

        var row = Theme.S(this, 32);
        var gap = Theme.S(this, 8);
        var buttonHeight = Theme.S(this, Theme.ControlHeight);
        var copyWidth = Math.Max(Theme.S(this, 104), _copyLog.IdealWidth);
        var clearWidth = Math.Max(Theme.S(this, 104), _clearLog.IdealWidth);
        _pill = new Rectangle(0, 0, Theme.S(this, 96), Theme.S(this, 24));
        _clearLog.SetBounds(Math.Max(0, Width - clearWidth), 0, clearWidth, buttonHeight);
        _copyLog.SetBounds(Math.Max(0, _clearLog.Left - gap - copyWidth), 0, copyWidth, buttonHeight);
        var statusX = _pill.Right + Theme.S(this, 12);
        var statusRight = _copyLog.Left - gap;
        _status.SetBounds(statusX, 0, Math.Max(1, statusRight - statusX), row);
        _progress.SetBounds(0, row + Theme.S(this, 8), Width, Theme.S(this, 4));
        var top = _progress.Bottom + Theme.S(this, 12);
        _frame = new Rectangle(0, top, Width, Math.Max(1, Height - top));
        var inset = Theme.S(this, 12);
        _log.SetBounds(_frame.X + inset, _frame.Y + inset, Math.Max(1, _frame.Width - inset - 2), Math.Max(1, _frame.Height - inset * 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var (fill, ink) = _state switch
        {
            ActivityState.Building => (Theme.AccentSoft, Theme.AccentPressed),
            ActivityState.Succeeded => (Theme.SuccessSoft, Theme.Success),
            ActivityState.Failed => (Theme.DangerSoft, Theme.Danger),
            _ => (Theme.Hover, Theme.Muted)
        };
        Theme.Box(e.Graphics, _pill, _pill.Height / 2, fill, fill);
        TextRenderer.DrawText(e.Graphics, _state.ToString(), Fonts.For(this, FontRole.Label), _pill, ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        Theme.Box(e.Graphics, _frame, Theme.S(this, Theme.Radius), Theme.Subtle, _log.Focused ? Theme.Accent : Theme.Border);
    }
}
