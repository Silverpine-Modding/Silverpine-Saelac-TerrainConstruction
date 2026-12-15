#nullable enable

using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Silverpine.ModdingTools;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SilverpineMods.TerrainConstruction;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInDependency(Silverpine.ModdingTools.Plugin.PluginGuid, "1.12.0")]
[BepInDependency(StructureHandlerCompatibility.PluginGuid, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid = "renegadex.silverpine.terrainconstruction";
    public const string PluginName = "Terrain Construction";
    public const string PluginVersion = "1.1.9";

    private const string CategoryId = PluginGuid + ".category.terrains";
    private const string ProxyPrefix = "terrainconstruction_";
    private const string SnowyPrefabPrefix = TerrainSurface.Snowy;
    private const string WoodBridgePrefab = "prefab_tile_wood_bridge";
    private const string RiverWaterPrefab = "prefab_tile_water";
    private const string SwampGrassPrefab = "prefab_tile_grass_swamp";

    private static readonly Dictionary<string, string> Labels =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["prefab_tile_abyss_bricks"] = "Abyss Bricks",
            ["prefab_tile_abyss_snow"] = "Snowy Abyss",
            ["prefab_tile_dirt_dry"] = "Dry Dirt",
            ["prefab_tile_dirt_dry_roofed"] = "Roofed Dry Dirt",
            ["prefab_tile_grass"] = "Grass",
            ["prefab_tile_grass_swamp"] = "Swamp Grass",
            ["prefab_tile_icy_slip"] = "Slippery Ice",
            ["prefab_tile_icy_tiles"] = "Ice Tiles",
            ["prefab_tile_resin"] = "Resin",
            ["prefab_tile_rock_mountain"] = "Mountain Rock",
            ["prefab_tile_rock_overgrown"] = "Overgrown Rock",
            ["prefab_tile_rock_temple"] = "Temple Rock",
            ["prefab_tile_rock_temple_outside"] = "Outdoor Temple Rock",
            ["prefab_tile_sand_pebbles"] = "Pebbled Sand",
            ["prefab_tile_water_bathhouse"] = "Bathhouse Water",
            ["prefab_tile_water_lake"] = "Water",
            ["prefab_tile_water_shallow"] = "Shallow Water",
            ["prefab_tile_water_shallow_swamp"] = "Shallow Swamp Water",
            ["prefab_tile_water_swamp"] = "Swamp Water"
        };

    private static readonly string[] TerrainOrder =
    {
        "prefab_tile_abyss_bricks",
        "prefab_tile_abyss_snow",
        "prefab_tile_dirt_dry",
        "prefab_tile_dirt_dry_roofed",
        "prefab_tile_grass",
        "prefab_tile_grass_swamp",
        "prefab_tile_icy_slip",
        "prefab_tile_icy_tiles",
        "prefab_tile_resin",
        "prefab_tile_rock_mountain",
        "prefab_tile_rock_overgrown",
        "prefab_tile_rock_temple",
        "prefab_tile_rock_temple_outside",
        "prefab_tile_sand_pebbles",
        "prefab_tile_water_bathhouse",
        "prefab_tile_water_lake",
        "prefab_tile_water_shallow",
        "prefab_tile_water_shallow_swamp",
        "prefab_tile_water_swamp"
    };

    private readonly List<string> constructionIds = new();
    private readonly List<SerializablePrefabRegistration> prefabRegistrations = new();
    private ConstructionCategoryRegistration? categoryRegistration;

    internal static ManualLogSource Log = null!;

    private void Awake()
    {
        Log = Logger;

        try
        {
            Harmony.CreateAndPatchAll(
                typeof(ForcedWinterSeasonPatch),
                PluginGuid + ".forced-winter");
            Harmony.CreateAndPatchAll(typeof(FloorTerrainSelectionPatch), PluginGuid + ".terrain-layers");
            Harmony.CreateAndPatchAll(typeof(FloorWaterValidationPatch), PluginGuid + ".terrain-layers");
            Harmony.CreateAndPatchAll(typeof(InteriorFloorRestorePatch), PluginGuid + ".terrain-layers");
            Harmony.CreateAndPatchAll(typeof(TerrainPenaltyPatch), PluginGuid + ".terrain-layers");
            Harmony.CreateAndPatchAll(typeof(TerrainAnimationTickPatch), PluginGuid + ".terrain-animation");
            Harmony.CreateAndPatchAll(typeof(TerrainAnimationResetPatch), PluginGuid + ".terrain-animation");
            RegisterTerrainConstructions();
            if (BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(StructureHandlerCompatibility.PluginGuid))
                StructureHandlerCompatibility.Initialize();
            Logger.LogInfo(
                $"Registered the Terrains construction category with " +
                $"{constructionIds.Count} placeable terrain variants.");
        }
        catch (Exception exception)
        {
            Logger.LogError(
                "Terrain construction registration failed; rolling back. " +
                exception);
            new Harmony(PluginGuid + ".forced-winter").UnpatchSelf();
            new Harmony(PluginGuid + ".terrain-layers").UnpatchSelf();
            new Harmony(PluginGuid + ".terrain-animation").UnpatchSelf();
            new Harmony(StructureHandlerCompatibility.PatchId).UnpatchSelf();
            RollBackRegistrationFailure();
            throw;
        }
    }

    private void RegisterTerrainConstructions()
    {
        categoryRegistration = ConstructionMenu.RegisterCategory(
            PluginGuid,
            new ConstructionCategoryDefinition
            {
                Id = CategoryId,
                Label = "Terrains",
                Order = 30,
                ShowWhenEmpty = false
            });

        List<string> prefabNames = SerializationManager.GetExistingPrefabNames()
            .Where(IsTerrainMenuPrefab)
            .OrderBy(GetOrder)
            .ThenBy(GetLabel, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (prefabNames.Count == 0)
            throw new InvalidOperationException(
                "Silverpine's serialized prefab registry contains no terrain tiles.");

        using var templates = new TerrainTemplates();
        foreach (string prefabName in prefabNames)
        {
            GameObject source = SerializationManager.GetPrefabFromName(prefabName);
            if (source == null || !source.TryGetComponent<TurfRegistrar>(out _) ||
                (!TerrainLayers.IsOverlayName(prefabName) && source.GetComponent<ISerializableMonoBehavior>() == null))
            {
                Logger.LogWarning($"Skipping '{prefabName}': no serializable ground or turf registration.");
                continue;
            }
            int order = GetOrder(prefabName);
            RegisterTerrain(prefabName, source, order, templates);
            TryRegisterSnowyTerrain(prefabName, source, order + 1000, templates);
        }
        if (constructionIds.Count == 0)
            throw new InvalidOperationException("No suitable terrain prefabs were found.");
        prefabRegistrations.AddRange(templates.Commit());
    }

    internal static bool IsTerrainMenuPrefab(string name) =>
        TerrainSurface.Classify(name) != TerrainKind.Other &&
        !TerrainDisplayNames.IsManagedTerrainName(name) &&
        !string.Equals(name, WoodBridgePrefab, StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(name, RiverWaterPrefab, StringComparison.OrdinalIgnoreCase) &&
        // Keep the native floor prefabs and replacement/overlay handling intact;
        // only omit duplicate choices already offered by normal construction.
        !TerrainLayers.IsNativeFloor(name);

    private void RegisterTerrain(string sourcePrefabName, GameObject source, int order, TerrainTemplates templates)
    {
        string label = GetLabel(sourcePrefabName);
        Sprite preview = PrefabPreviewGenerator.GeneratePreview(source);
        if (TerrainLayers.IsOverlayName(sourcePrefabName))
        {
            string overlayName = TerrainLayers.GetOverlayPrefabName(sourcePrefabName);
            source = templates.CloneInactiveTerrain(source, overlayName);
            TerrainOverlay.ConfigureTemplate(source);
        }
        RegisterChoice(templates, PluginGuid + "." + sourcePrefabName, sourcePrefabName, source, label, preview, order);
        TryRegisterInteriorTerrain(sourcePrefabName, source, label, preview, order, templates);
    }

    private void TryRegisterSnowyTerrain(string sourcePrefabName, GameObject source, int order, TerrainTemplates templates)
    {
        if (sourcePrefabName.IndexOf("snow", StringComparison.OrdinalIgnoreCase) >= 0 ||
            sourcePrefabName.IndexOf("icy", StringComparison.OrdinalIgnoreCase) >= 0 ||
            string.Equals(sourcePrefabName, SwampGrassPrefab, StringComparison.OrdinalIgnoreCase))
            return;

        Sprite? winterPreview = TryGetWinterPreview(source);
        if (winterPreview == null) return;

        string snowyPrefabName = SnowyPrefabPrefix + sourcePrefabName;
        GameObject snowyTemplate = templates.CloneInactiveTerrain(source, snowyPrefabName);
        snowyTemplate.AddComponent<ForcedWinterTerrain>();
        if (TerrainLayers.IsOverlayName(sourcePrefabName))
            TerrainOverlay.ConfigureTemplate(snowyTemplate);

        string label = GetSnowyLabel(sourcePrefabName);
        RegisterChoice(templates, PluginGuid + ".snowy." + sourcePrefabName, snowyPrefabName, snowyTemplate, label, winterPreview, order);
        TryRegisterInteriorTerrain(snowyPrefabName, snowyTemplate, label, winterPreview, order, templates);
    }

    private void TryRegisterInteriorTerrain(string sourceName, GameObject source, string label,
        Sprite preview, int order, TerrainTemplates templates)
    {
        if (!TerrainInteriors.ShouldCreateVariant(sourceName, TerrainInteriors.HasRoof(source))) return;
        string interiorName = TerrainInteriors.GetPrefabName(sourceName);
        GameObject template = templates.CloneInactiveTerrain(source, interiorName);
        TerrainInteriors.ConfigureTemplate(template, templates.NativeMask);
        RegisterChoice(templates, PluginGuid + ".interior." + sourceName, interiorName, template,
            TerrainDisplayNames.InteriorLabel(label), preview, order + 2000);
    }

    private void RegisterChoice(TerrainTemplates templates, string constructionId, string sourceName, GameObject source,
        string label, Sprite preview, int order)
    {
        string proxyName = ProxyPrefix + sourceName;
        templates.AddProxy(proxyName, label, preview);

        // Keep the existing menu/proxy IDs, even where the serialized overlay
        // is a different prefab from the native source used for its preview.
        var entry = new TerrainEntry(sourceName, source, preview);
        ConstructionMenu.Register(PluginGuid, new ConstructionDefinition
        {
            Id = constructionId, PrefabName = proxyName, Label = label, Category = CategoryId,
            Order = order, WorkMinutes = 0, Mode = ConstructionMode.Immediate,
            PlayerPropertyOnly = false, RequiresHammer = false, Preview = preview,
            StartPlacement = () => TerrainPlacement.Start(entry)
        });
        constructionIds.Add(constructionId);
    }

    // Validate the full set in one Modding Tools batch instead of scanning
    // Silverpine's entire prefab dictionary for each variant and menu proxy.
    private sealed class TerrainTemplates : IDisposable
    {
        internal readonly SpriteMask NativeMask = SerializationManager.GetPrefabFromName("prefab_tile_rock").GetComponent<SpriteMask>();
        private readonly PrefabRegistrationBatch batch = SerializablePrefabs.BeginBatch(PluginGuid);
        private readonly GameObject staging = new("Terrain Construction template staging");
        private readonly List<GameObject> pending = new();

        internal TerrainTemplates() => staging.SetActive(false);

        internal GameObject CloneInactiveTerrain(GameObject source, string prefabName)
        {
            // Never run Awake on templates: not all native registries support
            // ITileRegistered.Unregister (lighting, targeting, sprite state).
            GameObject template = Instantiate(source, staging.transform, false);
            template.SetActive(false);
            template.name = prefabName;
            pending.Add(template);
            batch.Add(prefabName, template);
            return template;
        }

        internal void AddProxy(string name, string label, Sprite preview)
        {
            var proxy = new GameObject(name);
            pending.Add(proxy);
            proxy.SetActive(false);
            proxy.AddComponent<TerrainProxyDescription>().Description = label;
            proxy.AddComponent<SpriteRenderer>().sprite = preview;
            batch.Add(name, proxy, new SerializablePrefabOptions { RequireNpcVisibleObject = true });
        }

        internal IReadOnlyList<SerializablePrefabRegistration> Commit()
        {
            // DontDestroyOnLoad requires roots. Detach only after each template
            // is inactive, and keep ownership here until the full batch succeeds.
            foreach (GameObject item in pending)
                if (item.transform.parent != null) item.transform.SetParent(null, false);
            var registrations = batch.Commit();
            pending.Clear();
            return registrations;
        }

        public void Dispose()
        {
            batch.Dispose();
            foreach (GameObject item in pending)
                if (item != null && item.transform.parent == null) Destroy(item);
            Destroy(staging);
        }
    }

    private static Sprite? TryGetWinterPreview(GameObject source)
    {
        foreach (SeasonRandomSprite component in
                 source.GetComponentsInChildren<SeasonRandomSprite>(true))
        {
            var sprites = (List<Sprite>?)AccessTools.Field(
                    typeof(SeasonRandomSprite),
                    "winterSprites")
                ?.GetValue(component);
            Sprite? sprite = sprites?.FirstOrDefault(value => value != null);
            if (sprite != null)
                return sprite;
        }

        foreach (SeasonSprite component in
                 source.GetComponentsInChildren<SeasonSprite>(true))
        {
            Sprite? sprite = (Sprite?)AccessTools.Field(
                    typeof(SeasonSprite),
                    "winterSprite")
                ?.GetValue(component);
            if (sprite != null)
                return sprite;
        }

        foreach (SeasonWater component in
                 source.GetComponentsInChildren<SeasonWater>(true))
        {
            Sprite? sprite = (Sprite?)AccessTools.Field(
                    typeof(SeasonWater),
                    "winterSprite")
                ?.GetValue(component);
            if (sprite != null)
                return sprite;
        }

        return null;
    }

    private void RollBackRegistrationFailure()
    {
        for (int index = constructionIds.Count - 1; index >= 0; index--)
            ConstructionMenu.Unregister(PluginGuid, constructionIds[index]);
        constructionIds.Clear();

        for (int index = prefabRegistrations.Count - 1; index >= 0; index--)
            prefabRegistrations[index].Unregister(destroyTemplate: true);
        prefabRegistrations.Clear();

        categoryRegistration?.Unregister();
        categoryRegistration = null;
    }

    private static int GetOrder(string prefabName)
    {
        int index = Array.FindIndex(
            TerrainOrder,
            name => string.Equals(
                name,
                prefabName,
                StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index : TerrainOrder.Length + 100;
    }

    internal static string GetLabel(string prefabName)
    {
        if (Labels.TryGetValue(prefabName, out string label))
            return label;

        string value = prefabName.StartsWith(
                "prefab_tile_",
                StringComparison.OrdinalIgnoreCase)
            ? prefabName.Substring("prefab_tile_".Length)
            : prefabName;
        return string.Join(
            " ",
            value.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(word => char.ToUpperInvariant(word[0]) + word.Substring(1)));
    }

    internal static string GetSnowyLabel(string prefabName)
    {
        string label = GetLabel(prefabName);
        if (string.Equals(
                prefabName,
                "prefab_tile_grass",
                StringComparison.OrdinalIgnoreCase))
            return "Snow";
        if (prefabName.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Frozen " + label;
        return "Snowy " + label;
    }

}

internal sealed class TerrainEntry
{
    internal TerrainEntry(
        string sourcePrefabName,
        GameObject source,
        Sprite preview)
    {
        IsOverlay = TerrainLayers.IsOverlayName(sourcePrefabName);
        Source = source;
        Preview = preview;
    }

    internal GameObject Source { get; }
    internal Sprite Preview { get; }
    internal bool IsOverlay { get; }
}

internal sealed class TerrainProxyDescription : MonoBehaviour, INPCVisibleObject
{
    internal string Description { get; set; } = "terrain";

    public string GetNPCVisibleObjectDescription() => Description;
}

internal static class TerrainPlacement
{
    internal static void Start(TerrainEntry entry)
    {
        if (GenericListUI.Instance != null)
            GenericListUI.Instance.Close();
        ConstructionPlacement.StartGrid(
            new GridConstructionPlacement
            {
                Preview = entry.Preview,
                RequiresLineOfSight = false,
                IsValidTarget = tile => TerrainReplacement.Collect(tile, entry.IsOverlay, null),
                Place = tile => PlaceTerrain(entry, tile),
                InvalidTargetMessage =
                    entry.IsOverlay ? "Place a ground tile beneath this overlay first." :
                    "Choose an existing terrain tile to replace."
            });
    }

    private static void PlaceTerrain(TerrainEntry entry, Vector2Int tile)
    {
        try
        {
            if (!TerrainReplacement.TryPlace(entry.Source, entry.IsOverlay, tile))
            {
                UpperNotificationUI.Instance?.OneOff(
                    entry.IsOverlay ? "Place a ground tile beneath this overlay first." :
                    "Choose an existing terrain tile to replace.");
                return;
            }
        }
        catch (Exception exception)
        {
            Plugin.Log.LogError($"Terrain replacement failed at {tile}: {exception}");
            UpperNotificationUI.Instance?.OneOff("Could not place terrain. Check the game log.");
            RequestTileVisualRefresh(tile);
            return;
        }

        PlayerAbility_Construct.DestroyPlantAtPosition(tile);
        RefreshPlacedTileVisuals(tile);
        if (ActionQueue.Instance != null && WorldInfoManager.Instance != null)
            ActionQueue.Instance.DoAfterXFrames(
                1,
                WorldInfoManager.Instance.CheckDarknessMode);
    }

    private static void RefreshPlacedTileVisuals(Vector2Int tile)
    {
        try
        {
            // Dirt's AllowOvergrowth tag is registered during Awake. Refresh
            // already-initialized neighbors now, as the native shovel does,
            // instead of making those edges depend solely on the queued pass.
            ModTileVisuals.Refresh(tile, includeNeighbors: true);
        }
        catch (Exception exception)
        {
            FrameworkDiagnostics.Report(Plugin.PluginGuid, "refresh existing terrain neighbors", exception);
            Plugin.Log.LogWarning("Immediate terrain refresh failed: " + exception.Message);
        }
        // New seasonal/edge components still need their Start methods to finish.
        RequestTileVisualRefresh(tile);
    }

    internal static void RequestTileVisualRefresh(Vector2Int tile)
    {
        try
        {
            // Includes water corners and waits for native Start/registration.
            ModTileVisuals.RequestRefresh(tile, includeNeighbors: true);
        }
        catch (Exception exception)
        {
            // Placement has already succeeded; a visual-service failure must
            // not escape into the placement callback or obscure that result.
            FrameworkDiagnostics.Report(Plugin.PluginGuid, "refresh placed terrain", exception);
            Plugin.Log.LogWarning("Deferred terrain refresh failed: " + exception.Message);
        }
    }
}

[HarmonyPatch(
    typeof(WorldInfoManager),
    nameof(WorldInfoManager.GetSeasonFor))]
internal static class ForcedWinterSeasonPatch
{
    private static void Postfix(GameObject g, ref Season __result)
    {
        if (__result != Season.Winter && g != null &&
            g.GetComponentInParent<ForcedWinterTerrain>() != null)
            __result = Season.Winter;
    }
}

internal sealed class ForcedWinterTerrain : MonoBehaviour
{
}
