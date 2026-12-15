#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SilverpineMods.TerrainConstruction;

internal static class TerrainReplacement
{
    internal static TerrainKind KindOf(GameObject item) =>
        item != null && item.activeInHierarchy ? TerrainSurface.Classify(item.name) : TerrainKind.Other;

    internal static GameObject? FindFloorBase(Vector2Int tile)
    {
        if (!Turfs.TryGetTurfGameObjects(tile, out var items)) return null;
        foreach (GameObject item in items)
        {
            if (KindOf(item) != TerrainKind.Ground) continue;
            // Native OnConstructed reads previousTilePrefabName from *every*
            // Deconstructable it consumes. Foreign removable tiles without a
            // floor handler would throw after charging materials.
            if (!item.TryGetComponent<Deconstructable>(out _) ||
                item.TryGetComponent<GrassTileHandler>(out _)) return item;
        }
        return null;
    }

    // Preview can stop at the first match and does not need a snapshot.
    // Placement takes one snapshot because registration mutates the live list.
    internal static bool Collect(Vector2Int tile, bool overlay, List<GameObject>? replaced)
    {
        if (!Turfs.TryGetTurfGameObjects(tile, out var items)) return false;
        bool allowed = false;
        foreach (GameObject item in items)
        {
            TerrainKind kind = KindOf(item);
            if (kind == TerrainKind.Other) continue;
            // A base can repair an old overlay-only cell. Another overlay
            // cannot be painted there until a base has actually been supplied.
            if (!overlay || kind == TerrainKind.Ground)
            {
                if (replaced == null) return true;
                allowed = true;
            }
            if ((kind == TerrainKind.Overlay) == overlay) replaced?.Add(item);
        }
        return allowed;
    }

    internal static bool TryPlace(GameObject source, bool overlay, Vector2Int tile)
    {
        var replaced = new List<GameObject>(1);
        if (!Collect(tile, overlay, replaced)) return false;
        if (source == null || !source.TryGetComponent<TurfRegistrar>(out _))
            throw new InvalidOperationException("The selected terrain prefab is no longer available.");

        // Keep existing terrain and its full serialized state until the clone
        // is live. Native turf/collider registries support multiple occupants;
        // MapZone and path costs are registered later, in Start.
        GameObject placed = UnityEngine.Object.Instantiate(source,
            new Vector3(tile.x, tile.y, source.transform.position.z), source.transform.rotation);
        try
        {
            placed.hideFlags = HideFlags.None;
            if (!placed.activeSelf) placed.SetActive(true);
            if (!placed.activeInHierarchy || !placed.TryGetComponent<TurfRegistrar>(out var registrar) ||
                registrar.preventRegistration)
                throw new InvalidOperationException("The replacement cannot register as terrain.");
            if (!IsRegistered(placed, tile)) registrar.Register();
            if (!IsRegistered(placed, tile))
                throw new InvalidOperationException("The replacement did not register at the selected cell.");
        }
        catch
        {
            if (placed != null)
            {
                if (!IsRegistered(placed, tile) && placed.TryGetComponent<TurfRegistrar>(out var registrar))
                    registrar.preventRegistration = true;
                UnityEngine.Object.DestroyImmediate(placed);
            }
            throw;
        }

        foreach (GameObject previous in replaced)
        {
            if (previous == null || !previous.activeInHierarchy) continue;
            // Release claimed wilderness grass through the native pool. In a
            // persistent zone inactive pooled instances can enter global saves.
            if (ObjectPool.IsObjectPoolTarget(previous) && !PersistenceZone.IsInsideAnyPersistenceZone(tile) &&
                !previous.TryGetComponent<PersistentEntity>(out _))
                ObjectPool.Release(previous);
            else
                UnityEngine.Object.DestroyImmediate(previous);
        }
        return true;
    }

    private static bool IsRegistered(GameObject item, Vector2Int tile) =>
        Turfs.TryGetTurfGameObjects(tile, out var items) && items.Contains(item);
}
