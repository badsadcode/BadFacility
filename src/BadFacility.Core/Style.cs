using System.Collections.Concurrent;
using System.Numerics;
using System.Text.Json;

namespace BadFacility.Core;

/// <summary>How a place looks, as data: Styles/*.json. The builder reads numbers and colours from here and has no style of its own.</summary>
public sealed record Style
{
    public sealed record WallShape(float SkirtingHeight, float SkirtingDepth, float Dado, float Stripe, float PanelWidth, float RibSpacing, float RibWidth, float RibDepth, float TopRail);
    public sealed record LampShape(float Spacing, float Length, string Color, float Candela, float Range, string EmergencyColor, float EmergencyCandela, float EmergencyRange);

    public string Name { get; init; } = "";
    public string About { get; init; } = "";
    public required WallShape Wall { get; init; }
    public required LampShape Lamps { get; init; }
    public required Dictionary<string, string> Colors { get; init; }
    public required Dictionary<string, string> Departments { get; init; }

    public Vector3 this[string color] => Geo.Linear(Colors[color]);

    /// <summary>The colour of a department. The entrance wears that of the owner.</summary>
    public string ColorOf(string department, Recipe r) => department == "entrance" ? r.OwnerColor.ToUpperInvariant() : Departments.GetValueOrDefault(department, "#808080");

    private static readonly ConcurrentDictionary<string, Style> Known = new();

    public static string[] All => [.. typeof(Style).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("styles/")).Select(n => n[7..^5]).Order(StringComparer.Ordinal)];

    public static Style Get(string name)
    {
        if (!All.Contains(name)) throw new ArgumentException($"There is no style '{name}'. There is: {string.Join(", ", All)}.");
        return Known.GetOrAdd(name, n =>
        {
            using var file = typeof(Style).Assembly.GetManifestResourceStream($"styles/{n}.json")!;
            return JsonSerializer.Deserialize<Style>(file, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!;
        });
    }
}
