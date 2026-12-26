namespace RepoForge.Ui;

/// <summary>Label-above-input form grid: two columns when there is room, one when narrow.</summary>
internal sealed class FieldGrid : SectionBody
{
    private sealed record Field(string Label, Control Input, ForgeButton? Action, bool Wide);
    private readonly List<Field> _fields = new();
    private readonly List<(Control Note, int Height)> _footers = new();

    public void Add(string label, Control input, ForgeButton? action = null, bool wide = false)
    {
        input.AccessibleName = label;
        var host = input is TextBox text ? new TextField(text) : input;
        _fields.Add(new Field(label, host, action, wide));
        Controls.Add(host);
        if (action is not null) Controls.Add(action);
    }

    /// <summary>Adds a full-width control below the fields, with a 96-DPI design height.</summary>
    public void AddFooter(Control control, int height)
    {
        _footers.Add((control, height));
        Controls.Add(control);
    }

    public override int HeightFor(int width) => Arrange(width, apply: false);

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Arrange(Width, apply: true);
        Invalidate();
    }

    private int Arrange(int width, bool apply)
    {
        var gap = Theme.S(this, Theme.Space2);
        var labelHeight = Theme.S(this, 24);
        var controlHeight = Theme.S(this, Theme.ControlHeight);
        var columns = width >= Theme.S(this, 520) ? 2 : 1;
        var column = 0;
        var y = 0;

        foreach (var field in _fields)
        {
            var wide = field.Wide || columns == 1;
            if (wide && column > 0) { column = 0; y += labelHeight + controlHeight + gap; }
            var cell = wide ? width : (width - gap) / 2;
            var x = column * (cell + gap);
            if (apply)
            {
                var actionWidth = field.Action?.IdealWidth ?? 0;
                var spacing = field.Action is null ? 0 : Theme.S(this, Theme.Space1);
                field.Input.SetBounds(x, y + labelHeight, Math.Max(1, cell - actionWidth - spacing), controlHeight);
                field.Input.Tag = new Rectangle(x, y, cell, labelHeight);
                field.Action?.SetBounds(x + cell - actionWidth, y + labelHeight, actionWidth, controlHeight);
            }
            if (wide || ++column == columns) { column = 0; y += labelHeight + controlHeight + gap; }
        }
        if (column > 0) y += labelHeight + controlHeight + gap;

        foreach (var (control, design) in _footers)
        {
            var height = Theme.S(this, design);
            if (apply) control.SetBounds(0, y, width, height);
            y += height + gap;
        }
        return Math.Max(0, y - gap);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        foreach (var field in _fields)
            if (field.Input.Tag is Rectangle bounds)
                TextRenderer.DrawText(e.Graphics, field.Label, Fonts.For(this, FontRole.Label), bounds, Theme.Muted,
                    TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Grid of <see cref="ForgeCheck"/> options.</summary>
internal sealed class OptionGrid : SectionBody
{
    private readonly List<ForgeCheck> _options = new();

    public void Add(params ForgeCheck[] options)
    {
        _options.AddRange(options);
        Controls.AddRange(options);
    }

    public override int HeightFor(int width) => Arrange(width, apply: false);

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Arrange(Width, apply: true);
    }

    private int Arrange(int width, bool apply)
    {
        var gap = Theme.S(this, Theme.Space1);
        var columns = width >= Theme.S(this, 520) ? 2 : 1;
        var cell = (width - gap * (columns - 1)) / columns;
        var y = 0;
        for (var i = 0; i < _options.Count; i += columns)
        {
            var row = _options.Skip(i).Take(columns).ToList();
            var height = row.Max(o => o.HeightFor(cell));
            if (apply)
                for (var c = 0; c < row.Count; c++) row[c].SetBounds(c * (cell + gap), y, cell, height);
            y += height + gap;
        }
        return Math.Max(0, y - gap);
    }
}
