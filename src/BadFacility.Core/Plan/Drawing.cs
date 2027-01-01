using System.Globalization;
using System.Net;
using System.Numerics;
using System.Text;

namespace BadFacility.Core;

/// <summary>One thing on a drawing. Colours are #rrggbb or null for none. Texts have one point, their middle.</summary>
public sealed record Mark(Vector2[] Points, string? Fill, string? Line = null, float Width = 0, bool Closed = true, string? Text = null, float Size = 0, bool Dashed = false);

/// <summary>A drawing as a list of simple shapes, in metres. The SVG file and the app draw the same list, so they never differ.</summary>
public abstract class Drawing
{
    protected const string Ink = "#2B2F35", Paper = "#F6F4EF", Rock = "#C9C2B6", Steel = "#7C858E", Alarm = "#C8641E";

    public List<Mark> Marks { get; } = [];
    public Area Bounds { get; protected init; }
    /// <summary>How far the plan of each storey is moved, so that they lie side by side. 0 is the ground, if there is one.</summary>
    public Vector2[] Shifts { get; protected init; } = [];

    /// <summary>The floor plans of a station, whichever kind it is.</summary>
    public static Drawing Of(Plan plan) => plan.Sea is null ? new PlanDrawing(plan) : new SunkenDrawing(plan);

    public static string Words(string id) => char.ToUpperInvariant(id[0]) + id[1..].Replace('_', ' ');
    protected static Area Around(IEnumerable<Area> all) { var l = all.ToList(); return new(l.Min(a => a.X0), l.Min(a => a.Z0), l.Max(a => a.X1), l.Max(a => a.Z1)); }
    protected static Vector2[] Corners(Area a, Vector2 shift) => [new Vector2(a.X0, a.Z0) + shift, new Vector2(a.X1, a.Z0) + shift, new Vector2(a.X1, a.Z1) + shift, new Vector2(a.X0, a.Z1) + shift];
    public static Vector2[] Outline(Room r, Vector2 shift) => [.. r.Edges.Select(e => e.From + shift)];
    protected static Vector2[] Circle(Vector2 at, float radius) => [.. Enumerable.Range(0, 24).Select(i => at + new Vector2(Geo.Cos(i * Geo.Pi / 12), Geo.Sin(i * Geo.Pi / 12)) * radius)];
    protected void Box(Area a, string? fill, Vector2 shift, string? line = null) => Marks.Add(new(Corners(a, shift), fill, line, line is null ? 0 : 0.1f));
    protected void Line(Vector2 a, Vector2 b, string color, float width, Vector2 shift) => Marks.Add(new([a + shift, b + shift], null, color, width, false));
    protected void Text(Vector2 at, string text, float size, bool bold = false) => Marks.Add(new([at], Ink, Text: text, Size: size, Closed: bold));

    /// <summary>A colour thinned with the colour of paper.</summary>
    protected static string Blend(string color, float share)
    {
        int c = Convert.ToInt32(color[1..], 16), p = Convert.ToInt32(Paper[1..], 16), all = 0;
        for (int s = 16; s >= 0; s -= 8) all |= (int)((c >> s & 255) * share + (p >> s & 255) * (1 - share)) << s;
        return $"#{all:X6}";
    }

    public string ToSvg()
    {
        const float scale = 14;
        string N(float v) => MathF.Round(v * scale, 1).ToString("0.#", CultureInfo.InvariantCulture);
        string P(Vector2 p) => $"{N(p.X - Bounds.X0)},{N(p.Y - Bounds.Z0)}";
        var s = new StringBuilder();
        s.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {N(Bounds.Width)} {N(Bounds.Length)}\" font-family=\"Segoe UI, Arial, sans-serif\">\n<rect width=\"100%\" height=\"100%\" fill=\"#FFFFFF\"/>\n");
        foreach (var m in Marks)
        {
            if (m.Text is { } text) { s.Append($"<text x=\"{N(m.Points[0].X - Bounds.X0)}\" y=\"{N(m.Points[0].Y - Bounds.Z0)}\" font-size=\"{N(m.Size)}\" text-anchor=\"middle\" fill=\"{m.Fill}\"{(m.Closed ? " font-weight=\"600\"" : "")}>{WebUtility.HtmlEncode(text)}</text>\n"); continue; }
            string line = m.Line is null ? "" : $" stroke=\"{m.Line}\" stroke-width=\"{N(m.Width)}\"{(m.Dashed ? $" stroke-dasharray=\"{N(0.5f)} {N(0.3f)}\"" : "")}";
            s.Append($"<{(m.Closed ? "polygon" : "polyline")} points=\"{string.Join(' ', m.Points.Select(P))}\" fill=\"{m.Fill ?? "none"}\"{line}/>\n");
        }
        return s.Append("</svg>\n").ToString();
    }
}
