#nullable enable
using System;

namespace SilverpineMods.TerrainConstruction;

internal static class TerrainDisplayNames
{
    private const string SnowyPrefix = TerrainSurface.Snowy;
    private const string OverlayPrefix = TerrainSurface.Overlay;
    internal static string InteriorLabel(string baseLabel) => baseLabel + " (Interior / Roofed)";

    internal static bool IsManagedTerrainName(string? name) =>
        !string.IsNullOrEmpty(name) &&
        (name.StartsWith(TerrainInteriors.PrefabPrefix, StringComparison.OrdinalIgnoreCase) ||
         name.StartsWith(SnowyPrefix + "prefab_tile_", StringComparison.OrdinalIgnoreCase) ||
         name.StartsWith(OverlayPrefix, StringComparison.OrdinalIgnoreCase));

    internal static bool IsMenuProxyName(string? name) =>
        !string.IsNullOrEmpty(name) &&
        (name.StartsWith("terrainconstruction_prefab_tile_", StringComparison.OrdinalIgnoreCase) ||
         name.StartsWith("terrainconstruction_" + SnowyPrefix + "prefab_tile_", StringComparison.OrdinalIgnoreCase));

    internal static bool TryGetName(string prefabName, out string label)
    {
        label = "";
        if (!IsManagedTerrainName(prefabName)) return false;
        string native = TerrainLayers.GetNativeName(prefabName);
        bool interior = prefabName.StartsWith(TerrainInteriors.PrefabPrefix, StringComparison.OrdinalIgnoreCase);
        bool winter = prefabName.StartsWith(SnowyPrefix, StringComparison.OrdinalIgnoreCase) ||
            prefabName.StartsWith(TerrainInteriors.PrefabPrefix + "snowy_", StringComparison.OrdinalIgnoreCase);
        label = winter ? Plugin.GetSnowyLabel(native) : Plugin.GetLabel(native);
        if (interior) label = InteriorLabel(label);
        return true;
    }
}
