using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using BadFacility.Core;
using BadFacility.Rendering;
using Look = BadFacility.Rendering.Look;

namespace BadFacility.App;

public sealed partial class MainWindow : Window
{
    private static readonly FilePickerFileType RecipeType = new("BadFacility recipe") { Patterns = ["*.recipe.json", "*.json"] };
    private readonly EditorSession _session = new();
    private readonly Dictionary<string, TextBlock> _facts = [];
    private readonly List<Action> _refresh = [];
    /// <summary>Settings that mean something only for one of the two kinds of station: true for the sunken one.</summary>
    private readonly List<(Avalonia.Controls.Control Row, bool Sunken)> _only = [];
    /// <summary>Waits until a slider rests, because each station takes a second or more.</summary>
    private readonly DispatcherTimer _rest = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Action? _resting;
    private bool _updating;
    /// <summary>To be said as soon as the station that is being built stands.</summary>
    private string _note = "";
    private DateTime _saidAt;
    /// <summary>For tests: with BADFACILITY_QUIET set to the number of a view, 0 to 4, the window opens on it and never takes the focus. A room may follow, as in "4 ladder_hut".</summary>
    private static readonly int? QuietView = int.TryParse(Environment.GetEnvironmentVariable("BADFACILITY_QUIET")?.Split(' ')[0], out int view) ? Math.Clamp(view, 0, 4) : null;
    private static bool Quiet => QuietView is not null;

    /// <summary>The keys go to the picture. In a quiet test window they arrive there without the focus.</summary>
    private void Take() { if (!Quiet) View.Focus(); }

    public MainWindow() : this(null) { }

