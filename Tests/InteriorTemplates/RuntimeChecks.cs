using SilverpineMods.TerrainConstruction;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class RuntimeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        Placement(check);
        Penalties(check);
        Animation(check);
    }

    private static GameObject Tile(string name)
    {
        var item = new GameObject(name);
        item.AddComponent<TurfRegistrar>();
        return item;
    }

    private static void Placement(Action<bool, string> check)
    {
        var cell = default(Vector2Int);
        var items = Turfs.Items;
        var exit = Tile("prefab_tile_teleporter_world(Clone)");
        var fringe = Tile("prefab_tile_grass_overgrowth (4)");
        var chair = Tile("prefab_furniture_chair");
        var inactive = Tile("prefab_tile_grass");
        inactive.SetActive(false);
        items.AddRange(new[] { exit, fringe, chair, inactive });
        bool CanPlace(bool overlay) => TerrainReplacement.Collect(cell, overlay, null);
        check(!CanPlace(false) && !CanPlace(true), "inactive grass, edges, exits and furniture cannot serve as ground");

        var water = Tile("prefab_tile_terrainconstruction_overlay_water_bathhouse(Clone)");
        items.Add(water);
        check(CanPlace(false) && !CanPlace(true), "an orphan overlay accepts only a repair base");
        var unsafeTile = Tile("prefab_tile_other_mod_removable");
        unsafeTile.AddComponent<Deconstructable>();
        items.Add(unsafeTile);
        check(TerrainReplacement.FindFloorBase(cell) == null, "native floors reject unsupported removable terrain, exits and overlay-only cells");
        unsafeTile.AddComponent<GrassTileHandler>();
        check(TerrainReplacement.FindFloorBase(cell) == unsafeTile, "normal constructed floors remain valid replacement candidates");
        items.Remove(unsafeTile);
        var grass = Tile("prefab_tile_grass");
        var overlay = Tile("prefab_tile_terrainconstruction_interior_snowy_water_shallow");
        overlay.hideFlags = HideFlags.HideAndDontSave;
        overlay.SetActive(false);
        check(!TerrainReplacement.TryPlace(overlay, true, cell) && items.Contains(water),
            "invalid placement never removes the old overlay");
        check(TerrainReplacement.TryPlace(grass, false, cell) && items.Contains(water) && CanPlace(true),
            "placing ground repairs the cell without removing water");
        var original = Object.LastClone!;
        check(TerrainReplacement.FindFloorBase(cell) == original, "native floors select the real ground when water registered first");
        check(TerrainReplacement.TryPlace(overlay, true, cell) && !items.Contains(water) && items.Contains(original) &&
            Object.LastClone!.activeSelf && Object.LastClone.hideFlags == HideFlags.None,
            "inactive overlay template replaces only water and loses template hide flags");
        var keep = Object.LastClone!;
        var expected = items.ToArray();
        void ExpectFailure(GameObject source, string reason)
        {
            bool failed = false;
            try { TerrainReplacement.TryPlace(source, false, cell); }
            catch (InvalidOperationException) { failed = true; }
            check(failed && original.activeInHierarchy && items.SequenceEqual(expected),
                reason + " leaves the original layers and occupants intact");
        }
        ExpectFailure(new GameObject("no registrar"), "missing registrar");
        Object.FailClone = true;
        ExpectFailure(grass, "clone failure");
        Object.FailClone = false;
        grass.GetComponent<TurfRegistrar>().preventRegistration = true;
        ExpectFailure(grass, "prevented registration");
        grass.GetComponent<TurfRegistrar>().preventRegistration = false;
        TurfRegistrar.FailAfterAdd = true;
        ExpectFailure(grass, "failure after partial registration");
        TurfRegistrar.FailAfterAdd = false;
        items.Add(Tile("prefab_tile_rock"));
        check(TerrainReplacement.TryPlace(Tile("prefab_tile_abyss_snow"), false, cell) &&
            items.SequenceEqual(new[] { exit, fringe, chair, inactive, keep, Object.LastClone }) && ObjectPool.Releases == 1,
            "duplicate bases are removed from a snapshot; wilderness grass uses native release");
        check(TerrainReplacement.TryPlace(grass, false, cell) && items.Contains(keep),
            "abyss can be replaced with grass under an existing overlay");
        PersistenceZone.Inside = true;
        check(TerrainReplacement.TryPlace(grass, false, cell) && ObjectPool.Releases == 1,
            "discarded persistent grass is not left in the inactive save set");
        PersistenceZone.Inside = false;
        for (int i = 0; i < 100; ++i) CanPlace(true);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; ++i)
            if (!CanPlace(true)) throw new Exception("Preview validity changed");
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        check(allocated == 0, $"10,000 warmed-up preview checks allocated {allocated} bytes in the managed host");
        items.Clear();
    }

    private static void Penalties(Action<bool, string> check)
    {
        var costs = new Dictionary<Vector2Int, int>();
        var cell = default(Vector2Int);
        void Start(PathfindingPenalty item, int cost)
        {
            if (TerrainPenaltyPatch.BeforeStart(item, cost, costs)) costs.Add(cell, cost);
        }
        void Remove(PathfindingPenalty item)
        {
            if (TerrainPenaltyPatch.BeforeRemoval(item, costs)) costs.Remove(cell);
        }
        foreach (bool waterFirst in new[] { false, true })
        foreach (bool removeWater in new[] { false, true })
        {
            var dirt = Tile("prefab_tile_dirt_dry(Clone)").AddComponent<PathfindingPenalty>();
            var water = Tile("prefab_tile_terrainconstruction_interior_water_bathhouse(Clone)").AddComponent<PathfindingPenalty>();
            if (waterFirst) { Start(water, 10); Start(dirt, 2); }
            else { Start(dirt, 2); Start(water, 10); }
            check(costs[cell] == 10, $"water cost wins in either start order (water first: {waterFirst})");
            Remove(Tile("prefab_tile_water_shallow").AddComponent<PathfindingPenalty>());
            check(costs[cell] == 10, "discarding an unstarted clone cannot erase an active path cost");
            Remove(removeWater ? water : dirt);
            check(costs[cell] == (removeWater ? 2 : 10), "removing either layer restores the surviving cost");
            Remove(removeWater ? dirt : water);
            check(costs.Count == 0, "last layer releases its path cost");
        }
        var other = Tile("prefab_misc_road").AddComponent<PathfindingPenalty>();
        check(TerrainPenaltyPatch.BeforeStart(other, 3, costs) && TerrainPenaltyPatch.BeforeRemoval(other, costs),
            "unrelated pathfinding components use native behavior");
    }

    private static void Animation(Action<bool, string> check)
    {
        var water = Tile("prefab_tile_terrainconstruction_overlay_water_bathhouse(Clone)");
        water.AddComponent<DeepTileAOHandler>();
        var animator = water.AddComponent<SpriteAnimator>();
        var renderer = water.AddComponent<SpriteRenderer>();
        var sprites = new[] { new Sprite(), new Sprite(), new Sprite() };
        int state = 0;
        float elapsed = 0, pause = 0;
        bool Tick(float delay, bool force = false) => TerrainAnimationSync.Apply(animator, sprites, renderer,
            delay, 0, true, false, ref state, ref elapsed, ref pause, force);
        Time.fixedTimeAsDouble = 1.2;
        check(Tick(1, true) && state == 1 && renderer.Current == sprites[1], "late water joins the shared frame");
        check(Tick(1) && renderer.Writes == 1, "unchanged frames do not write sprites");
        check(Tick(0.5f) && state == 2, "changing delay invalidates the per-animator timing");
        check(!Tick(0) && Tick(1) && state == 1, "invalid timing falls back and recovers");
        animator.isActiveAndEnabled = false;
        check(!Tick(1, true), "frozen water ignores sprite resets");
        animator.isActiveAndEnabled = true;
        check(Tick(1, true) && renderer.Current == sprites[1], "thawed water resynchronizes");
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++)
        {
            Time.fixedTimeAsDouble += Time.fixedDeltaTime;
            if (!Tick(1)) throw new Exception("Unexpected animation fallback");
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        check(allocated == 0, $"10,000 warmed-up animation ticks allocated {allocated} bytes in the managed host");
    }
}
