using BadFacility.Core;

namespace BadFacility.App;

/// <summary>The document: current recipe, undo history and the finished place. Knows nothing about controls. Its shape comes from BadCaves.</summary>
public sealed class EditorSession
{
    private readonly Stack<Recipe> _undo = new(), _redo = new();
    private string? _lastEdit;
    private DateTime _lastEditTime;
    private bool _busy, _dirty;

    public Recipe Recipe { get; private set; } = new() { Seed = 3 };
    /// <summary>The recipe as last saved or opened.</summary>
    public Recipe Saved { get; private set; }
    public Facility? Facility { get; private set; }
    public bool Busy => _busy;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool Unsaved => Recipe != Saved;

    // The same object, because recipes hold lists, and equal lists are not the same list.
    public EditorSession() => Saved = Recipe;

    public event Action? RecipeChanged;
    public event Action? FacilityChanged;
    /// <summary>Building has begun.</summary>
    public event Action? Started;
    public event Action<Exception>? Failed;

    /// <summary>Applies one edit. Quick repeats of the same edit (dragging a slider) become one undo step.</summary>
    public void Edit(string key, Func<Recipe, Recipe> change)
    {
        var next = change(Recipe);
        if (next == Recipe) return;
        try { next.Check(); } catch (ArgumentException e) { Failed?.Invoke(e); RecipeChanged?.Invoke(); return; }
        var now = DateTime.UtcNow;
        if (key != _lastEdit || now - _lastEditTime > TimeSpan.FromSeconds(1)) _undo.Push(Recipe);
        (_lastEdit, _lastEditTime) = (key, now);
        _redo.Clear();
        Set(next);
    }

    public void Open(Recipe recipe)
    {
        Saved = recipe;
        _lastEdit = null;
        Edit("open", _ => recipe);
        RecipeChanged?.Invoke();
    }

    public void MarkSaved() { Saved = Recipe; RecipeChanged?.Invoke(); }
    public void Shuffle() { _lastEdit = null; Edit("shuffle", r => r with { Seed = (ulong)Random.Shared.Next(1, 1_000_000) }); }
    public void Undo() => Step(_undo, _redo);
    public void Redo() => Step(_redo, _undo);
    public void Start() => Set(Recipe);

    private void Step(Stack<Recipe> from, Stack<Recipe> to)
    {
        if (!from.TryPop(out var recipe)) return;
        to.Push(Recipe);
        _lastEdit = null;
        Set(recipe);
    }

    private void Set(Recipe recipe)
    {
        bool visible = Facility is null || recipe with { Name = "" } != Recipe with { Name = "" };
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
                catch (Exception e) { _busy = false; Failed?.Invoke(e); }
                _busy = _dirty;
            }
        }
        finally { _busy = false; }
    }
}
