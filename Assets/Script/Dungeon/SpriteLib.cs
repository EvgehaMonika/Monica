using System.Collections.Generic;
using UnityEngine;

namespace Dungeon
{
    // Cuts the horizontal sprite strips in Resources/DG/<Character>/<Clip>.png into frames (square, height x height).
    public static class SpriteLib
    {
        public const float FrameUnits = 1.28f; // every frame is shown this tall at scale 1, whatever its pixel size

        static readonly Dictionary<string, Sprite[]> clips = new();
        static readonly Dictionary<int, Sprite> backgrounds = new();
        static Sprite square, circle, triangle;

        public static Sprite[] Clip(string folder, params string[] names)
        {
            foreach (var n in names)
            {
                var key = folder + "/" + n;
                // Sprites made in Play mode die when it ends, but this cache survives (domain reload is off): check before reuse.
                if (clips.TryGetValue(key, out var cached) && cached[0]) return cached;
                var tex = Resources.Load<Texture2D>("DG/" + key);
                if (!tex) continue;
                var h = tex.height;
                var count = Mathf.Max(1, tex.width / h);
                var frames = new Sprite[count];
                for (var i = 0; i < count; i++)
                    frames[i] = Sprite.Create(tex, new Rect(i * h, 0, h, h), new Vector2(0.5f, 0f), h / FrameUnits);
                clips[key] = frames;
                return frames;
            }
            return null;
        }

        public static Sprite Background(int index)
        {
            if (backgrounds.TryGetValue(index, out var s) && s) return s;
            var tex = Resources.Load<Texture2D>($"DG/BG/Battleground{index}");
            s = tex ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : Square;
            backgrounds[index] = s;
            return s;
        }

        // `square ? ...` rather than ??=: a sprite destroyed with the last Play session is not C# null.
        public static Sprite Square => square ? square : square = Make(4, (x, y) => true);
        public static Sprite Circle => circle ? circle : circle = Make(32, (x, y) => (x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f) <= 15.5f * 15.5f);
        public static Sprite Triangle => triangle ? triangle : triangle = Make(32, (x, y) => Mathf.Abs(x - 15.5f) <= (31 - y) * 0.5f);

        // A white shape one unit wide; tint it with the renderer's color.
        static Sprite Make(int size, System.Func<int, int, bool> inside)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                    px[y * size + x] = inside(x, y) ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        public static SpriteRenderer Shape(Transform parent, Sprite sprite, Color color, Vector3 localPos, Vector2 size, int order)
        {
            var go = new GameObject("Shape");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(size.x, size.y, 1);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            return sr;
        }
    }

    // Plays idle / walk / attack / hurt / dead from the character's strips.
    public class Anim : MonoBehaviour
    {
        const float Fps = 10f;

        SpriteRenderer sr;
        Sprite[] idle, walk, attack, hurt, dead, cur;
        float t, fps, attackFps;
        bool loop;

        public void Init(string folder, bool ranged, float cooldown)
        {
            sr = GetComponent<SpriteRenderer>();
            idle = SpriteLib.Clip(folder, "Idle", "Idle_2", "Walk");
            walk = SpriteLib.Clip(folder, "Walk", "walk", "Run") ?? idle;
            attack = (ranged ? SpriteLib.Clip(folder, "Shot_1", "Shot", "Fireball", "Light_ball", "Magic_arrow", "Fire_1") : null)
                     ?? SpriteLib.Clip(folder, "Attack_1", "Attack 1", "Attack") ?? idle;
            hurt = SpriteLib.Clip(folder, "Hurt") ?? idle;
            dead = SpriteLib.Clip(folder, "Dead") ?? hurt;
            attackFps = Mathf.Max(Fps, attack.Length / (cooldown * 0.9f)); // the swing always fits in the cooldown
            Loop(idle);
            t = Random.value; // so a group doesn't animate in lockstep
        }

        bool OneShot => !loop;

        void Loop(Sprite[] clip)
        {
            if (cur == clip && loop) return;
            cur = clip;
            loop = true;
            fps = Fps;
            t = 0;
        }

        void Once(Sprite[] clip, float rate)
        {
            cur = clip;
            loop = false;
            fps = rate;
            t = 0;
        }

        public void Idle() { if (!OneShot) Loop(idle); }
        public void Walk() { if (!OneShot) Loop(walk); }
        public void Attack() => Once(attack, attackFps);
        public void Hurt() { if (!OneShot) Once(hurt, Fps * 1.5f); }
        public void Die() => Once(dead, Fps);

        void Update()
        {
            if (cur == null || cur.Length == 0) return;
            t += Time.deltaTime;
            var f = (int)(t * fps);
            if (f >= cur.Length)
            {
                if (loop) f %= cur.Length;
                else if (cur == dead) f = cur.Length - 1; // stay down
                else { Loop(idle); f = 0; }
            }
            sr.sprite = cur[f];
        }
    }

    // A bolt, arrow or heal flying to its target; deals its effect on arrival.
    public class Projectile : MonoBehaviour
    {
        Fighter target;
        Room room;
        bool fromMonster;
        float amount, aoe;
        bool heal;
        Vector3 aim;

        public static void Fire(Fighter src, Fighter target, float amount, Color color, float aoe = 0, bool heal = false)
        {
            var sr = SpriteLib.Shape(src.transform.parent, SpriteLib.Circle, color, src.transform.localPosition + Vector3.up * 0.7f,
                Vector2.one * (aoe > 0 ? 0.4f : 0.22f), 2500);
            var p = sr.gameObject.AddComponent<Projectile>();
            p.target = target;
            p.room = src.room;
            p.fromMonster = src.IsMonster;
            p.amount = amount;
            p.aoe = aoe;
            p.heal = heal;
            p.aim = target.transform.localPosition + Vector3.up * 0.7f;
        }

        void Update()
        {
            if (target && !target.Dead) aim = target.transform.localPosition + Vector3.up * 0.7f;
            transform.localPosition = Vector3.MoveTowards(transform.localPosition, aim, 12f * Time.deltaTime);
            if ((transform.localPosition - aim).sqrMagnitude > 0.01f) return;

            if (heal)
            {
                if (target && !target.Dead) target.Heal(amount);
            }
            else if (aoe > 0)
            {
                foreach (var f in Fighter.All.ToArray()) // a kill removes the fighter from All
                    if (f.room == room && f.IsMonster != fromMonster && Vector2.Distance(f.transform.localPosition + Vector3.up * 0.7f, aim) <= aoe)
                        f.TakeHit(amount);
            }
            else if (target && !target.Dead) target.TakeHit(amount);
            Destroy(gameObject);
        }
    }
}