    public MainWindow(string? file)
    {
        InitializeComponent();
        if (Quiet)
        {
            (ShowActivated, Focusable) = (false, false);
            KeyDown += (_, e) => View.Press(e);
            KeyUp += (_, e) => View.Release(e);
        }
        _rest.Tick += (_, _) => { _rest.Stop(); _resting?.Invoke(); };
        AddSlider("Walk to the prize", "m", 0, Recipe.LongestPrizeWalk, 5, r => r.PrizeWalk, (r, v) => r with { PrizeWalk = v }, "At least so far on foot from the generator. Up to 40 m on the first floor, then 90, 120 and 150 m", false);
        AddSlider("Depth of the first floor", "m", 12, 15, 0.5, r => r.FloorDepth, (r, v) => r with { FloorDepth = v }, "From the ground to the first floor", false);
        AddSlider("Odd angles", "", 0, 1, 0.05, r => r.Angles, (r, v) => r with { Angles = v }, "How often rooms become octagons and corridors run diagonally", false);
        AddSlider("Under water", "", 0, 0.6, 0.05, r => r.Water, (r, v) => r with { Water = v }, "How many of the buildings have water in them when one arrives", true);
        AddSlider("Ways round", "", 0, 1, 0.05, r => r.Loops, (r, v) => r with { Loops = v }, "How likely corridors are beyond the ones that every station needs");
        AddSlider("Damage", "", 0, 1, 0.05, r => r.Damage, (r, v) => r with { Damage = v }, "Broken lamps, dirt and rubble");
        foreach (string fact in new[] { "Rooms", "Floor area", "Doors", "Places for props", "Lamps that burn", "Walk through it", "Triangles", "Drawn now" }) AddFact(fact);

        NameBox.TextChanged += (_, _) => { if (!_updating) _session.Edit("name", r => r with { Name = NameBox.Text ?? "" }); };
        SeedBox.ValueChanged += (_, e) => { if (!_updating && e.NewValue is { } v) Later(() => _session.Edit("seed", r => r with { Seed = (ulong)v })); };
        DepthList.ItemsSource = Enumerable.Range(1, Recipe.MostDepth).ToList();
        _only.AddRange([(SeaPanel, true), (GroundPanel, false), (LocksPanel, false)]);
        SiteList.SelectionChanged += (_, _) => { if (!_updating && SiteList.SelectedIndex >= 0) _session.ChooseSite(Recipe.Sites[SiteList.SelectedIndex]); };
        DockList.SelectionChanged += (_, _) => { if (!_updating && DockList.SelectedIndex >= 0) _session.Edit("dock", r => r with { Dock = Recipe.Docks[DockList.SelectedIndex] }); };
        foreach (var box in new[] { BoatWidth, BoatLength, BoatHeight })
            box.ValueChanged += (_, _) => { if (!_updating && BoatWidth.Value is { } w && BoatLength.Value is { } l && BoatHeight.Value is { } h) Later(() => _session.Edit("boat", r => r with { Boat = new((float)w, (float)l, (float)h) })); };
        SizeList.SelectionChanged += (_, _) => { if (!_updating && SizeList.SelectedIndex >= 0) _session.Edit("size", r => r with { Size = Recipe.Sizes[SizeList.SelectedIndex] }); };
        AtriumList.SelectionChanged += (_, _) => { if (!_updating && AtriumList.SelectedIndex >= 0) _session.Edit("atrium", r => r with { Atrium = Recipe.Atriums[AtriumList.SelectedIndex] }); };
        PrizeList.SelectionChanged += (_, _) => { if (!_updating && PrizeList.SelectedIndex >= 0) _session.Edit("prize", r => r with { PrizeFloor = Recipe.PrizeFloors[PrizeList.SelectedIndex] }); };
        DepthList.SelectionChanged += (_, _) => { if (!_updating && DepthList.SelectedIndex >= 0) _session.Edit("depth", r => r with { Depth = DepthList.SelectedIndex + 1 }); };
        PurposeBox.ItemsSource = Purpose.All.Select(p => PlanDrawing.Words(p.Id)).ToList();
        StyleBox.ItemsSource = Core.Style.All.Select(PlanDrawing.Words).ToList();
        ConditionBox.ItemsSource = Recipe.Conditions.Select(PlanDrawing.Words).ToList();
        PurposeBox.SelectionChanged += (_, _) => { if (!_updating && PurposeBox.SelectedIndex >= 0) _session.Edit("purpose", r => r with { Purpose = Purpose.All[PurposeBox.SelectedIndex].Id }); };
        StyleBox.SelectionChanged += (_, _) => { if (!_updating && StyleBox.SelectedIndex >= 0) _session.Edit("style", r => r with { Style = Core.Style.All[StyleBox.SelectedIndex] }); };
        ConditionBox.SelectionChanged += (_, _) => { if (!_updating && ConditionBox.SelectedIndex >= 0) _session.Edit("condition", r => r with { Condition = Recipe.Conditions[ConditionBox.SelectedIndex] }); };
        OwnerBox.LostFocus += (_, _) => _session.Edit("owner", r => r with { OwnerText = OwnerBox.Text ?? "" });
        ColorBox.LostFocus += (_, _) => _session.Edit("color", r => r with { OwnerColor = ColorBox.Text ?? "" });
        ShuffleButton.Click += (_, _) => _session.Shuffle();
        UndoButton.Click += (_, _) => _session.Undo();
        RedoButton.Click += (_, _) => _session.Redo();
        OpenButton.Click += (_, _) => Try(Open);
        SaveButton.Click += (_, _) => Try(Save);
        ExportButton.Click += (_, _) => Try(Export);

        LookList.SelectionChanged += (_, _) => Choose(LookList.SelectedIndex);
        StoreyList.SelectionChanged += (_, _) => { if (!_updating && StoreyList.SelectedIndex >= 0) { View.Change(v => v with { Storey = StoreyList.SelectedIndex + 1 }); View.Frame(); } };
        CutSlider.ValueChanged += (_, e) => { CutText.Text = $"{e.NewValue:0.0} m"; View.Change(v => v with { Cut = (float)e.NewValue }); };
        CutText.Text = $"{CutSlider.Value:0.0} m";
        ResetButton.Click += (_, _) => { if (LookList.SelectedIndex == 0) Plan.Frame(); else View.Frame(); };
        TopButton.Click += (_, _) => View.Frame(0, 1.55f);
        RestartButton.Click += (_, _) => { View.Restart(); Take(); };
        PowerBox.IsCheckedChanged += (_, _) => { if (!_updating) { View.SetPower(PowerBox.IsChecked == true); Take(); } };
        ModeList.SelectionChanged += (_, _) => View.Change(v => v with { Mode = (ViewMode)Math.Max(0, ModeList.SelectedIndex) });
        ShowProps.IsCheckedChanged += (_, _) => View.Change(v => v with { StandIns = ShowProps.IsChecked == true });
        ShowCollision.IsCheckedChanged += (_, _) => View.Change(v => v with { Collision = ShowCollision.IsChecked == true });
        Plan.RoomChosen += Stand;
        Plan.RoomPicked += _ => ShowRoom();
        LockButton.Click += (_, _) => ToggleLock();
        StandButton.Click += (_, _) => { if (Plan.Picked is { } room) Stand(room); };
        UnlockAllButton.Click += (_, _) => _session.UnlockAll();
        View.Drawn += s => _facts["Drawn now"].Text = $"{s.Triangles:N0} in {s.Parts} of {s.AllParts} parts";
        View.Failed += Status;
        View.Walked += ShowWalk;

        _session.RecipeChanged += ShowRecipe;
        _session.FacilityChanged += ShowFacility;
        _session.Dropped += rooms => _note = $"No longer locked, because this station has no such room: {string.Join("; ", rooms.Select(NameOf))}.";
        _session.Started += () => { BusyBox.IsVisible = true; Status(""); };
        _session.Failed += e => { BusyBox.IsVisible = _session.Busy; Status(e.Message); ShowRoom(); };
        AddHandler(KeyDownEvent, Shortcut, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        LookList.SelectedIndex = QuietView ?? 1;
        _session.Start();
        if (file is not null) Try(() => { OpenFile(file); return Task.CompletedTask; });
    }

    private void Later(Action what) { _resting = what; _rest.Stop(); _rest.Start(); }

    /// <summary>0 is the plan; the others are the looks of the renderer in the same order.</summary>
    private void Choose(int tab)
    {
        if (tab < 0) return;
        bool plan = tab == 0, walk = tab == 4;
        Plan.IsVisible = plan;
        View.IsVisible = !plan;
        ShowRoom();
        if (!plan) View.Choose((Look)(tab - 1));
        CutPanel.IsVisible = tab is 1 or 2;
        StoreyList.IsEnabled = tab == 1;
        TopButton.IsVisible = tab is 1 or 2 or 3;
        ResetButton.IsVisible = !walk;
        RestartButton.IsVisible = PowerBox.IsVisible = PlaceText.IsVisible = walk;
        if (!walk) OfferBox.IsVisible = SaidBox.IsVisible = false;
        ShowHint();
        if (!plan) Take();
    }

    private void ShowHint()
    {
        bool plan = LookList.SelectedIndex == 0, walk = LookList.SelectedIndex == 4;
        HintText.Text = plan ? (_session.Recipe.Sunken ? "Click a room to see what it is" : "Click a room to lock it") + " · double-click to stand in it · drag to move · wheel to zoom"
            : walk ? $"W A S D to walk · drag to look · E to use {(_session.Recipe.Sunken ? "" : "· Q to ride up ")}· Shift to run · C to crouch · on a ladder W and S climb"
            : "Drag to turn · right-drag to move · wheel to zoom · double-click to reset";
    }

    private void ShowWalk(string? offer, string place, string said, string wet)
    {
        OfferBox.IsVisible = offer is not null;
        OfferText.Text = offer is null ? "" : "E: " + offer;
        PlaceText.Text = wet == "" ? place : $"{place} · {wet}";
        if (said != SaidText.Text) (SaidText.Text, _saidAt) = (said, DateTime.UtcNow);
        SaidBox.IsVisible = said != "" && DateTime.UtcNow - _saidAt < TimeSpan.FromSeconds(9);
        _updating = true;
        PowerBox.IsChecked = View.Power;
        _updating = false;
    }

    private void AddSlider(string label, string unit, double min, double max, double step, Func<Recipe, float> get, Func<Recipe, float, Recipe> set, string about, bool? sunken = null)
    {
        var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var slider = new Slider { Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true };
        AutomationProperties.SetName(slider, label);
        ToolTip.SetTip(slider, about);
        var title = new Grid { Children = { new TextBlock { Text = label, Margin = new Thickness(0, 14, 0, 0) }, value } };
        if (sunken is { } only) { _only.Add((title, only)); _only.Add((slider, only)); }
        Sliders.Children.Add(title);
        Sliders.Children.Add(slider);
        string Text(double v) => unit == "m" ? $"{v:0.0} m" : $"{v * 100:0} %";
        slider.ValueChanged += (_, e) =>
        {
            value.Text = Text(e.NewValue);
            if (!_updating) Later(() => _session.Edit(label, r => set(r, (float)Math.Round(e.NewValue, 3))));
        };
        _refresh.Add(() => { slider.Value = get(_session.Recipe); value.Text = Text(slider.Value); });
    }

    private void AddFact(string name)
    {
        int row = _facts.Count;
        Facts.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var label = new TextBlock { Text = name, Classes = { "muted" }, Margin = new Thickness(0, 1, 10, 1) };
        var value = new TextBlock { TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap };
        Grid.SetRow(label, row); Grid.SetRow(value, row); Grid.SetColumn(value, 1);
        Facts.Children.Add(label); Facts.Children.Add(value);
        _facts[name] = value;
    }

    private void ShowRecipe()
    {
        _updating = true;
        var r = _session.Recipe;
        if (NameBox.Text != r.Name) NameBox.Text = r.Name;
        SeedBox.Value = r.Seed;
        bool sunken = r.Sunken;
        SiteList.SelectedIndex = Array.IndexOf(Recipe.Sites, r.Site);
        DockList.SelectedIndex = Array.IndexOf(Recipe.Docks, r.Dock);
        (BoatWidth.Value, BoatLength.Value, BoatHeight.Value) = ((decimal)r.Boat.Width, (decimal)r.Boat.Length, (decimal)r.Boat.Height);
        foreach (var (row, only) in _only) row.IsVisible = only == sunken;
        OutsideItem.IsEnabled = !sunken;
        ShowHint();
        if (sunken && LookList.SelectedIndex == 3) LookList.SelectedIndex = 1;
        DepthTitle.Text = sunken ? "Floors" : "Storeys below ground";
        DepthAbout.Text = sunken ? "Each building has one floor or more. The passages between them lie on the floor of the dock." : "Below the first lie big staircases, open halls, racks and one round hall. Large and deep stations take much longer to plan.";
        int most = sunken ? Recipe.MostSunkenDepth : Recipe.MostDepth;
        if (DepthList.ItemCount != most) DepthList.ItemsSource = Enumerable.Range(1, most).ToList();
        SizeList.SelectedIndex = Array.IndexOf(Recipe.Sizes, r.Size);
        AtriumList.SelectedIndex = Array.IndexOf(Recipe.Atriums, r.Atrium);
        // It needs two storeys.
        AtriumList.IsEnabled = r.Depth > 1;
        PrizeList.SelectedIndex = Array.IndexOf(Recipe.PrizeFloors, r.PrizeFloor);
        PrizeList.IsEnabled = r.Depth > 1;
        DepthList.SelectedIndex = r.Depth - 1;
        PurposeBox.SelectedIndex = Array.FindIndex(Purpose.All, p => p.Id == r.Purpose);
        PurposeText.Text = Purpose.Get(r.Purpose).About + ".";
        StyleBox.SelectedIndex = Array.IndexOf(Core.Style.All, r.Style);
        ConditionBox.SelectedIndex = Array.IndexOf(Recipe.Conditions, r.Condition);
        OwnerBox.Text = r.OwnerText;
        ColorBox.Text = r.OwnerColor;
        foreach (var refresh in _refresh) refresh();
        ShowLocks();
        UndoButton.IsEnabled = _session.CanUndo;
        RedoButton.IsEnabled = _session.CanRedo;
        Title = $"{(_session.Unsaved ? "● " : "")}{r.FileName} · BadFacility";
        _updating = false;
    }

    private void Stand(Room room) { View.StandIn(room); LookList.SelectedIndex = 4; }

    /// <summary>From barracks_2_b to "Barracks B, floor 2".</summary>
    private static string NameOf(string id)
    {
        var parts = id.Split('_').ToList();
        string letter = "", floor = "";
        if (parts[^1].Length == 1 && char.IsAsciiLetterLower(parts[^1][0])) { letter = " " + parts[^1].ToUpperInvariant(); parts.RemoveAt(parts.Count - 1); }
        if (int.TryParse(parts[^1], out int number)) { floor = $", floor {number}"; parts.RemoveAt(parts.Count - 1); }
        return PlanDrawing.Words(string.Join('_', parts)) + letter + floor;
    }

    private bool CanLock(Room room) => !_session.Recipe.Sunken && Purpose.Get(_session.Recipe.Purpose).Lockable(_session.Recipe).Any(r => r.Id == room.Id);

    private void ToggleLock() { if (Plan.IsVisible && Plan.Picked is { } room && CanLock(room)) _session.ToggleLock(room.Id); }

    /// <summary>The list on the left and the padlocks on the plan.</summary>
    private void ShowLocks()
    {
        var recipe = _session.Recipe;
        string[] locked = [.. recipe.Locks.Select(l => l.Room).Where(recipe.Keeps)];
        LocksText.Text = locked.Length == 0 ? "None. Click a room on the floor plan and lock it, then shuffle the rest." : "They stay when you shuffle. Corridors and doors between them stay too.";
        UnlockAllButton.IsVisible = locked.Length > 1;
        LockList.Children.Clear();
        foreach (string id in locked)
        {
            var button = new Button { Content = NameOf(id) + "  ✕", FontSize = 12, Padding = new Thickness(7, 3), Margin = new Thickness(0, 0, 5, 5) };
            ToolTip.SetTip(button, "Unlock");
            AutomationProperties.SetName(button, "Unlock " + NameOf(id));
            button.Click += (_, _) => _session.ToggleLock(id);
            LockList.Children.Add(button);
        }
        Plan.ShowLocks(recipe.Keeps);
        ShowRoom();
    }

    /// <summary>The box about the room that was clicked on the floor plan.</summary>
    private void ShowRoom()
    {
        var room = Plan.Picked;
        RoomBox.IsVisible = Plan.IsVisible && room is not null;
        if (room is null) return;
        bool can = CanLock(room), locked = _session.Recipe.Keeps(room.Id);
        RoomText.Text = NameOf(room.Id);
        RoomAbout.Text = room is { } at && _session.Facility?.Plan.Sea is { } sea && sea.Sections.FirstOrDefault(s => s.Rooms.Contains(at)) is { } section
            ? $"{room.Size:0} m², {room.Height:0.#} m high. {(section.DepthIn(room) is > 0 and var deep ? $"{deep:0.0} m of water, until the pump of {NameOf(section.Id).ToLowerInvariant()} has run." : "Dry.")}"
            : !can ? "Shafts, stairs, corridors and buildings cannot be locked: they join the rooms, so they change with them. A corridor stays by itself when all its rooms are locked."
            : room.Job == "control_room" && !locked ? "Locks the generator hall too, because the window looks into it."
            : room.Job == "generator_hall" && _session.Recipe.Keeps("control_room") ? "Unlocks the control room too, because its window looks in here."
            : $"{room.Size:0} m², {room.Height:0.#} m high";
        LockButton.IsVisible = can;
        LockButton.IsEnabled = _session.UpToDate;
        LockButton.Content = locked ? "Unlock" : "Lock";
    }

    private void ShowFacility()
    {
        var f = _session.Facility!;
        BusyBox.IsVisible = false;
        _updating = true;
        int storey = Math.Clamp(StoreyList.SelectedIndex, 0, f.Plan.Lowest - 1);
        StoreyList.ItemsSource = Enumerable.Range(1, f.Plan.Lowest).Select(i => i.ToString()).ToList();
        StoreyList.SelectedIndex = storey;
        _updating = false;
        View.Change(v => v with { Storey = storey + 1 });
        View.Show(f);
        Plan.Show(f);
        if (Environment.GetEnvironmentVariable("BADFACILITY_QUIET")?.Split(' ') is [_, var name]) { if (Plan.IsVisible) Plan.Pick(f.Plan.Room(name)); else View.StandIn(f.Plan.Room(name)); }
        var rooms = f.Plan.Rooms.Where(r => r.Level > 0 && r.Kind != RoomKind.Shaft).ToList();
        _facts["Rooms"].Text = $"{rooms.Count(r => r.Kind == RoomKind.Room)}, and {rooms.Count(r => r.Kind == RoomKind.Corridor)} corridors";
        _facts["Floor area"].Text = $"{rooms.Sum(r => r.Size):N0} m²";
        _facts["Doors"].Text = $"{f.Plan.Ways.Count(w => w.HasLeaves)}";
        _facts["Places for props"].Text = $"{f.Plan.Places.Count}";
        _facts["Lamps that burn"].Text = $"{f.Lamps.Count(l => l.State is "emergency" or "on")} now, {f.Lamps.Count(l => l.State != "broken")} with power";
        _facts["Walk through it"].Text = f.Checks.First(c => c.Id == "walked").Detail;
        _facts["Triangles"].Text = string.Join(" / ", Enumerable.Range(0, 3).Select(l => $"{f.Parts.Sum(p => p.Triangles(l)) / 1000f:0}k"));
        Proof.Children.Clear();
        foreach (var c in f.Checks)
        {
            var text = new TextBlock { Text = $"{(c.Passed ? "✓" : "✗")} {c.Rule}", TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(c.Passed ? "#9FC3A0" : "#F08A6A")) };
            ToolTip.SetTip(text, c.Detail);
            Proof.Children.Add(text);
        }
        ExportButton.IsEnabled = f.Passed;
        ShowRoom();
        Status(f.Passed ? _note : "This station fails its proof, so it cannot be exported. Try another seed.");
        _note = "";
    }

