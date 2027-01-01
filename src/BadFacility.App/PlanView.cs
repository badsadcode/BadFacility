using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BadFacility.Core;

namespace BadFacility.App;

/// <summary>The floor plans, from the same list of shapes as the SVG file. Wheel to zoom, drag to move, click a room to choose it, double-click to stand in it.</summary>
public sealed class PlanView : Avalonia.Controls.Control
{
    private static readonly Typeface Letters = new("Segoe UI, Inter, Arial");
    private Core.Drawing? _drawing;
    private Facility? _facility;
    private double _zoom = 1;
    private Avalonia.Vector _move;
    private Avalonia.Point _last, _pressed;
    private Func<string, bool> _locked = _ => false;

    /// <summary>Double-clicked, to stand in it.</summary>
    public event Action<Room>? RoomChosen;
    /// <summary>Clicked once. Nothing if the click met rock.</summary>
    public event Action<Room?>? RoomPicked;
    /// <summary>The room with the blue outline.</summary>
    public Room? Picked { get; private set; }

    public PlanView() => ClipToBounds = true;

    public void Show(Facility f)
    {
        (_facility, _drawing) = (f, Core.Drawing.Of(f.Plan));
        // The same room of the next station, if it has one.
        Pick(Picked is { } p ? f.Plan.Rooms.FirstOrDefault(r => r.Id == p.Id) : null);
    }
    public void ShowLocks(Func<string, bool> locked) { _locked = locked; InvalidateVisual(); }
    public void Pick(Room? room) { Picked = room; RoomPicked?.Invoke(room); InvalidateVisual(); }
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
        if (_facility is null) return;
        for (int level = 0; level < _drawing.Shifts.Length; level++)
            foreach (var r in _facility.Plan.Rooms.Where(r => r.Reaches(level)))
            {
                bool locked = _locked(r.Id), picked = r == Picked;
                if (!locked && !picked) continue;
                var shift = _drawing.Shifts[level];
                var shape = new PolylineGeometry(Core.Drawing.Outline(r, shift).Select(To), true);
                if (locked) context.DrawGeometry(LockTint, new Pen(LockInk, Math.Max(2, 0.35 * scale), lineJoin: PenLineJoin.Round), shape);
                if (picked) context.DrawGeometry(null, new Pen(PickInk, Math.Max(2, 0.18 * scale), lineJoin: PenLineJoin.Round), shape);
                if (locked) Padlock(context, r, shift, scale);
            }
    }

    private static readonly IBrush LockInk = new SolidColorBrush(Color.Parse("#B8860B")), LockTint = new SolidColorBrush(Color.Parse("#30E0A800")), PickInk = new SolidColorBrush(Color.Parse("#1F6FD0"));

    /// <summary>A padlock in a corner of the room, or as close to one as its shape allows.</summary>
    private void Padlock(DrawingContext context, Room r, Vector2 shift, double scale)
    {
        const float wide = 1.1f, high = 0.85f, bow = 0.3f;
        var b = r.Bounds.Metres;
        var corner = new Vector2(b.X0, b.Z0);
        var spot = r.Cells.Keys.Select(c => new Vector2(c.X, c.Z) * Compass.Square).Where(p => r.Holds(p - new Vector2(0.9f, 1.2f)) && r.Holds(p + new Vector2(0.9f, -1.2f)) && r.Holds(p + new Vector2(-0.9f, 0.9f)) && r.Holds(p + new Vector2(0.9f, 0.9f)))
            .DefaultIfEmpty(r.Middle).MinBy(p => Vector2.Distance(p, corner)) + shift;
        var pen = new Pen(LockInk, 0.2 * scale);
        Avalonia.Point left = To(spot + new Vector2(-bow, 0)), right = To(spot + new Vector2(bow, 0));
        var arc = new StreamGeometry();
        using (var g = arc.Open())
        {
            g.BeginFigure(left, false);
            g.LineTo(To(spot + new Vector2(-bow, -0.45f)));
            g.ArcTo(To(spot + new Vector2(bow, -0.45f)), new Avalonia.Size(bow * scale, bow * scale), 0, false, SweepDirection.Clockwise);
            g.LineTo(right);
            g.EndFigure(false);
        }
        context.DrawGeometry(null, pen, arc);
        context.FillRectangle(LockInk, new Avalonia.Rect(To(spot + new Vector2(-wide / 2, 0)), To(spot + new Vector2(wide / 2, high))), (float)(0.12 * scale));
    }

    /// <summary>The room under a point of the screen. A shaft lies on top of the room around it.</summary>
    private Room? RoomAt(Avalonia.Point at)
    {
        if (_facility is null || _drawing is null) return null;
        var p = From(at);
        for (int level = 0; level < _drawing.Shifts.Length; level++)
            if (_facility.Plan.Rooms.OrderBy(r => r.Kind == RoomKind.Shaft ? 0 : 1).FirstOrDefault(r => r.Reaches(level) && r.Job != "lift_shaft" && r.Holds(p - _drawing.Shifts[level])) is { } room) return room;
        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        _last = _pressed = e.GetPosition(this);
        e.Pointer.Capture(this);
        if (e.ClickCount != 2) return;
        if (RoomAt(_last) is { } room) RoomChosen?.Invoke(room); else Frame();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetCurrentPoint(this);
        if (p.Properties.IsLeftButtonPressed || p.Properties.IsRightButtonPressed || p.Properties.IsMiddleButtonPressed) { _move += p.Position - _last; InvalidateVisual(); }
        _last = p.Position;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null);
        // A click, not the end of a drag.
        var way = e.GetPosition(this) - _pressed;
        if (e.InitialPressMouseButton == MouseButton.Left && Math.Abs(way.X) + Math.Abs(way.Y) < 5) Pick(RoomAt(_pressed));
    }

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
