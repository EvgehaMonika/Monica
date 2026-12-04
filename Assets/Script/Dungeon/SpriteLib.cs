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

        static Dictionary<string, RectInt> faceBoxes;

        static void LoadBoxes()
        {
            if (faceBoxes != null) return;
            faceBoxes = new Dictionary<string, RectInt>();
            var txt = Resources.Load<TextAsset>("DG/faces");
            if (!txt) return;
            foreach (var line in txt.text.Split('\n'))
            {
                var p = line.Trim().Split(';');
                if (p.Length == 5) faceBoxes[p[0]] = new RectInt(int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4]));
            }
        }

        // How high the character's head reaches inside its frame, 0..1 (its idle animation's top).
        public static float TopOf(string folder)
        {
            LoadBoxes();
            var frames = Clip(folder, "Idle", "Idle_2", "Walk");
            if (frames == null || !faceBoxes.TryGetValue(folder, out var b)) return 0.75f;
            return (b.y + b.height) / frames[0].rect.height;
        }

        // The idle animation cropped to a square around the head (whole body for small ones like slimes),
        // for card and speech portraits. Boxes come from Resources/DG/faces.txt, made by Tools/FaceBoxes.cs.
        public static Sprite[] Face(string folder)
        {
            var key = "face/" + folder;
            if (clips.TryGetValue(key, out var cached) && cached[0]) return cached;
            var frames = Clip(folder, "Idle", "Idle_2", "Walk");
            if (frames == null) return null;
            LoadBoxes();
            if (!faceBoxes.TryGetValue(folder, out var b)) return frames;
            var h = (int)frames[0].rect.height;
            var side = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(b.width * 0.8f, b.height * 0.5f)), 10, h);
            var x = Mathf.Clamp(b.x + b.width / 2 - side / 2, 0, h - side);
            var y = Mathf.Clamp(b.y + b.height - side, 0, h - side);
            var faces = new Sprite[frames.Length];
            for (var i = 0; i < frames.Length; i++)
                faces[i] = Sprite.Create(frames[i].texture, new Rect(frames[i].rect.x + x, y, side, side), new Vector2(0.5f, 0.5f), side);
            clips[key] = faces;
            return faces;
        }

        public const float PixelsPerUnit = 20f; // one texel density for backdrops; character frames (48 px) land close to it

        public static Sprite Background(int index)
        {
            if (backgrounds.TryGetValue(index, out var s) && s) return s;
            var tex = DungeonBackdrop(index);
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), PixelsPerUnit);
            backgrounds[index] = s;
            return s;
        }

        static float Hash(int x, int y, int seed = 0)
        {
            unchecked
            {
                var h = x * 374761393 + y * 668265263 + seed * 982451653;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        // One dungeon hall in the game's pixel style: brick back wall with pillars and torches, flagstone floor.
        // The variant changes the stone's colour and the dirt on it, so every room is the same place, only older or damper.
        static Texture2D DungeonBackdrop(int variant)
        {
            const int w = 384, h = 216, floorTop = 96; // world y = px / 20 - 5.4: fighters stand on y < -0.6
            var stone = variant switch
            {
                1 => new Color(0.46f, 0.43f, 0.41f),   // grey stone
                2 => new Color(0.38f, 0.44f, 0.36f),   // mossy
                3 => new Color(0.5f, 0.38f, 0.33f),    // red sandstone
                _ => new Color(0.36f, 0.4f, 0.48f),    // cold blue
            };
            var floorStone = Color.Lerp(stone, new Color(0.42f, 0.36f, 0.3f), 0.5f) * 0.85f;
            var torches = new[] { new Vector2(48, 150), new Vector2(192, 150), new Vector2(336, 150) };
            var px = new Color[w * h];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    Color c;
                    if (y >= floorTop)
                    {
                        // back wall: 16x8 bricks in running bond, pillars every 144 px
                        var pl = Mathf.Min(Mathf.Abs(x - 120), Mathf.Abs(x - 264)); // pillars between the torches
                        var pillar = pl < 11;
                        var row = (y - floorTop) / 8;
                        var bx = (x + (row % 2) * 8) / 16;
                        var inX = (x + (row % 2) * 8) % 16;
                        var inY = (y - floorTop) % 8;
                        if (pillar)
                        {
                            var side = x < 120 || (x > 140 && x < 264) ? -1 : 1;
                            c = pl >= 10 ? stone * 0.35f                                   // outline
                                : side < 0 && pl >= 7 ? stone * 1.15f                      // lit edge
                                : side > 0 && pl >= 7 ? stone * 0.7f                       // shaded edge
                                : stone * (0.95f + 0.06f * Hash(x, y / 2, 5));
                            if ((y - floorTop) % 24 == 0) c = stone * 0.5f;               // drums of the column
                        }
                        else if (inY == 0 || inX == 0) c = stone * 0.55f;
                        else c = stone * (0.82f + 0.2f * Hash(bx, row, variant) + (inY == 7 ? 0.1f : 0f) + 0.05f * Hash(x, y));
                        c *= Mathf.Lerp(1f, 0.45f, (y - floorTop) / (float)(h - floorTop)); // the ceiling fades into the dark
                        if (y < floorTop + 3) c = stone * 0.3f;                                    // dark skirting
                        else if (y < floorTop + 5) c = stone * 1.1f;                          // lit ledge above it
                    }
                    else
                    {
                        // flagstones: rows get taller towards the viewer
                        var d = floorTop - y; // 1..96 from the wall
                        var rowH = 6 + d / 10;
                        var row = 0; var acc = 0;
                        while (acc + 6 + acc / 10 <= d) { acc += 6 + acc / 10; row++; }
                        var inY = d - acc;
                        var tileW = (6 + acc / 10) * 2 + 6;
                        var shift = (int)(Hash(row, 7, variant) * tileW);
                        var tx = (x + shift) / tileW;
                        var inX = (x + shift) % tileW;
                        if (inY == 0 || inX == 0) c = floorStone * 0.35f;
                        else c = floorStone * (0.78f + 0.25f * Hash(tx, row, variant) + 0.06f * Hash(x, y, 3) + (inY == 1 || inX == 1 ? 0.12f : 0f));
                        c *= Mathf.Lerp(0.85f, 1f, d / 96f);
                    }
                    // dirt of the variant
                    var n = Hash(x / 3, y / 3, variant + 11);
                    if (variant == 2 && n > 0.9f && (y < floorTop + 30)) c = Color.Lerp(c, new Color(0.25f, 0.45f, 0.18f), 0.6f);
                    if (variant == 3 && y < floorTop && n > 0.965f) c = Color.Lerp(c, new Color(0.35f, 0.05f, 0.05f), 0.55f);
                    if (variant == 4 && y < floorTop && Hash(x / 12, y / 5, 9) > 0.93f) c = Color.Lerp(c, new Color(0.2f, 0.28f, 0.4f), 0.5f);
                    if (y < floorTop && Hash(x / 4, y / 3, variant + 21) > 0.985f) c = Color.Lerp(c, new Color(0.3f, 0.03f, 0.03f), 0.6f); // old blood on the flags
                    // warm torch light and a dark vignette
                    var light = y < floorTop ? 0.72f : 0.32f; // the floor gets the torches' spill, as bright as the lit wall
                    foreach (var t in torches)
                    {
                        var dist = Vector2.Distance(new Vector2(x, y * 1.3f), new Vector2(t.x, t.y * 1.3f));
                        light += 0.85f * Mathf.Clamp01(1f - dist / 95f);
                    }
                    var lit = c * Mathf.Min(light, 1.25f);
                    lit = Color.Lerp(lit, lit * new Color(1.15f, 0.95f, 0.7f), Mathf.Clamp01(light - 0.6f));
                    var vx = Mathf.Abs(x - w / 2f) / (w / 2f);
                    lit *= 1f - 0.65f * vx * vx;
                    var gray = (lit.r + lit.g + lit.b) / 3f;
                    lit = Color.Lerp(lit, new Color(gray * 0.85f, gray * 0.85f, gray * 1.1f), 0.5f * Mathf.Clamp01(1.1f - light)); // cold, colourless dark away from the fire
                    lit = new Color(Mathf.Round(lit.r * 24) / 24, Mathf.Round(lit.g * 24) / 24, Mathf.Round(lit.b * 24) / 24, 1); // a small palette, like hand-made pixel art
                    px[y * w + x] = lit;
                }
            // torches: iron cup, wooden handle, flame
            foreach (var t in torches)
                for (var dy = -10; dy <= 10; dy++)
                    for (var dx = -3; dx <= 3; dx++)
                    {
                        int x = (int)t.x + dx, y = (int)t.y + dy;
                        Color? c = null;
                        if (dy < -2 && Mathf.Abs(dx) <= 0) c = new Color(0.35f, 0.22f, 0.12f);
                        else if (dy >= -2 && dy <= -1 && Mathf.Abs(dx) <= 2) c = new Color(0.22f, 0.22f, 0.25f);
                        else if (dy >= 0 && Mathf.Abs(dx) <= 2 - dy / 4 && dy <= 8) c = dy < 4 && Mathf.Abs(dx) <= 1 ? new Color(1f, 0.92f, 0.55f) : new Color(1f, 0.5f, 0.12f);
                        if (c.HasValue) px[y * w + x] = c.Value;
                    }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        static Sprite shadow;

        // A soft pixel ellipse that sits under every figure, trap and chest.
        public static Sprite Shadow => shadow ? shadow : shadow = MakeShadow();

        static Sprite MakeShadow()
        {
            const int w = 24, h = 8;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var dx = (x - 11.5f) / 12f;
                    var dy = (y - 3.5f) / 4f;
                    var d = dx * dx + dy * dy;
                    tex.SetPixel(x, y, new Color(0, 0, 0, d > 1f ? 0f : d > 0.55f ? 0.22f : 0.42f));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w); // one unit wide
        }

        public static SpriteRenderer AddShadow(Transform parent, Vector3 localPos, float width) =>
            Shape(parent, Shadow, Color.white, localPos, new Vector2(width, width), -2500);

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
