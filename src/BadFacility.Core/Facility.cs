using System.Numerics;

namespace BadFacility.Core;

/// <summary>One finished place: the plan, everything built from it, the walking map and the proof.</summary>
public sealed class Facility
{
    public Recipe Recipe { get; }
    public Plan Plan { get; }
    public List<Part> Parts { get; }
    /// <summary>The concrete around a sunken station. Null for one in the ground.</summary>
    public Hull? Hull { get; }
    public WalkMap Map { get; }
    /// <summary>The proof on the plan, and then again on the finished collision mesh.</summary>
    public List<Check> Checks { get; }
    public bool Passed => Checks.All(c => c.Passed);

    private Facility(Plan plan)
    {
        (Recipe, Plan) = (plan.Recipe, plan);
        Hull = plan.Sea is null ? null : new Hull(plan);
        Parts = Builder.Build(plan, Hull);
        Map = new WalkMap(this);
        Checks = plan.Sea is null ? [.. plan.Checks, .. WalkProof.Run(this)] : [.. plan.Checks, .. SunkenWalkProof.Run(this), .. HullProof.Run(this)];
    }

    /// <summary>The same recipe always gives the same place. Throws if no layout can be found.</summary>
    public static Facility Generate(Recipe recipe) => new(recipe.Sunken ? SunkenPlanner.Make(recipe) : Planner.Make(recipe));
    /// <summary>Builds a plan that somebody has already looked at.</summary>
    public static Facility From(Plan plan) => new(plan);

    public Part Part(string name) => Parts.First(p => p.Name == name);
    public IEnumerable<Lamp> Lamps => Parts.Where(p => p.Lamp is not null).Select(p => p.Lamp!);

    /// <summary>Boxes where props will stand, because a game puts something solid there.</summary>
    public static void AddPlaces(Plan plan, Soup soup)
    {
        var s = new Solid();
        foreach (var p in plan.Places) s.Box(p.Foot, p.At.Y, p.At.Y + p.Size.Y);
        soup.Add(s);
    }

    /// <summary>
    /// Flat ground around the buildings, without the squares that a game may have to leave out. The holes are as large as they may get, so
    /// a building that covers too little shows up here.
    /// </summary>
    public static Solid GroundOf(Plan plan, float reach = 12)
    {
        var s = new Solid();
        var all = plan.Buildings.Select(b => b.Outer).Append(plan.Signs[0].Foot).ToList();
        var edge = new Area(all.Min(a => a.X0), all.Min(a => a.Z0), all.Max(a => a.X1), all.Max(a => a.Z1)).Grow(reach);
        var holes = plan.Ground.Holes.Select(h => h.Outline.Grow(h.Slack)).ToList();
        var xs = holes.SelectMany(h => new[] { h.X0, h.X1 }).Append(edge.X0).Append(edge.X1).Order().ToList();
        var zs = holes.SelectMany(h => new[] { h.Z0, h.Z1 }).Append(edge.Z0).Append(edge.Z1).Order().ToList();
        for (int i = 1; i < xs.Count; i++) for (int j = 1; j < zs.Count; j++)
        {
            Vector2 m = new((xs[i - 1] + xs[i]) / 2, (zs[j - 1] + zs[j]) / 2);
            if (holes.Any(h => h.Holds(m)) || xs[i] - xs[i - 1] < 1e-4f || zs[j] - zs[j - 1] < 1e-4f) continue;
            s.Quad(new(xs[i - 1], 0, zs[j - 1]), new(xs[i], 0, zs[j - 1]), new(xs[i], 0, zs[j]), new(xs[i - 1], 0, zs[j]), Vector3.UnitY);
        }
        return s;
    }
}
