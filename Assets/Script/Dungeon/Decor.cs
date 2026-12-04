using UnityEngine;

namespace Dungeon
{
    // Furniture of the manager's office and Laplace's gate, drawn in code at the backdrop's scale (20 px a unit).
    public static class Decor
    {
        class Pix
        {
            public readonly int w, h;
            public readonly Color[] px;
            public Pix(int w, int h) { this.w = w; this.h = h; px = new Color[w * h]; }
            public void Set(int x, int y, Color c) { if (x >= 0 && y >= 0 && x < w && y < h) px[y * w + x] = c; }
            public void Rect(int x0, int y0, int rw, int rh, Color c) { for (var y = y0; y < y0 + rh; y++) for (var x = x0; x < x0 + rw; x++) Set(x, y, c); }
            public void Disc(float cx, float cy, float r, Color c) { for (var y = (int)(cy - r); y <= cy + r; y++) for (var x = (int)(cx - r); x <= cx + r; x++) if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) Set(x, y, c); }
            // pivot at the bottom centre, one texel = one backdrop texel
            public Sprite Sprite(float pivotY = 0f)
            {
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixels(px);
                tex.Apply();
                return UnityEngine.Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, pivotY), SpriteLib.PixelsPerUnit);
            }
        }

        static float H(int x, int y, int s = 0) { unchecked { var h = x * 374761393 + y * 668265263 + s * 982451653; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }

        static readonly Color Gold = new(0.95f, 0.75f, 0.25f), GoldDark = new(0.6f, 0.42f, 0.12f);

        static Sprite desk, column, shelf, carpet, banner, frame, gate, seal;

        // A heavy oak desk with drawers, papers, a candle, an inkwell and a red stone that glows.
        public static Sprite Desk => desk ? desk : desk = MakeDesk();
        static Sprite MakeDesk()
        {
            var p = new Pix(124, 62);
            Color dark = new(0.3f, 0.17f, 0.09f), wood = new(0.45f, 0.26f, 0.13f), top = new(0.6f, 0.36f, 0.18f), outline = new(0.12f, 0.06f, 0.03f);
            p.Rect(2, 0, 120, 34, outline);
            p.Rect(3, 1, 118, 32, wood);
            for (var x = 3; x < 121; x++) for (var y = 1; y < 33; y++) if (H(x / 2, y / 9, 3) > 0.8f) p.Set(x, y, wood * 0.9f); // grain
            foreach (var x0 in new[] { 8, 84 })
            {
                for (var k = 0; k < 3; k++)
                {
                    var y0 = 4 + k * 9;
                    p.Rect(x0, y0, 32, 8, dark);
                    p.Rect(x0 + 1, y0 + 1, 30, 6, wood * 1.08f);
                    p.Rect(x0 + 14, y0 + 3, 4, 2, Gold);
                }
            }
            p.Rect(44, 0, 36, 28, outline);         // kneehole
            p.Rect(46, 0, 32, 26, new Color(0.1f, 0.05f, 0.03f));
            p.Rect(3, 32, 118, 2, Gold);              // gold trim under the top
            p.Rect(0, 34, 124, 12, outline);
            p.Rect(1, 35, 122, 10, top);
            p.Rect(1, 44, 122, 1, top * 1.2f);
            // papers, inkwell and quill
            p.Rect(18, 38, 18, 5, new Color(0.9f, 0.86f, 0.74f));
            p.Rect(21, 40, 18, 5, new Color(0.96f, 0.93f, 0.82f));
            for (var x = 23; x < 37; x += 2) p.Set(x, 42, new Color(0.4f, 0.35f, 0.3f));
            p.Rect(44, 40, 5, 6, new Color(0.1f, 0.1f, 0.15f));
            for (var k = 0; k < 9; k++) p.Set(47 + k / 2, 46 + k, new Color(0.95f, 0.95f, 0.9f));
            // Laplace's stone on a little gold stand
            p.Rect(58, 44, 8, 2, Gold);
            p.Disc(62, 50, 4.2f, new Color(0.55f, 0.02f, 0.05f));
            p.Disc(62, 50, 3f, new Color(0.85f, 0.08f, 0.1f));
            p.Set(61, 52, new Color(1f, 0.7f, 0.7f)); p.Set(60, 51, new Color(1f, 0.5f, 0.5f));
            // books and a candle
            p.Rect(80, 40, 14, 4, new Color(0.25f, 0.1f, 0.3f)); p.Rect(81, 44, 12, 4, new Color(0.15f, 0.3f, 0.2f));
            p.Rect(104, 40, 4, 12, new Color(0.92f, 0.88f, 0.75f));
            p.Rect(103, 39, 6, 2, Gold);
            p.Rect(105, 52, 2, 4, new Color(1f, 0.55f, 0.15f));
            p.Set(105, 56, new Color(1f, 0.9f, 0.5f)); p.Set(106, 55, new Color(1f, 0.9f, 0.5f));
            return p.Sprite();
        }

        // A fluted marble column with a capital and a base.
        public static Sprite Column => column ? column : column = MakeColumn();
        static Sprite MakeColumn()
        {
            var p = new Pix(30, 128);
            Color m = new(0.78f, 0.75f, 0.72f), o = new(0.2f, 0.18f, 0.18f);
            p.Rect(0, 0, 30, 10, o); p.Rect(1, 1, 28, 8, m * 0.85f); p.Rect(1, 8, 28, 1, m);
            p.Rect(2, 10, 26, 4, o); p.Rect(3, 10, 24, 3, m * 0.92f);
            p.Rect(5, 14, 20, 100, o);
            for (var y = 14; y < 114; y++)
                for (var x = 6; x < 24; x++)
                {
                    var shade = Mathf.Lerp(1.12f, 0.62f, (x - 6) / 17f);
                    var c = m * shade;
                    if ((x - 6) % 4 == 3) c *= 0.8f;                                    // flutes
                    if (H(x + y / 3, y / 2, 7) > 0.97f) c = Color.Lerp(c, new Color(0.45f, 0.42f, 0.45f), 0.5f); // veins
                    p.Set(x, y, c);
                }
            p.Rect(2, 114, 26, 4, o); p.Rect(3, 115, 24, 2, m * 0.9f);
            p.Rect(0, 118, 30, 10, o); p.Rect(1, 119, 28, 8, m);
            p.Rect(1, 119, 28, 2, m * 0.8f);
            p.Disc(4, 123, 3, m * 0.85f); p.Disc(25, 123, 3, m * 0.85f);     // volutes
            p.Disc(4, 123, 1.2f, o); p.Disc(25, 123, 1.2f, o);
            return p.Sprite();
        }

        // A bookshelf full of ledgers and contracts.
        public static Sprite Shelf => shelf ? shelf : shelf = MakeShelf();
        static Sprite MakeShelf()
        {
            var p = new Pix(52, 90);
            Color o = new(0.1f, 0.05f, 0.03f), w = new(0.38f, 0.21f, 0.11f);
            p.Rect(0, 0, 52, 90, o);
            p.Rect(2, 2, 48, 86, w);
            p.Rect(5, 5, 42, 80, new Color(0.12f, 0.07f, 0.05f));
            var books = new[] { new Color(0.45f, 0.1f, 0.1f), new Color(0.15f, 0.25f, 0.4f), new Color(0.2f, 0.35f, 0.18f), new Color(0.35f, 0.15f, 0.4f), new Color(0.55f, 0.45f, 0.2f) };
            for (var s = 0; s < 4; s++)
            {
                var y0 = 6 + s * 20;
                p.Rect(2, y0 - 2, 48, 2, w * 1.15f);
                var x = 6;
                while (x < 45)
                {
                    var bw = 2 + (int)(H(x, s, 2) * 3);
                    var bh = 11 + (int)(H(x, s, 5) * 6);
                    if (H(x, s, 9) > 0.85f) { x += bw + 1; continue; }
                    var c = books[(int)(H(x, s, 4) * books.Length) % books.Length];
                    p.Rect(x, y0, Mathf.Min(bw, 46 - x), bh, c);
                    p.Rect(x, y0 + bh - 3, Mathf.Min(bw, 46 - x), 1, Gold * 0.8f);
                    x += bw;
                }
            }
            p.Rect(2, 84, 48, 2, w * 1.15f);
            return p.Sprite();
        }

        // A red carpet with a gold border, narrower at the back (seen in perspective).
        public static Sprite Carpet => carpet ? carpet : carpet = MakeCarpet();
        static Sprite MakeCarpet()
        {
            var p = new Pix(220, 64);
            Color red = new(0.42f, 0.05f, 0.07f), deep = new(0.28f, 0.03f, 0.05f);
            for (var y = 0; y < 64; y++)
            {
                var inset = (int)(y * 0.35f);
                for (var x = inset; x < 220 - inset; x++)
                {
                    var bx = Mathf.Min(x - inset, 219 - inset - x);
                    var by = Mathf.Min(y, 63 - y);
                    var b = Mathf.Min(bx, by);
                    Color c = b < 1 ? GoldDark : b < 3 ? Gold * 0.85f : b < 4 ? deep : red;
                    if (b >= 6)
                    {
                        var u = (x - 110) / 18f; var v = (y - 32) / 9f;
                        var d = Mathf.Abs(u - Mathf.Round(u)) + Mathf.Abs(v - Mathf.Round(v));
                        if (d < 0.18f) c = Gold * 0.7f;
                        else if (d < 0.3f) c = deep;
                    }
                    p.Set(x, y, c * (0.85f + 0.15f * y / 64f));
                }
            }
            return p.Sprite(0.5f);
        }

        // A purple banner with Laplace's burning eye.
        public static Sprite Banner => banner ? banner : banner = MakeBanner();
        static Sprite MakeBanner()
        {
            var p = new Pix(24, 60);
            Color cloth = new(0.3f, 0.08f, 0.38f);
            p.Rect(0, 56, 24, 4, GoldDark);
            for (var y = 0; y < 56; y++)
                for (var x = 2; x < 22; x++)
                {
                    if (y < 8 && Mathf.Abs(x - 11.5f) < (8 - y) * 1.3f) continue; // swallow-tail
                    var c = cloth * (x < 4 || x > 19 ? 0.7f : 1f);
                    if (x == 3 || x == 20) c = Gold * 0.8f;
                    p.Set(x, y, c);
                }
            for (var x = 5; x < 19; x++) { var dy = (int)(3.2f * Mathf.Sin((x - 5) / 13f * Mathf.PI)); p.Set(x, 34 + dy, Gold); p.Set(x, 34 - dy, Gold); }
            p.Disc(11.5f, 34, 2.2f, new Color(0.9f, 0.1f, 0.1f));
            p.Set(11, 34, Color.black);
            return p.Sprite();
        }

        // A gold picture frame; Laplace's portrait goes inside.
        public static Sprite Frame => frame ? frame : frame = MakeFrame();
        static Sprite MakeFrame()
        {
            var p = new Pix(46, 56);
            p.Rect(0, 0, 46, 56, GoldDark);
            p.Rect(1, 1, 44, 54, Gold);
            p.Rect(4, 4, 38, 48, GoldDark);
            p.Rect(5, 5, 36, 46, new Color(0.1f, 0.04f, 0.14f));
            for (var k = 0; k < 46; k += 6) { p.Set(k, 2, Gold * 1.15f); p.Set(k + 3, 53, Gold * 1.15f); }
            return p.Sprite(0.5f);
        }

        // Laplace's gate: a stone arch over two iron-bound doors.
        public static Sprite Gate => gate ? gate : gate = MakeGate();
        static Sprite MakeGate()
        {
            const int w = 84, h = 118;
            var p = new Pix(w, h);
            Color stone = new(0.3f, 0.28f, 0.32f), o = new(0.08f, 0.07f, 0.1f), wood = new(0.22f, 0.12f, 0.08f), iron = new(0.32f, 0.33f, 0.38f);
            const float cx = 41.5f, archY = 78f;
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var dx = x - cx;
                    var outerR = 42f; var innerR = 30f;
                    var inOuter = y < archY ? Mathf.Abs(dx) <= outerR : dx * dx + (y - archY) * (y - archY) <= outerR * outerR;
                    var inInner = y < archY ? Mathf.Abs(dx) <= innerR : dx * dx + (y - archY) * (y - archY) <= innerR * innerR;
                    if (!inOuter) continue;
                    Color c;
                    if (!inInner)
                    {
                        var row = y / 7; var bx = (x + (row % 2) * 6) / 12;
                        var edge = y % 7 == 0 || (x + (row % 2) * 6) % 12 == 0;
                        c = edge ? o : stone * (0.8f + 0.3f * H(bx, row, 4));
                        if (Mathf.Abs(dx) > 40.5f || (y >= archY && dx * dx + (y - archY) * (y - archY) > 40.5f * 40.5f)) c = o;
                    }
                    else
                    {
                        var plank = ((int)(dx + 30) / 6) % 2 == 0;
                        c = wood * (plank ? 1f : 0.85f) * (0.9f + 0.15f * H(x, y / 4, 8));
                        if (Mathf.Abs(dx) < 1f) c = o;                                     // the seam between the doors
                        if (y % 26 is 10 or 11 or 12) c = iron;                             // iron bands
                        if (y % 26 == 11 && ((int)dx + 40) % 6 == 0) c = iron * 1.6f;       // rivets
                        var ix = dx * dx + (y - archY) * (y - archY);
                        if (y >= archY && ix > 28.5f * 28.5f) c = o;
                        else if (y < archY && Mathf.Abs(dx) > 28.5f) c = o;
                    }
                    p.Set(x, y, c);
                }
            // ring handles
            p.Disc(36, 40, 3f, iron * 1.4f); p.Disc(36, 40, 1.6f, wood);
            p.Disc(47, 40, 3f, iron * 1.4f); p.Disc(47, 40, 1.6f, wood);
            return p.Sprite();
        }

        // One rune seal of the gate: a white glyph, tinted by its renderer.
        public static Sprite Seal => seal ? seal : seal = MakeSeal();
        static Sprite MakeSeal()
        {
            var p = new Pix(11, 11);
            for (var y = 0; y < 11; y++)
                for (var x = 0; x < 11; x++)
                {
                    var r = Mathf.Sqrt((x - 5) * (x - 5) + (y - 5) * (y - 5));
                    if (r > 4.3f && r < 5.6f || x == 5 && y > 1 && y < 9 || y == 6 && x > 2 && x < 8 || (x == 3 || x == 7) && y == 3) p.Set(x, y, Color.white);
                }
            return p.Sprite(0.5f);
        }

        // ---------- placing it ----------

        static SpriteRenderer Put(Transform arena, Sprite s, Vector3 at, int order, Color? tint = null)
        {
            var sr = SpriteLib.Shape(arena, s, tint ?? Color.white, at, Vector2.one, order);
            return sr;
        }

        static int Depth(float y) => 1000 - Mathf.RoundToInt(y * 50);

        // The manager's office: carpet, desk with the manager behind it, columns, shelves, banners and Laplace's portrait.
        public static void FurnishOffice(Transform arena)
        {
            Put(arena, Carpet, new Vector3(0, -3.3f), -4500).transform.localScale = new Vector3(0.8f, 0.75f, 1f);
            Put(arena, Desk, new Vector3(0, -2.4f), Depth(-2.4f)).transform.localScale = Vector3.one * 0.72f; // the manager shows from the waist up behind it
            SpriteLib.AddShadow(arena, new Vector3(0, -2.4f), 4.8f).sortingOrder = -2600;
            foreach (var x in new[] { -4.6f, 4.6f })
            {
                Put(arena, Column, new Vector3(x, -1.3f), Depth(-1.3f));
                SpriteLib.AddShadow(arena, new Vector3(x, -1.3f), 1.9f).sortingOrder = -2600;
            }
            foreach (var x in new[] { -7f, 7f }) Put(arena, Shelf, new Vector3(x, -0.75f), Depth(-0.75f), new Color(0.85f, 0.85f, 0.85f));
            foreach (var x in new[] { -2.3f, 2.3f }) Put(arena, Banner, new Vector3(x, 0.6f), -4400);
            Put(arena, Frame, new Vector3(0, 3.9f), -4400);
            var face = SpriteLib.Clip("Laplace", "Idle");
            if (face != null) Put(arena, face[0], new Vector3(0, 3.75f), -4390).transform.localScale = Vector3.one * 0.95f;
        }
    }

    // Laplace's gate at the back of the antechamber: its seals are the manager's lives.
    public class LaplaceGate : MonoBehaviour
    {
        public static LaplaceGate I;
        SpriteRenderer glow, ward, doors;
        readonly SpriteRenderer[] seals = new SpriteRenderer[6];
        float flash;
        public static readonly Vector3 At = new(4.6f, -0.75f);

        public static void Spawn(Transform arena)
        {
            var go = new GameObject("LaplaceGate");
            go.transform.SetParent(arena, false);
            go.transform.localPosition = At;
            I = go.AddComponent<LaplaceGate>();
            I.glow = SpriteLib.Shape(go.transform, UiArt.Glow, new Color(0.6f, 0.2f, 1f, 0.4f), new Vector3(0, 2.6f), new Vector2(8f, 8f), -4450);
            I.doors = SpriteLib.Shape(go.transform, Decor.Gate, Color.white, Vector3.zero, Vector2.one, -4400);
            I.ward = SpriteLib.Shape(go.transform, SpriteLib.Circle, new Color(0.7f, 0.4f, 1f, 0f), new Vector3(0, 2.4f), new Vector2(4.8f, 6f), -4390);
            for (var i = 0; i < I.seals.Length; i++)
            {
                var a = Mathf.Lerp(150f, 30f, i / 5f) * Mathf.Deg2Rad;  // along the arch
                I.seals[i] = SpriteLib.Shape(go.transform, Decor.Seal, Color.white, new Vector3(Mathf.Cos(a) * 1.8f, 3.9f + Mathf.Sin(a) * 1.8f), Vector2.one, -4380);
            }
        }

        public static void Hit() { if (I) I.flash = 1f; }
        public static void Spark() { if (I) I.flash = Mathf.Max(I.flash, 0.35f); } // the ward shrugs off a blow

        void Update()
        {
            var g = DungeonGame.I;
            if (!g) return;
            var t = Time.unscaledTime;
            flash = Mathf.MoveTowards(flash, 0, Time.deltaTime * 1.5f);
            for (var i = 0; i < seals.Length; i++)
            {
                seals[i].gameObject.SetActive(i < Mathf.Max(g.lives, 3));
                seals[i].color = i < g.lives
                    ? Color.Lerp(new Color(0.75f, 0.45f, 1f), Color.white, 0.3f + 0.3f * Mathf.Sin(t * 3f + i))
                    : new Color(0.2f, 0.15f, 0.2f);   // a broken seal stays dark
            }
            glow.color = new Color(0.6f, 0.2f, 1f, 0.25f + 0.1f * Mathf.Sin(t * 2f) + 0.6f * flash);
            ward.color = new Color(0.75f, 0.5f, 1f, g.GateWarded ? 0.08f + 0.04f * Mathf.Sin(t * 6f) : 0f) + new Color(0, 0, 0, 0.25f * flash);
            doors.color = Color.Lerp(Color.white, new Color(1f, 0.6f, 1f), flash);
        }
    }
}
