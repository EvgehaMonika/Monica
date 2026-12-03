using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Shared part of monsters and adventurers: health and bars, movement inside the map, no heavy overlapping.
public abstract class Unit : MonoBehaviour
{
    public static readonly List<Unit> All = new();

    public float hp;

    protected float maxHp;
    protected Bounds map;
    protected Vector3 half;
    float radius;
    float nextAttack;
    Vector3 spriteSize;
    readonly List<(Transform back, Transform fill, Func<float> value)> bars = new();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Start()
    {
        map = Arena.MapBounds();
        half = GetComponent<Renderer>().bounds.extents;
        radius = Mathf.Min(half.x, half.y) * 0.9f; // 0.9: units may overlap a little, not much
        transform.position = Arena.Clamp(transform.position, map, half);
        SetStats();
        maxHp = hp;
        spriteSize = GetComponent<SpriteRenderer>().sprite.bounds.size;
        AddBars();
    }

    // Set hp and the rest of the stats here; map and half are already known.
    protected abstract void SetStats();

    protected virtual void AddBars() => AddBar(Color.green, () => hp / maxHp);

    // Bars stack upwards above the unit in the order they are added.
    protected void AddBar(Color color, Func<float> value) => bars.Add((NewBar(Color.black, 3), NewBar(color, 4), value));

    Transform NewBar(Color color, int order)
    {
        var src = GetComponent<SpriteRenderer>();
        var bar = new GameObject($"{name} bar").AddComponent<SpriteRenderer>();
        bar.sprite = src.sprite;
        bar.sharedMaterial = src.sharedMaterial;
        bar.color = color;
        bar.sortingOrder = order;
        return bar.transform;
    }

    // Bars are not children, so the unit's own scale doesn't stretch them.
    void LateUpdate()
    {
        const float height = 0.12f;
        var width = half.x * 2f;
        for (var i = 0; i < bars.Count; i++)
        {
            var (back, fill, value) = bars[i];
            var filled = width * Mathf.Clamp01(value());
            var left = transform.position + new Vector3(-half.x, half.y + 0.2f + i * (height + 0.05f));
            back.position = left + new Vector3(width / 2f, 0);
            back.localScale = new Vector3(width / spriteSize.x, height / spriteSize.y, 1);
            fill.position = left + new Vector3(filled / 2f, 0);
            fill.localScale = new Vector3(filled / spriteSize.x, height / spriteSize.y, 1);
        }
    }

    void OnDestroy()
    {
        foreach (var (back, fill, _) in bars)
        {
            if (back) Destroy(back.gameObject);
            if (fill) Destroy(fill.gameObject);
        }
    }

    // Call every frame, even with zero dir: that is what pushes overlapping units apart.
    protected void Move(Vector3 dir, float speed)
    {
        var pos = transform.position + dir * (speed * Time.deltaTime);
        foreach (var other in All)
        {
            if (other == this) continue;
            Vector2 d = pos - other.transform.position;
            var dist = d.magnitude;
            var min = radius + other.radius;
            if (dist >= min) continue;
            var push = dist > 1e-4f ? d / dist : Random.insideUnitCircle.normalized;
            pos += (Vector3)(push * ((min - dist) * 0.5f)); // each of the two moves half the overlap
        }
        transform.position = Arena.Clamp(pos, map, half);
    }

    protected bool Ready(float cooldown)
    {
        if (Time.time < nextAttack) return false;
        nextAttack = Time.time + cooldown;
        return true;
    }

    protected float DistanceTo(Unit u) => Vector2.Distance(transform.position, u.transform.position);

    protected T Nearest<T>(out float dist) where T : Unit
    {
        T best = null;
        dist = float.MaxValue;
        foreach (var u in All)
        {
            if (u is not T t || t.hp <= 0) continue;
            var d = DistanceTo(t);
            if (d < dist) { dist = d; best = t; }
        }
        return best;
    }

    protected static int Count<T>() where T : Unit
    {
        var n = 0;
        foreach (var u in All)
            if (u is T && u.hp > 0) n++;
        return n;
    }

    // Damages the target and flashes a line from attacker to target so the hit is visible.
    protected void Hit(Unit target, float damage, Color color, float width)
    {
        var line = new GameObject("Attack").AddComponent<LineRenderer>();
        line.sharedMaterial = GetComponent<Renderer>().sharedMaterial; // the sprites' material, known to render here
        line.sortingOrder = 2;
        line.startColor = line.endColor = color;
        line.startWidth = line.endWidth = width;
        line.SetPositions(new[] { transform.position, target.transform.position });
        Destroy(line.gameObject, 0.15f);
        target.TakeDamage(damage);
    }

    public void TakeDamage(float amount)
    {
        if (hp <= 0) return; // already dying this frame
        hp -= amount;
        if (hp > 0) return;
        Debug.Log($"{name} died");
        Destroy(gameObject);
    }
}
