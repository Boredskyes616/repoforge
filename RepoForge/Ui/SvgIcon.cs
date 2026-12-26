using System.Drawing.Drawing2D;
using System.Globalization;
using System.Xml.Linq;

namespace RepoForge.Ui;

/// <summary>
/// Minimal renderer for the stroke-only Lucide SVG icons embedded in the app. Vectors are drawn
/// at the requested pixel size, so they stay sharp at every DPI without a third-party SVG library.
/// </summary>
internal static class SvgIcon
{
    private static readonly Dictionary<string, GraphicsPath> Cache = new();

    public static void Draw(Graphics g, string name, Rectangle bounds, Color color, float strokeWidth = 1.8f)
    {
        var path = Load(name);
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TranslateTransform(bounds.X, bounds.Y);
        g.ScaleTransform(bounds.Width / 24f, bounds.Height / 24f);
        using var pen = new Pen(color, strokeWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawPath(pen, path);
        g.Restore(state);
    }

    internal static GraphicsPath Load(string name)
    {
        if (Cache.TryGetValue(name, out var cached)) return cached;
        using var stream = typeof(SvgIcon).Assembly.GetManifestResourceStream($"RepoForge.Icons.{name}.svg")
            ?? throw new InvalidOperationException("Missing embedded icon: " + name);
        var path = new GraphicsPath();
        foreach (var element in XDocument.Load(stream).Root!.Elements())
        {
            float N(string attribute) => float.Parse(element.Attribute(attribute)?.Value ?? "0", CultureInfo.InvariantCulture);
            path.StartFigure();
            switch (element.Name.LocalName)
            {
                case "path": AddPathData(path, element.Attribute("d")!.Value); break;
                case "circle": path.AddEllipse(N("cx") - N("r"), N("cy") - N("r"), N("r") * 2, N("r") * 2); break;
                case "line": path.AddLine(N("x1"), N("y1"), N("x2"), N("y2")); break;
                case "rect":
                    using (var rect = Theme.Rounded(new RectangleF(N("x"), N("y"), N("width"), N("height")), N("rx")))
                        path.AddPath(rect, false);
                    break;
                default: throw new NotSupportedException("Unsupported SVG element: " + element.Name.LocalName);
            }
        }
        return Cache[name] = path;
    }

    private static void AddPathData(GraphicsPath path, string data)
    {
        var i = 0;
        var command = ' ';
        PointF current = default, start = default, lastControl = default;
        var lastWasCubic = false;

        void Skip() { while (i < data.Length && (char.IsWhiteSpace(data[i]) || data[i] == ',')) i++; }
        float Number()
        {
            Skip();
            var begin = i;
            if (i < data.Length && data[i] is '-' or '+') i++;
            var dot = false;
            while (i < data.Length && (char.IsDigit(data[i]) || (data[i] == '.' && !dot))) dot |= data[i++] == '.';
            return float.Parse(data.AsSpan(begin, i - begin), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
        // Arc flags may be written without separators ("a2 2 0 012 2").
        bool Flag() { Skip(); return data[i++] == '1'; }

        while (true)
        {
            Skip();
            if (i >= data.Length) break;
            if (char.IsLetter(data[i])) command = data[i++];
            var relative = char.IsLower(command);
            PointF Point()
            {
                var x = Number(); var y = Number();
                return relative ? new PointF(current.X + x, current.Y + y) : new PointF(x, y);
            }
            var cubic = false;
            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                    current = start = Point();
                    path.StartFigure();
                    command = relative ? 'l' : 'L';
                    break;
                case 'L': { var to = Point(); path.AddLine(current, to); current = to; break; }
                case 'H': { var x = Number(); var to = new PointF(relative ? current.X + x : x, current.Y); path.AddLine(current, to); current = to; break; }
                case 'V': { var y = Number(); var to = new PointF(current.X, relative ? current.Y + y : y); path.AddLine(current, to); current = to; break; }
                case 'C':
                case 'S':
                {
                    var first = char.ToUpperInvariant(command) == 'C' ? Point()
                        : lastWasCubic ? new PointF(2 * current.X - lastControl.X, 2 * current.Y - lastControl.Y) : current;
                    var second = Point(); var to = Point();
                    path.AddBezier(current, first, second, to);
                    lastControl = second; current = to; cubic = true;
                    break;
                }
                case 'A':
                {
                    var rx = Number(); var ry = Number(); var rotation = Number();
                    var large = Flag(); var sweep = Flag(); var to = Point();
                    AddArc(path, current, to, rx, ry, rotation, large, sweep);
                    current = to;
                    break;
                }
                case 'Z': path.CloseFigure(); current = start; path.StartFigure(); break;
                default: throw new NotSupportedException("Unsupported SVG path command: " + command);
            }
            lastWasCubic = cubic;
        }
    }

    // SVG endpoint arc to cubic Béziers (SVG 1.1, appendix F.6).
    private static void AddArc(GraphicsPath path, PointF from, PointF to, float rxIn, float ryIn, float degrees, bool large, bool sweep)
    {
        double rx = Math.Abs(rxIn), ry = Math.Abs(ryIn);
        if (rx == 0 || ry == 0 || from == to) { path.AddLine(from, to); return; }
        var phi = degrees * Math.PI / 180;
        var cos = Math.Cos(phi); var sin = Math.Sin(phi);
        var dx = (from.X - to.X) / 2.0; var dy = (from.Y - to.Y) / 2.0;
        var x1 = cos * dx + sin * dy; var y1 = -sin * dx + cos * dy;
        var lambda = x1 * x1 / (rx * rx) + y1 * y1 / (ry * ry);
        if (lambda > 1) { rx *= Math.Sqrt(lambda); ry *= Math.Sqrt(lambda); }
        var numerator = rx * rx * ry * ry - rx * rx * y1 * y1 - ry * ry * x1 * x1;
        var factor = Math.Sqrt(Math.Max(0, numerator / (rx * rx * y1 * y1 + ry * ry * x1 * x1))) * (large == sweep ? -1 : 1);
        var cxp = factor * rx * y1 / ry; var cyp = -factor * ry * x1 / rx;
        var cx = cos * cxp - sin * cyp + (from.X + to.X) / 2.0;
        var cy = sin * cxp + cos * cyp + (from.Y + to.Y) / 2.0;
        var theta = Math.Atan2((y1 - cyp) / ry, (x1 - cxp) / rx);
        var delta = Math.Atan2((-y1 - cyp) / ry, (-x1 - cxp) / rx) - theta;
        if (sweep && delta < 0) delta += 2 * Math.PI;
        if (!sweep && delta > 0) delta -= 2 * Math.PI;
        var segments = Math.Max(1, (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 2) - 1e-6));
        var step = delta / segments;
        var k = 4.0 / 3 * Math.Tan(step / 4);
        PointF Map(double u, double v) => new((float)(cx + cos * rx * u - sin * ry * v), (float)(cy + sin * rx * u + cos * ry * v));
        var previous = from;
        for (var n = 0; n < segments; n++)
        {
            double a = theta + step * n, b = a + step;
            var next = n == segments - 1 ? to : Map(Math.Cos(b), Math.Sin(b));
            path.AddBezier(previous,
                Map(Math.Cos(a) - k * Math.Sin(a), Math.Sin(a) + k * Math.Cos(a)),
                Map(Math.Cos(b) + k * Math.Sin(b), Math.Sin(b) - k * Math.Cos(b)),
                next);
            previous = next;
        }
    }
}
