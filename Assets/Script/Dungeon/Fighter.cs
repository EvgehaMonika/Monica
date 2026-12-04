using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Dungeon
{
    // Shared part of monsters and adventurers: stats, animated body, bars, movement inside the room.
    public abstract class Fighter : MonoBehaviour
    {
        public static readonly List<Fighter> All = new();

        [NonSerialized] public Room room;
        public float hp, maxHp, armor, damage, speed, range, cooldown;
        public bool ranged;
        public bool Dead { get; private set; }
        public abstract bool IsMonster { get; }

        protected Anim anim;
        protected SpriteRenderer body;
        float nextAttack, headY;
        protected Color tint = Color.white;
        public float stunUntil;
        public bool Stunned => Time.time < stunUntil;

        public void Stun(float seconds)
        {
            stunUntil = Time.time + seconds;
            FloatText.Spawn(this, "окаменел!", new Color(0.75f, 0.75f, 0.8f), 0.5f);
        }
        readonly List<(Transform fill, Func<float> value)> bars = new();

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public Vector3 Pos => transform.localPosition;

        protected void Build(string folder, float scale, Color tint)
        {
            var b = new GameObject("Body");
            b.transform.SetParent(transform, false);
            b.transform.localScale = Vector3.one * scale;
            body = b.AddComponent<SpriteRenderer>();
            body.color = this.tint = tint;
            anim = b.AddComponent<Anim>();
            anim.Init(folder, ranged, cooldown);
            headY = SpriteLib.FrameUnits * scale * SpriteLib.TopOf(folder) + 0.16f; // just clear of the head
            SpriteLib.AddShadow(transform, new Vector3(0, 0.06f), 0.55f * scale);
            AddBar(new Color(0.35f, 0.85f, 0.3f), () => hp / maxHp);
        }

        const float BarH = 0.12f;

        // Bars stack upwards over the head in the order they are added.
        protected void AddBar(Color color, Func<float> value)
        {
            // a dark rim, a blood-red track for what is lost, the fill with a pale glint on top; all see-through
            var y = headY + bars.Count * 0.2f;
            SpriteLib.Shape(transform, SpriteLib.Square, new Color(0.04f, 0.02f, 0.03f, 0.55f), new Vector3(0, y), new Vector2(1.1f, BarH + 0.08f), 3000);
            SpriteLib.Shape(transform, SpriteLib.Square, new Color(0.35f, 0.04f, 0.05f, 0.45f), new Vector3(0, y), new Vector2(1f, BarH), 3001);
            color.a = 0.75f;
            var fill = SpriteLib.Shape(transform, SpriteLib.Square, color, new Vector3(0, y), new Vector2(1f, BarH), 3002);
            SpriteLib.Shape(fill.transform, SpriteLib.Square, new Color(1f, 1f, 1f, 0.3f), new Vector3(0, 0.33f), new Vector2(1f, 0.34f), 3003);
            bars.Add((fill.transform, value));
        }

        protected virtual void LateUpdate()
        {
            body.sortingOrder = 1000 - Mathf.RoundToInt(Pos.y * 50);
            body.color = Stunned ? new Color(0.5f, 0.5f, 0.55f) : tint;
            foreach (var (fill, value) in bars)
            {
                var v = Mathf.Clamp01(value());
                fill.localScale = new Vector3(v, BarH, 1);
                fill.localPosition = new Vector3(-0.5f + v / 2f, fill.localPosition.y);
            }
        }

        protected void Face(float dx)
        {
            if (Mathf.Abs(dx) > 0.01f) body.flipX = dx < 0;
        }

        // Call every frame, also when standing: that is what pushes overlapping fighters apart.
        protected void Step(Vector3 target, float spd)
        {
            var p = Pos;
            var d = target - p;
            d.z = 0;
            if (spd > 0 && d.magnitude > 0.05f)
            {
                p += d.normalized * Mathf.Min(d.magnitude, spd * Time.deltaTime);
                Face(d.x);
                anim.Walk();
            }
            else anim.Idle();

            foreach (var o in All)
            {
                if (o == this || o.room != room || o.Dead) continue;
                Vector2 dd = p - o.Pos;
                var dist = dd.magnitude;
                const float min = 0.5f;
                if (dist >= min) continue;
                var push = dist > 1e-4f ? dd / dist : Random.insideUnitCircle.normalized;
                p += (Vector3)(push * ((min - dist) * 0.5f));
            }
            transform.localPosition = Room.Clamp(p);
        }

        public float Dist(Fighter o) => Vector2.Distance(Pos, o.Pos);

        protected bool Ready => Time.time >= nextAttack;

        protected T Nearest<T>() where T : Fighter
        {
            T best = null;
            var bestDist = float.MaxValue;
            foreach (var f in All)
            {
                if (f is not T t || t.Dead || t.room != room) continue;
                var d = Dist(t);
                if (d < bestDist) { bestDist = d; best = t; }
            }
            return best;
        }

        // Swing or shoot at the target; ranged shots fly as projectiles.
        protected void Strike(Fighter target, float amount, Color color, float aoe = 0)
        {
            nextAttack = Time.time + cooldown;
            Face(target.Pos.x - Pos.x);
            anim.Attack();
            if (ranged || aoe > 0) Projectile.Fire(this, target, amount, color, aoe);
            else target.TakeHit(amount);
        }

        protected void Cooldown() => nextAttack = Time.time + cooldown;

        public virtual void TakeHit(float amount, bool ignoreArmor = false)
        {
            if (Dead) return;
            var dealt = ignoreArmor ? amount : amount * 10f / (10f + armor);
            hp -= dealt;
            anim.Hurt();
            FloatText.Spawn(this, Mathf.CeilToInt(dealt).ToString(), IsMonster ? new Color(1f, 0.55f, 0.5f) : Color.white);
            if (DungeonGame.I && DungeonGame.I.Viewing == room) Sfx.Hit();
            if (hp > 0) return;
            hp = 0;
            Dead = true;
            All.Remove(this);
            foreach (var r in GetComponentsInChildren<SpriteRenderer>())
                if (r != body) r.enabled = false; // the bars go away with the life
            anim.Die();
            OnDeath();
            Destroy(gameObject, 1.2f);
        }

        public void Heal(float amount)
        {
            if (!Dead) hp = Mathf.Min(maxHp, hp + amount);
        }

        protected abstract void OnDeath();
    }
}
