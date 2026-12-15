#nullable enable
using System;

namespace SilverpineMods.TerrainConstruction;

internal enum TerrainKind { Other, Ground, Overlay }

// Silverpine takes everything before the first space or '(' as the prefab
// ID. Use a view of that ID; Split/Substring here allocates on every preview.
internal static class TerrainSurface
{
    internal const string Tile = "prefab_tile_";
    internal const string Snowy = "terrainconstruction_snowy_";
    internal const string Overlay = Tile + "terrainconstruction_overlay_";
    private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;

    private static ReadOnlySpan<char> Suffix(string? name)
    {
        ReadOnlySpan<char> id = name.AsSpan();
        int end = id.IndexOfAny(' ', '(');
        if (end >= 0) id = id.Slice(0, end);
        if (id.StartsWith(Snowy.AsSpan(), IgnoreCase)) id = id.Slice(Snowy.Length);
        if (!id.StartsWith(Tile.AsSpan(), IgnoreCase)) return default;
        if (id.StartsWith(Overlay.AsSpan(), IgnoreCase)) return id.Slice(Overlay.Length);
        if (!id.StartsWith(TerrainInteriors.PrefabPrefix.AsSpan(), IgnoreCase)) return id.Slice(Tile.Length);
        id = id.Slice(TerrainInteriors.PrefabPrefix.Length);
        return id.StartsWith("snowy_".AsSpan(), IgnoreCase) ? id.Slice("snowy_".Length) : id;
    }

    private static bool IsOverlay(ReadOnlySpan<char> suffix) =>
        suffix.Equals("water_bathhouse".AsSpan(), IgnoreCase) ||
        suffix.Equals("water_shallow".AsSpan(), IgnoreCase) ||
        suffix.Equals("water_shallow_swamp".AsSpan(), IgnoreCase) ||
        suffix.Equals("icy_slip".AsSpan(), IgnoreCase);

    internal static TerrainKind Classify(string? name)
    {
        var suffix = Suffix(name);
        if (suffix.IsEmpty || suffix.StartsWith("map_".AsSpan(), IgnoreCase) ||
            suffix.StartsWith("teleporter".AsSpan(), IgnoreCase) ||
            suffix.Equals("grass_overgrowth".AsSpan(), IgnoreCase) ||
            suffix.Equals("grass_overgrowth_swamp".AsSpan(), IgnoreCase) ||
            suffix.Equals("resin_overgrowth".AsSpan(), IgnoreCase))
            return TerrainKind.Other;
        return IsOverlay(suffix) ? TerrainKind.Overlay : TerrainKind.Ground;
    }

    internal static bool IsAnimated(string name)
    {
        var suffix = Suffix(name);
        return IsOverlay(suffix) || suffix.Equals("water".AsSpan(), IgnoreCase) ||
            suffix.Equals("water_lake".AsSpan(), IgnoreCase) || suffix.Equals("water_swamp".AsSpan(), IgnoreCase);
    }

    internal static bool IsDryDirt(string name) => Suffix(name).Equals("dirt_dry".AsSpan(), IgnoreCase);
}
