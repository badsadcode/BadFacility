using BadFacility.Core;

namespace BadFacility.App;

/// <summary>The document: current recipe, undo history and the finished place. Knows nothing about controls. Its shape comes from BadCaves.</summary>
public sealed class EditorSession
{
    private readonly Stack<Recipe> _undo = new(), _redo = new();
    private string? _lastEdit;
    private DateTime _lastEditTime;
    private bool _busy, _dirty;
    /// <summary>How many more seeds a shuffle may try. With many locked rooms not every seed finds a station.</summary>
    private int _moreSeeds;

    public Recipe Recipe { get; private set; } = new() { Seed = 3 };
    /// <summary>The recipe as last saved or opened.</summary>
    public Recipe Saved { get; private set; }
    public Facility? Facility { get; private set; }
    public bool Busy => _busy;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool Unsaved => Recipe != Saved;
    /// <summary>Whether the station on the screen is the one of the recipe. While one is being built, or after none was found, it is not.</summary>
    public bool UpToDate => !_busy && Facility is not null && Facility.Recipe.SamePlace(Recipe);

    // The same object, because recipes hold lists, and equal lists are not the same list.
    public EditorSession() => Saved = Recipe;

    public event Action? RecipeChanged;
    public event Action? FacilityChanged;
    /// <summary>Building has begun.</summary>
    public event Action? Started;
    public event Action<Exception>? Failed;
    /// <summary>Rooms that cannot stay locked, because they do not exist with the new settings.</summary>
    public event Action<string[]>? Dropped;

    /// <summary>Applies one edit. Quick repeats of the same edit (dragging a slider) become one undo step.</summary>
    public void Edit(string key, Func<Recipe, Recipe> change)
    {
        var wanted = change(Recipe);
        if (wanted == Recipe) return;
        var next = wanted.After(Recipe);
        var kept = Recipe;
        if (!Apply(key, next)) return;
        string[] gone = [.. kept.Locks.Where(l => kept.Keeps(l.Room) && !next.Keeps(l.Room)).Select(l => l.Room)];
        if (gone.Length > 0 && !next.SamePlace(kept)) Dropped?.Invoke(gone);
    }

    private bool Apply(string key, Recipe next)
    {
        _moreSeeds = 0;
        try { next.Check(); } catch (ArgumentException e) { Failed?.Invoke(e); RecipeChanged?.Invoke(); return false; }
        var now = DateTime.UtcNow;
        if (key != _lastEdit || now - _lastEditTime > TimeSpan.FromSeconds(1)) _undo.Push(Recipe);
        (_lastEdit, _lastEditTime) = (key, now);
        _redo.Clear();
        Set(next);
        return true;
    }

    /// <summary>Locks a room, or unlocks it. The station on the screen stays as it is.</summary>
    public void ToggleLock(string id)
    {
        if (!UpToDate) return;
        _lastEdit = null;
        Edit("lock", r => r.Keeps(id) ? r.Unlock(id) : r.Lock(Facility!.Plan, id));
    }

    public void UnlockAll()
    {
        _lastEdit = null;
        Edit("lock", r => r.Locks.Aggregate(r, (now, l) => now.Unlock(l.Room)));
    }

    public void Open(Recipe recipe)
    {
        Saved = recipe;
        _lastEdit = null;
        if (recipe != Recipe) Apply("open", recipe);
        RecipeChanged?.Invoke();
    }

    public void MarkSaved() { Saved = Recipe; RecipeChanged?.Invoke(); }
    public void Shuffle()
    {
        _lastEdit = null;
        Edit("shuffle", r => r with { Seed = AnySeed() });
        _moreSeeds = 4;
    }
    private static ulong AnySeed() => (ulong)Random.Shared.Next(1, 1_000_000);
    public void Undo() => Step(_undo, _redo);
    public void Redo() => Step(_redo, _undo);
    public void Start() => Set(Recipe);

    private void Step(Stack<Recipe> from, Stack<Recipe> to)
    {
        if (!from.TryPop(out var recipe)) return;
        to.Push(Recipe);
        (_lastEdit, _moreSeeds) = (null, 0);
        Set(recipe);
    }

    /// <summary>
    /// The other kind of station. What the new one does not know goes back to its usual value, and the locks are gone, because their
    /// rooms are.
    /// </summary>
    public void ChooseSite(string site)
    {
        _lastEdit = null;
        var usual = new Recipe();
        Edit("site", r => r.Site == site ? r : site == "sunken"
            ? r with { Site = site, Depth = Math.Clamp(r.Size == "small" ? Math.Max(r.Depth, 2) : r.Depth, 1, Recipe.MostSunkenDepth), Locks = usual.Locks, Ways = usual.Ways, PrizeFloor = usual.PrizeFloor, PrizeWalk = usual.PrizeWalk, Atrium = usual.Atrium }
            : r with { Site = site });
    }

    private void Set(Recipe recipe)
    {
        bool visible = Facility is null || !recipe.SamePlace(Recipe);
        Recipe = recipe;
        RecipeChanged?.Invoke();
        if (visible) _ = Rebuild();
    }

    /// <summary>Builds off the UI thread. While one is being built, newer edits collapse into a single rerun.</summary>
    private async Task Rebuild()
    {
        _dirty = true;
        if (_busy) return;
        _busy = true;
        Started?.Invoke();
        try
        {
            while (_dirty)
            {
                _dirty = false;
                var recipe = Recipe;
                try
                {
                    var made = await Task.Run(() => Core.Facility.Generate(recipe));
                    // An older answer is of no use when a newer question waits.
                    if (_dirty) continue;
                    Facility = made;
                    _busy = false;
                    FacilityChanged?.Invoke();
                }
                catch (NoLayoutException) when (_moreSeeds > 0 && !_dirty)
                {
                    _moreSeeds--;
                    _dirty = true;
                    Recipe = Recipe with { Seed = AnySeed() };
                    RecipeChanged?.Invoke();
                }
                catch (Exception e) { _busy = false; Failed?.Invoke(e); }
                _busy = _dirty;
            }
        }
        finally { _busy = false; }
    }
}
