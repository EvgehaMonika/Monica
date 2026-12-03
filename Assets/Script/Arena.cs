using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

// Gives objects tagged Monster / AV their AI on scene load and keeps them inside the "Map" sprite.
public static class Arena
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init() => SceneManager.sceneLoaded += (scene, mode) => AttachAI();

    static void AttachAI()
    {
        foreach (var go in Tagged("Monster"))
            if (!go.GetComponent<MonsterAI>()) Setup(go.AddComponent<MonsterAI>()).kind = KindFrom<MonsterAI.Kind>(go);
        foreach (var go in Tagged("key")) // key monster: the exit stays shut while it lives
        {
            if (go.TryGetComponent<MonsterAI>(out var m)) { m.isKey = true; continue; }
            m = Setup(go.AddComponent<MonsterAI>());
            m.kind = KindFrom<MonsterAI.Kind>(go);
            m.isKey = true;
        }
        foreach (var go in Tagged("AV"))
            if (!go.GetComponent<AVAI>()) Setup(go.AddComponent<AVAI>()).kind = KindFrom<AVAI.Kind>(go);
    }

    // FindGameObjectsWithTag throws for a tag that isn't in the Tag Manager.
    static GameObject[] Tagged(string tag)
    {
        try { return GameObject.FindGameObjectsWithTag(tag); }
        catch (UnityException) { return Array.Empty<GameObject>(); }
    }

    // Units and map share Order in Layer 0, so without this the map can draw over them.
    static T Setup<T>(T unit) where T : Component
    {
        var sr = unit.GetComponent<SpriteRenderer>();
        if (sr) sr.sortingOrder = Mathf.Max(sr.sortingOrder, 1);
        return unit;
    }

    // Kind from the object's name ("Demon", "Bow 2"...); random if the name names none, and the pick is added to the name.
    static T KindFrom<T>(GameObject go) where T : struct, Enum
    {
        var kinds = (T[])Enum.GetValues(typeof(T));
        foreach (var k in kinds)
            if (go.name.Contains(k.ToString(), StringComparison.OrdinalIgnoreCase)) return k;
        var pool = Array.FindAll(kinds, k => k.ToString() != "Boss"); // a boss only when named so
        var pick = pool[Random.Range(0, pool.Length)];
        go.name += $" ({pick})";
        return pick;
    }

    // Area of the object with this tag ("enter" / "esc"), or null if the scene has none.
    public static Bounds? Gate(string tag)
    {
        var gate = GameObject.FindGameObjectWithTag(tag);
        if (!gate) return null;
        return gate.TryGetComponent<Renderer>(out var r) ? r.bounds : new Bounds(gate.transform.position, gate.transform.lossyScale);
    }

    public static Bounds MapBounds()
    {
        var map = GameObject.FindGameObjectWithTag("Map");
        return map ? map.GetComponent<Renderer>().bounds : new Bounds(Vector3.zero, Vector3.one * 1e6f);
    }

    public static Vector3 Clamp(Vector3 p, Bounds map, Vector3 half) => new Vector3(
        Mathf.Clamp(p.x, map.min.x + half.x, map.max.x - half.x),
        Mathf.Clamp(p.y, map.min.y + half.y, map.max.y - half.y),
        p.z);
}
