#nullable enable
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SilverpineMods.TerrainConstruction;

// Native PathfindingPenalty has one dictionary entry per cell. Dry Dirt and
// water each call Add in Start, then unconditionally Remove on destruction.
// Only intervene when those two terrain layers actually share a cell.
[HarmonyPatch(typeof(PathfindingPenalty))]
internal static class TerrainPenaltyPatch
{
    // Record owners only while their native components are live. Registration
    // order is not guaranteed on load; never infer ownership from cost alone.
    private struct Owners
    {
        internal PathfindingPenalty? Dirt, Water;
        internal int DirtCost, WaterCost;
    }
    private static readonly Dictionary<Vector2Int, Owners> Cells = new();

    [HarmonyPrefix, HarmonyPatch("Start")]
    internal static bool BeforeStart(PathfindingPenalty __instance, int ___penalty,
        Dictionary<Vector2Int, int> ___penalties)
    {
        string name = __instance.gameObject.name;
        bool water = TerrainLayers.IsOverlayName(name);
        if (!water && !TerrainSurface.IsDryDirt(name)) return true;
        var cell = __instance.transform.GetVector2IntPosition();
        bool tracked = Cells.TryGetValue(cell, out var owners);
        if (!tracked && ___penalties.ContainsKey(cell)) return true; // unrelated native owner
        if (water)
        {
            owners.Water = __instance;
            owners.WaterCost = ___penalty;
        }
        else
        {
            owners.Dirt = __instance;
            owners.DirtCost = ___penalty;
        }
        Cells[cell] = owners;
        if (!tracked) return true; // native Add for the first layer
        ___penalties[cell] = owners.Water != null ? owners.WaterCost : owners.DirtCost;
        return false;
    }

    // This intercepts removal of a native path cost, not plugin teardown.
    [HarmonyPrefix, HarmonyPatch("OnDestroy")]
    internal static bool BeforeRemoval(PathfindingPenalty __instance, Dictionary<Vector2Int, int> ___penalties)
    {
        var cell = __instance.transform.GetVector2IntPosition();
        if (!Cells.TryGetValue(cell, out var owners)) return true;
        if (ReferenceEquals(owners.Water, __instance)) owners.Water = null;
        else if (ReferenceEquals(owners.Dirt, __instance)) owners.Dirt = null;
        else
        {
            // A clone may be discarded before Start. It never owned this cost.
            string name = __instance.gameObject.name;
            return !TerrainLayers.IsOverlayName(name) && !TerrainSurface.IsDryDirt(name);
        }
        if (owners.Water == null && owners.Dirt == null)
        {
            Cells.Remove(cell);
            return true; // native Remove for the last layer
        }
        Cells[cell] = owners;
        ___penalties[cell] = owners.Water != null ? owners.WaterCost : owners.DirtCost;
        return false;
    }
}
