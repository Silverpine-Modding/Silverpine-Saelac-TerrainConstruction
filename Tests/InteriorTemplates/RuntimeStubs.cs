// Only the API calls used by the production placement, penalty and animation
// paths. Native registration and destruction mutate the same live turf list.
namespace UnityEngine
{
    public readonly record struct Vector2Int(int x, int y);
    public readonly record struct Vector3(float x, float y, float z);
    public struct Quaternion { }
    public enum HideFlags { None, HideAndDontSave }
    public class SpriteRenderer : MonoBehaviour
    {
        public Sprite? Current;
        public int Writes;
        public Sprite sprite { set { Current = value; Writes++; } }
    }
    public static class Time
    {
        public static float fixedDeltaTime = 0.02f;
        public static double fixedTimeAsDouble;
    }
    public static class Object
    {
        public static bool FailClone;
        public static GameObject? LastClone;
        public static GameObject Instantiate(GameObject source, Vector3 position, Quaternion rotation)
        {
            if (FailClone) throw new InvalidOperationException("injected clone failure");
            var clone = new GameObject(source.name + "(Clone)") { activeSelf = source.activeSelf, hideFlags = source.hideFlags };
            clone.transform.position = position;
            clone.transform.rotation = rotation;
            var registrar = clone.AddComponent<TurfRegistrar>();
            registrar.preventRegistration = source.GetComponent<TurfRegistrar>().preventRegistration;
            return LastClone = clone;
        }
        public static void DestroyImmediate(GameObject item)
        {
            item.SetActive(false);
            Turfs.Items.Remove(item);
        }
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    internal class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(string name) { }
        public HarmonyPatch(Type target, string? name = null) { }
    }
    internal class HarmonyPrefix : Attribute { }
}

public class SpriteAnimator : UnityEngine.MonoBehaviour
{
    public void SetStateToZero() { }
}
public class DeepTileAOHandler : UnityEngine.MonoBehaviour { }
public class IceTile : UnityEngine.MonoBehaviour { }
public class PersistentEntity : UnityEngine.MonoBehaviour { }
public class Deconstructable : UnityEngine.MonoBehaviour { }
public class GrassTileHandler : UnityEngine.MonoBehaviour { }
public class PathfindingPenalty : UnityEngine.MonoBehaviour { }
public class TurfRegistrar : UnityEngine.MonoBehaviour
{
    public bool preventRegistration;
    public static bool FailAfterAdd;
    public void Register()
    {
        if (preventRegistration) return;
        Turfs.Items.Add(gameObject);
        if (FailAfterAdd) throw new InvalidOperationException("injected registration failure");
    }
}
public static class Turfs
{
    public static readonly List<UnityEngine.GameObject> Items = new();
    public static bool TryGetTurfGameObjects(UnityEngine.Vector2Int cell, out List<UnityEngine.GameObject> items)
    {
        items = Items;
        return items.Count > 0 && cell == default;
    }
}
public static class ObjectPool
{
    public static int Releases;
    public static bool IsObjectPoolTarget(UnityEngine.GameObject item) => item.name.Contains("prefab_tile_grass");
    public static void Release(UnityEngine.GameObject item)
    {
        Releases++;
        UnityEngine.Object.DestroyImmediate(item);
    }
}
public static class PersistenceZone
{
    public static bool Inside;
    public static bool IsInsideAnyPersistenceZone(UnityEngine.Vector2Int cell) => Inside;
}
