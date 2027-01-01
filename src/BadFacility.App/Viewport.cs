using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Rendering;
using Avalonia.Threading;
using BadFacility.Core;
using BadFacility.Rendering;
using Look = BadFacility.Rendering.Look;
using Rect = Avalonia.Rect;

namespace BadFacility.App;

/// <summary>The live picture. From above it draws when something has changed; in walk mode it keeps time for doors, lift and legs.</summary>
public sealed class Viewport : OpenGlControlBase, ICustomHitTest
{
    private const float Eyes = 0.16f; // below the top of the head
    private FacilityRenderer? _renderer;
    private Facility? _facility;
    private Visit? _visit;
    private float _yaw = 0.5f, _pitch = 0.95f, _distance = 3, _heading, _tilt, _eyes = 1.7f;
    private Vector3 _target;
    private Point _last;
    private readonly HashSet<Key> _keys = [];
    private readonly DispatcherTimer _clock;
    private DateTime _before;

    public event Action<FrameStats>? Drawn;
    public event Action<string>? Failed;
    /// <summary>What E does here, or null; where one is; the last thing that happened; and how deep one stands in water, or nothing.</summary>
    public event Action<string?, string, string, string>? Walked;

    /// <summary>Storey, cut and so on; the camera is filled in here.</summary>
    public View Look { get; private set; } = new(1, 1, default, default);
    public bool Walking => Look.Look == Rendering.Look.Inside;

