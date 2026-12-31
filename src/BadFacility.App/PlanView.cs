using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BadFacility.Core;

namespace BadFacility.App;

/// <summary>The floor plans, from the same list of shapes as the SVG file. Wheel to zoom, drag to move, double-click a room to stand in it.</summary>
public sealed class PlanView : Avalonia.Controls.Control
{
    private static readonly Typeface Letters = new("Segoe UI, Inter, Arial");
    private PlanDrawing? _drawing;
    private Facility? _facility;
    private double _zoom = 1;
    private Avalonia.Vector _move;
    private Avalonia.Point _last;

    public event Action<Room>? RoomChosen;

    public PlanView() => ClipToBounds = true;

    public void Show(Facility f) { (_facility, _drawing) = (f, new PlanDrawing(f.Plan)); InvalidateVisual(); }
    public void Frame() { (_zoom, _move) = (1, default); InvalidateVisual(); }

    private double Scale => _drawing is null ? 1 : Math.Min(Bounds.Width / _drawing.Bounds.Width, Bounds.Height / _drawing.Bounds.Length) * _zoom;
    private Avalonia.Point To(Vector2 p) { var m = _drawing!.Bounds.Middle; return new Avalonia.Point((p.X - m.X) * Scale + Bounds.Width / 2, (p.Y - m.Y) * Scale + Bounds.Height / 2) + _move; }
    private Vector2 From(Avalonia.Point p) { var m = _drawing!.Bounds.Middle; p -= _move; return new((float)((p.X - Bounds.Width / 2) / Scale) + m.X, (float)((p.Y - Bounds.Height / 2) / Scale) + m.Y); }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.White, new Avalonia.Rect(Bounds.Size));
        if (_drawing is null) return;
        double scale = Scale;
        foreach (var m in _drawing.Marks)
        {
            var fill = m.Fill is null ? null : new SolidColorBrush(Color.Parse(m.Fill));
            if (m.Text is { } words)
            {
                if (m.Size * scale < 3.5) continue;
                var text = new FormattedText(words, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Letters, m.Size * scale, fill);
                var at = To(m.Points[0]);
                context.DrawText(text, new(at.X - text.Width / 2, at.Y - text.Baseline));
                continue;
            }
            var pen = m.Line is null ? null : new Pen(new SolidColorBrush(Color.Parse(m.Line)), m.Width * scale, m.Dashed ? new DashStyle([3, 2], 0) : null, lineJoin: PenLineJoin.Round);
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(To(m.Points[0]), m.Closed && fill is not null);
                foreach (var p in m.Points.Skip(1)) g.LineTo(To(p));
                g.EndFigure(m.Closed);
            }
            context.DrawGeometry(m.Closed ? fill : null, pen, shape);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        _last = e.GetPosition(this);
        e.Pointer.Capture(this);
        if (e.ClickCount != 2 || _facility is null) return;
        var p = From(_last);
        for (int level = 0; level < _drawing!.Shifts.Length; level++)
            if (_facility.Plan.Rooms.OrderBy(r => r.Kind == RoomKind.Shaft ? 0 : 1).FirstOrDefault(r => r.Reaches(level) && r.Job != "lift_shaft" && r.Holds(p - _drawing.Shifts[level])) is { } room) { RoomChosen?.Invoke(room); return; }
        Frame();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetCurrentPoint(this);
        if (p.Properties.IsLeftButtonPressed || p.Properties.IsRightButtonPressed || p.Properties.IsMiddleButtonPressed) { _move += p.Position - _last; InvalidateVisual(); }
        _last = p.Position;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => e.Pointer.Capture(null);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (_drawing is null) return;
        var at = e.GetPosition(this);
        var before = From(at);
        _zoom = Math.Clamp(_zoom * Math.Pow(1.15, e.Delta.Y), 0.5, 20);
        _move += at - To(before); // what lies under the mouse stays there
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); InvalidateVisual(); }
}