    private void Status(string text) => StatusText.Text = text;

    private async void Try(Func<Task> what)
    {
        try { await what(); }
        catch (Exception e) { Status(e.Message); }
    }

    private async Task Open()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { FileTypeFilter = [RecipeType] });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) OpenFile(path);
    }

    private void OpenFile(string path) => _session.Open(Recipe.FromJson(File.ReadAllText(path)));

    private async Task Save()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new() { SuggestedFileName = _session.Recipe.FileName + ".recipe.json", FileTypeChoices = [RecipeType] });
        if (file?.TryGetLocalPath() is not { } path) return;
        await File.WriteAllTextAsync(path, _session.Recipe.ToJson());
        _session.MarkSaved();
        Status("Saved " + path);
    }

    private async Task Export()
    {
        if (_session.Facility is not { } f || _session.Busy) return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Folder for the files" });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } folder) return;
        // The name and the locks may have changed since this station was built. They change nothing but the recipe that goes with it.
        if (f.Recipe != _session.Recipe) f = await Task.Run(() => Facility.Generate(_session.Recipe));
        Status("Writing…");
        var paths = await Task.Run(() => Exporter.Save(f, folder));
        Status($"{paths.Count} files, {paths.Sum(p => new FileInfo(p).Length) / 1048576f:0.0} MB, in {folder}");
    }

    private void Shortcut(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.L && e.KeyModifiers == KeyModifiers.None && Plan.IsVisible && FocusManager?.GetFocusedElement() is not TextBox) { ToggleLock(); e.Handled = true; return; }
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        switch (e.Key)
        {
            case Key.Z: _session.Undo(); break;
            case Key.Y: _session.Redo(); break;
            case Key.O: Try(Open); break;
            case Key.S: Try(Save); break;
            default: return;
        }
        e.Handled = true;
    }
}