    public Viewport()
    {
        Focusable = true;
        _clock = new(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) => Tick());
        _clock.Stop();
    }

    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);
    public void Change(Func<View, View> change) { Look = change(Look); RequestNextFrameRendering(); }

    public void Show(Facility f)
    {
        _facility = f;
        Look = Look with { Storey = Math.Clamp(Look.Storey, 1, f.Plan.Lowest) };
        Restart();
        Frame();
    }

    public void Choose(Look look)
    {
        Look = Look with { Look = look };
        _keys.Clear();
        if (Walking) { _before = DateTime.UtcNow; _clock.Start(); } else { _clock.Stop(); Frame(); }
        RequestNextFrameRendering();
    }

    /// <summary>Back to the door of the lift house or out of the boat, with everything as somebody finds it.</summary>
    public void Restart()
    {
        if (_facility is null) return;
        _visit = new Visit(_facility);
        int into = _facility.Plan.Sea is null ? _facility.Plan.Buildings[0].Door.Facing + 2 & 3 : Sea.Arrival(_facility.Plan).Facing;
        (_heading, _tilt) = (HeadingOf(Compass.Vector(into)), 0);
        RequestNextFrameRendering();
    }

    /// <summary>Straight into a room, with the generator running, so that there is something to see.</summary>
    public void StandIn(Room room)
    {
        if (_facility is null) return;
        Restart();
        _visit!.SetPower(true);
        // In a ladder shaft one wants to climb, so W takes hold of the ladder.
        if (_facility.Plan.Climbs.FirstOrDefault(c => !c.Lift && room.Kind == RoomKind.Shaft && room.Holds(new Vector2(c.Bottom.X, c.Bottom.Z))) is { } ladder)
        {
            var facing = Compass.Vector(ladder.Facing);
            _visit.Put(ladder.Bottom - facing * 0.9f + Vector3.UnitY * 0.03f);
            (_heading, _tilt) = (HeadingOf(facing), 0.2f);
            return;
        }
        var stand = View.Stand(_facility, room, 100, 100, _visit);
        if (_facility.Map.Nearest(stand.Eye - Vector3.UnitY * 1.6f) is { } spot) _visit.Put(_facility.Map.Point(spot) + Vector3.UnitY * 0.03f);
        var way = Vector3.Normalize(stand.Target - stand.Eye);
        (_heading, _tilt) = (HeadingOf(way), MathF.Asin(way.Y));
    }

    public void SetPower(bool on) { _visit?.SetPower(on); RequestNextFrameRendering(); }
    public bool Power => _visit?.Power == true;

    private static float HeadingOf(Vector3 way) => MathF.Atan2(way.X, -way.Z);
    private Vector3 Way => new(MathF.Sin(_yaw) * MathF.Cos(_pitch), MathF.Sin(_pitch), MathF.Cos(_yaw) * MathF.Cos(_pitch));

    /// <summary>The usual view of what is chosen.</summary>
    public void Frame(float? yaw = null, float? pitch = null)
    {
        if (_facility is null || Walking) { RequestNextFrameRendering(); return; }
        (_yaw, _pitch) = (yaw ?? Look.Look switch { Rendering.Look.Outside => 0.8f, Rendering.Look.Storeys => 0.15f, _ => 0.5f }, pitch ?? Look.Look switch { Rendering.Look.Outside => 0.3f, Rendering.Look.Storeys => 1.05f, _ => 0.95f });
        var view = View.Of(_facility, Look.Look, (int)Math.Max(Bounds.Width, 100), (int)Math.Max(Bounds.Height, 100), _yaw, _pitch, Look.Storey, 1.08f);
        (_target, _distance) = (view.Target, Vector3.Distance(view.Eye, view.Target));
        RequestNextFrameRendering();
    }

    // ---------------------------------------------------------------- drawing

    protected override void OnOpenGlInit(GlInterface gl)
    {
        try { _renderer = new FacilityRenderer(gl.GetProcAddress, GlVersion.Type == GlProfileType.OpenGLES); }
        catch (Exception e) { Report(e); }
    }

    protected override void OnOpenGlDeinit(GlInterface gl) { _renderer?.Dispose(); _renderer = null; }

    protected override void OnOpenGlRender(GlInterface gl, int framebuffer)
    {
        if (_renderer is null || _facility is null) return;
        double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var view = Look with { Width = Math.Max(1, (int)(Bounds.Width * scaling)), Height = Math.Max(1, (int)(Bounds.Height * scaling)), Framebuffer = (uint)framebuffer };
        if (Walking && _visit is { } visit)
        {
            var eye = visit.Feet + Vector3.UnitY * _eyes;
            view = view with { Eye = eye, Target = eye + new Vector3(MathF.Sin(_heading) * MathF.Cos(_tilt), MathF.Sin(_tilt), -MathF.Cos(_heading) * MathF.Cos(_tilt)), Angle = 1.2f, Visit = visit };
        }
        else
        {
            var eye = _target + Way * _distance;
            // Nothing is to be seen from below the sea bed.
            if (Look.Look == Rendering.Look.Outside && _facility.Plan.Sea is not null) eye.Y = MathF.Max(eye.Y, 0.8f);
            view = view with { Eye = eye, Target = _target, Angle = 0.6f };
        }
        try
        {
            _renderer.Show(_facility);
            var stats = _renderer.Render(view);
            Dispatcher.UIThread.Post(() => Drawn?.Invoke(stats));
        }
        catch (Exception e) { Report(e); _renderer = null; }
    }

    private void Report(Exception e) => Dispatcher.UIThread.Post(() => Failed?.Invoke("The picture cannot be drawn: " + e.Message));

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        // The first real size comes after the first place.
        if (e.PreviousSize.Width < 1 || e.PreviousSize.Height < 1) Frame(); else RequestNextFrameRendering();
    }

    // ---------------------------------------------------------------- walking

    private static bool Walks(Key k) => k is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right or Key.LeftShift or Key.C or Key.E or Key.Q;

    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); Press(e); }
    protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); Release(e); }
    public void Release(KeyEventArgs e) => _keys.Remove(e.Key);

    public void Press(KeyEventArgs e)
    {
        if (!Walking || !Walks(e.Key) || e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        e.Handled = true;
        if (!_keys.Add(e.Key)) return;
        if (e.Key == Key.E) _visit?.Use();
        if (e.Key == Key.Q) _visit?.UseUp();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e) { base.OnLostFocus(e); _keys.Clear(); }

    private static string Wet(Visit v) => v.Depth(v.Room, v.Feet.Y) is > 0.05f and var deep ? $"{deep:0.0} m of water" : "";

    private void Tick()
    {
        var now = DateTime.UtcNow;
        float time = MathF.Min((float)(now - _before).TotalSeconds, 0.05f);
        _before = now;
        if (_visit is not { } visit || !Walking || !IsEffectivelyVisible) return;
        float Pressed(Key a, Key b) => _keys.Contains(a) || _keys.Contains(b) ? 1 : 0;
        float ahead = Pressed(Key.W, Key.Up) - Pressed(Key.S, Key.Down), side = Pressed(Key.D, Key.D) - Pressed(Key.A, Key.A);
        _heading += (Pressed(Key.Right, Key.Right) - Pressed(Key.Left, Key.Left)) * time * 1.9f;
        var (s, c) = MathF.SinCos(_heading);
        var way = new Vector2(s, -c) * ahead + new Vector2(c, s) * side;
        float up = visit.OnLadder ? ahead : 0;
        // In the sea one swims where one looks.
        if (visit.Swims) (way, up) = (new Vector2(s, -c) * (ahead * MathF.Cos(_tilt)) + new Vector2(c, s) * side, ahead * MathF.Sin(_tilt) + Pressed(Key.Q, Key.Q) - Pressed(Key.C, Key.C));
        visit.Step(new Wish(way, up, _keys.Contains(Key.LeftShift), _keys.Contains(Key.C)), time);
        _eyes += (visit.Height - Eyes - _eyes) * MathF.Min(1, time * 10);
        Walked?.Invoke(visit.OfferUp() is { } ride ? $"{visit.Offer()} · Q: {ride}" : visit.Offer(), visit.Room is { } r ? PlanDrawing.Words(r.Id) : visit.Swims ? "in the sea" : "outside", visit.Said, Wet(visit));
        RequestNextFrameRendering();
    }

    // ---------------------------------------------------------------- mouse

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        _last = e.GetPosition(this);
        e.Pointer.Capture(this);
        if (e.ClickCount == 2 && !Walking) Frame();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetCurrentPoint(this);
        var delta = p.Position - _last;
        _last = p.Position;
        bool left = p.Properties.IsLeftButtonPressed, right = p.Properties.IsRightButtonPressed || p.Properties.IsMiddleButtonPressed;
        if (!left && !right) return;
        if (Walking)
        {
            _heading += (float)delta.X * 0.005f;
            _tilt = Math.Clamp(_tilt - (float)delta.Y * 0.005f, -1.4f, 1.4f);
        }
        else if (left)
        {
            _yaw -= (float)delta.X * 0.008f;
            _pitch = Math.Clamp(_pitch + (float)delta.Y * 0.008f, 0.03f, 1.55f);
        }
        else
        {
            float scale = _distance * 2 * MathF.Tan(0.3f) / MathF.Max((float)Bounds.Height, 1);
            Vector3 across = new(MathF.Cos(_yaw), 0, -MathF.Sin(_yaw)), up = Vector3.Cross(Way, across);
            _target += (across * (float)-delta.X + up * (float)delta.Y) * scale;
        }
        RequestNextFrameRendering();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => e.Pointer.Capture(null);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (Walking) return;
        _distance = Math.Clamp(_distance * MathF.Pow(0.88f, (float)e.Delta.Y), 2, 2000);
        e.Handled = true;
        RequestNextFrameRendering();
    }
}
