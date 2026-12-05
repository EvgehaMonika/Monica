using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace Dungeon
{
    // Straight thick lines between points given in 0..1 of the rect: the corridors of the blueprint.
    public class Lines : MaskableGraphic
    {
        public readonly List<(Vector2 a, Vector2 b)> segs = new();
        public float width = 6f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            foreach (var (a, b) in segs)
            {
                var p0 = new Vector2(r.xMin + a.x * r.width, r.yMin + a.y * r.height);
                var p1 = new Vector2(r.xMin + b.x * r.width, r.yMin + b.y * r.height);
                var n = (p1 - p0).normalized;
                p0 -= n * (width / 2f); // square caps: elbows of a corridor join without notches
                p1 += n * (width / 2f);
                var side = new Vector2(-n.y, n.x) * (width / 2f);
                var i = vh.currentVertCount;
                foreach (var p in new[] { p0 - side, p0 + side, p1 + side, p1 - side })
                {
                    var v = UIVertex.simpleVert;
                    v.position = p;
                    v.color = color;
                    vh.AddVert(v);
                }
                vh.AddTriangle(i, i + 1, i + 2);
                vh.AddTriangle(i, i + 2, i + 3);
            }
        }
    }

    // Builds and drives all screens: top bar, blueprint, room view, hand of cards, log and the modal windows.
    public class DungeonUI : MonoBehaviour
    {
        static readonly Vector2 RoomSize = new(0.16f, 0.13f);
        static readonly Color Ink = new(0.27f, 0.15f, 0.06f);          // sepia ink of the old map
        static readonly Color Paper = new(0.82f, 0.73f, 0.56f);        // the map's parchment
        static readonly Color Gold = new(1f, 0.82f, 0.45f);            // titles and headers on stone
        static readonly Color Parchment = new(0.96f, 0.9f, 0.78f);     // text on buttons
        static readonly Color StoneTint = new(0.25f, 0.22f, 0.22f);    // brick panels
        static readonly Color StoneDeep = new(0.15f, 0.13f, 0.13f);     // panels that hold a lot of text
        static readonly Color Gray = new(0.25f, 0.25f, 0.28f);

        enum Modal { None, Trader, Incubator, Auction, GameOver, City, Casino }

        DungeonGame g;
        Font font;
        Camera cam;
        RectTransform canvas, blueprint, roomView, handRow, modal, modalContent, markerLayer;
        RawImage grid;
        Text logText, roomInfo, pauseLabel, pausedBanner, modalTitle, nextPartyText, orderText, toastText, expandLabel;
        Button modalClose, expandBtn, wrathBtn, traderBtn, speedBtn;
        GameObject pauseOverlay;
        Text wrathLabel, darkLabel, summonLabel, caveLabel;
        Button darkBtn, summonBtn, caveBtn;
        GameObject toastPanel;
        float toastUntil, shake;

        public Room Viewing => viewing;
        public static bool SkipMenu;
        public static string PendingName;
        bool introPending;
        GameObject intro;
        Text introText;
        Image introLaplace, introAura, introHero;
        Sprite[] heroFrames;
        Sprite[] laplaceFrames;
        (string text, bool laplace)[] introLines;
        int introStep;
        float introStart; // a new game was asked for: the scene reloads (so mode and difficulty apply) and starts with this name

        GameObject menu, help, researchPanel, achievePanel, speech, tooltip, ghost;
        bool started;
        Text researchText, achieveText, tooltipText, speechText, ghostText, slotLabel;
        Image speechPortrait;
        Sprite[] speechFrames;
        float speakUntil;
        int dragCard = -1;
        RectTransform researchList, minimap;
        readonly List<(Room r, Image img)> miniRooms = new();
        readonly List<Image> miniDots = new();
        readonly Dictionary<GameObject, Card> cardTips = new();
        readonly List<(Image img, Sprite[] frames)> handIcons = new();
        readonly Dictionary<string, (RectTransform rt, Text value)> statCells = new();
        readonly Dictionary<GameObject, string> statTips = new();
        readonly List<RectTransform> handCards = new();
        RectTransform backButton;

        // A newcomer's line with its animated portrait, over the room view and the map.
        public void Speak(string folder, string who, string text)
        {
            speechFrames = SpriteLib.Face(folder);
            speechText.text = $"<color=#ffd84a><b>{who}</b></color>\n«{text}»";
            speakUntil = Time.unscaledTime + 7f;
        }

        public void Toast(string msg)
        {
            toastText.text = msg;
            toastUntil = Time.unscaledTime + 6f;
        }

        public void Shake(float amount) => shake = Mathf.Max(shake, amount);
        Modal open;
        Room viewing;
        readonly List<(Room r, Outline outline, Text label, CanvasGroup group)> roomWidgets = new();
        readonly Dictionary<Room, float> roomFlash = new();
        Lines[] tunnels;

        public void FlashRoom(Room r) => roomFlash[r] = Time.unscaledTime + 0.6f;
        readonly List<Image> markers = new();
        readonly List<(IncubatorSlot slot, Text text, RectTransform fill, Image portrait)> incubRows = new();
        readonly List<(Image img, Sprite[] frames)> portraits = new();

        public void Init(DungeonGame game)
        {
            g = game;
            font = PixelText.Font;
            cam = Camera.main;
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;

            if (!FindAnyObjectByType<EventSystem>())
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }

            var cgo = new GameObject("DungeonCanvas");
            var c = cgo.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            cgo.AddComponent<GraphicRaycaster>();
            canvas = (RectTransform)cgo.transform;

            BuildBlueprint();
            BuildRoomView();
            BuildTopBar();
            BuildHand();
            BuildModal();
            BuildMenu();
            g.Changed += Refresh;
            ShowBlueprint();
            started = SkipMenu;
            SkipMenu = false;
            if (PendingName != null)
            {
                g.managerName = PendingName;
                PendingName = null;
                introPending = true;
            }
            ShowMenu(!started);
            if (introPending) BuildIntro();
            GameSettings.Apply();
        }

        // ---------- building blocks ----------

        RectTransform Box(Transform parent, string name, Vector2 min, Vector2 max)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        Image Panel(Transform parent, string name, Color color, Vector2 min, Vector2 max)
        {
            var img = Box(parent, name, min, max).gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        Text Label(Transform parent, string s, int size, Color color, TextAnchor anchor, Vector2 min, Vector2 max)
        {
            var t = Box(parent, "Text", min, max).gameObject.AddComponent<PixelText>();
            t.font = font;
            t.text = s;
            t.fontSize = PixelText.Px(size);
            t.color = color;
            t.alignment = anchor;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        // A carved stone block in the button's colour: bevel, rivets, lit on hover, sunk when pressed.
        Button Btn(Transform parent, string s, Color color, Action click, Vector2 min, Vector2 max, int size = 24)
        {
            var tint = Color.Lerp(color, new Color(0.36f, 0.31f, 0.27f), 0.25f) * 1.75f; // the stone art is mid-grey: lift the colour back
            tint.a = 1f;
            var img = Panel(parent, s, tint, min, max);
            img.sprite = UiArt.Button;
            img.type = Image.Type.Sliced;
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.normalColor = new Color(0.86f, 0.86f, 0.86f);
            cb.highlightedColor = Color.white;
            cb.selectedColor = new Color(0.86f, 0.86f, 0.86f);
            cb.pressedColor = new Color(0.62f, 0.6f, 0.58f);
            cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.85f);
            b.colors = cb;
            b.onClick.AddListener(() => click());
            var label = Label(img.transform, s, size, Parchment, TextAnchor.MiddleCenter, new Vector2(0.06f, 0.04f), new Vector2(0.94f, 0.96f));
            var sh = label.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.85f);
            sh.effectDistance = new Vector2(2, -2);
            return b;
        }

        // A panel of dungeon bricks in a bronze frame with corner studs.
        Image Framed(Transform parent, string name, Color tint, Vector2 min, Vector2 max)
        {
            var bg = Panel(parent, name, tint, min, max);
            bg.sprite = UiArt.Bricks;
            bg.type = Image.Type.Tiled;
            bg.pixelsPerUnitMultiplier = 0.5f;
            var frame = Box(bg.transform, "Frame", Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            frame.sprite = UiArt.Frame;
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = 0.8f;
            frame.raycastTarget = false;
            return bg;
        }

        // A burning torch on the wall with a soft glow around it.
        void Torch(Transform parent, Vector2 center, float height)
        {
            var glow = Panel(parent, "TorchGlow", new Color(1f, 0.55f, 0.15f, 0.2f), center, center);
            glow.sprite = UiArt.Glow;
            glow.raycastTarget = false;
            glow.rectTransform.sizeDelta = new Vector2(height * 2.4f, height * 2.4f);
            glow.rectTransform.anchoredPosition = new Vector2(0, height * 0.25f);
            var t = Panel(parent, "Torch", Color.white, center, center);
            t.sprite = UiArt.Torch[0];
            t.raycastTarget = false;
            t.rectTransform.sizeDelta = new Vector2(height / 2f, height);
            t.gameObject.AddComponent<TorchFlicker>().glow = glow;
        }

        // Colour of the name stripe on top of a room box.
        static Color RoomColor(RoomType t) => t switch
        {
            RoomType.Monster => new Color(0.62f, 0.16f, 0.16f),
            RoomType.Treasure => new Color(0.66f, 0.5f, 0.1f),
            RoomType.Boss => new Color(0.3f, 0.05f, 0.14f),
            RoomType.Vault => new Color(0.36f, 0.2f, 0.45f),
            _ => new Color(0.1f, 0.45f, 0.52f),
        };

        Lines CorridorLines(string name, float width, Color color)
        {
            var go = Box(blueprint, name, Vector2.zero, Vector2.one).gameObject;
            go.AddComponent<CanvasRenderer>(); // not added for us when the Graphic lives in a file of another name
            var l = go.AddComponent<Lines>();
            l.width = width;
            l.color = color;
            l.raycastTarget = false;
            return l;
        }

        // Corridor between two rooms on the blueprint, from centre to centre: down out of the upper room,
        // across, and down into the lower one; rooms on one level are joined straight across.
        readonly Dictionary<(int, int), List<Vector2>> paths = new();

        List<Vector2> Path(int from, int to)
        {
            if (paths.TryGetValue((from, to), out var cached)) return cached;
            Vector2 a = g.rooms[from].pos, b = g.rooms[to].pos;
            List<Vector2> p;
            if (Mathf.Abs(a.y - b.y) < 0.001f) p = new List<Vector2> { a, b };
            else if (a.y < b.y) { p = new List<Vector2>(Path(to, from)); p.Reverse(); }
            else
            {
                var mid = (a.y - RoomSize.y / 2 + b.y + RoomSize.y / 2) / 2;
                p = new List<Vector2> { a, new(a.x, mid), new(b.x, mid), b };
            }
            return paths[(from, to)] = p;
        }

        // Point at share t of the corridor's length (x and y weighted by the blueprint's on-screen proportions).
        Vector2 Along(List<Vector2> p, float t)
        {
            var aspect = new Vector2(blueprint.rect.width, blueprint.rect.height);
            var total = 0f;
            for (var i = 1; i < p.Count; i++) total += Vector2.Scale(p[i] - p[i - 1], aspect).magnitude;
            var left = Mathf.Clamp01(t) * total;
            for (var i = 1; i < p.Count; i++)
            {
                var len = Vector2.Scale(p[i] - p[i - 1], aspect).magnitude;
                if (left <= len && len > 0) return Vector2.Lerp(p[i - 1], p[i], left / len);
                left -= len;
            }
            return p[p.Count - 1];
        }

        // Old parchment: blotchy yellowed paper, dark burnt edges, a few stains and fold lines. Pixel-sized like the rest of the game.
        static Texture2D ParchmentTexture()
        {
            const int w = 384, h = 172;
            var tex = new Texture2D(w, h) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var px = new Color[w * h];
            float N(float x, float y, float s) => Mathf.PerlinNoise(x / s + 31.7f, y / s + 11.3f);
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var blot = N(x, y, 22f) * 0.6f + N(x, y, 7f) * 0.3f + N(x, y, 2.5f) * 0.1f;
                    var c = Color.Lerp(new Color(0.6f, 0.49f, 0.33f), new Color(0.82f, 0.72f, 0.54f), blot);
                    if (N(x + 900, y + 300, 9f) > 0.85f) c = Color.Lerp(c, new Color(0.4f, 0.08f, 0.05f), 0.45f); // dried blood
                    var stain = N(x + 500, y, 30f);
                    if (stain > 0.72f) c *= 0.88f;                                       // tea stains
                    if (x == w / 3 || x == 2 * w / 3 || y == h / 2) c *= 0.93f;          // fold lines
                    var ex = Mathf.Min(x, w - 1 - x) + N(x, y, 4f) * 6f;
                    var ey = Mathf.Min(y, h - 1 - y) + N(x + 99, y, 4f) * 6f;
                    var edge = Mathf.Min(ex, ey);
                    if (edge < 3f) c = new Color(0.22f, 0.12f, 0.05f);                  // burnt rim
                    else if (edge < 10f) c = Color.Lerp(new Color(0.45f, 0.28f, 0.12f), c, (edge - 3f) / 7f);
                    c = new Color(Mathf.Round(c.r * 32) / 32, Mathf.Round(c.g * 32) / 32, Mathf.Round(c.b * 32) / 32, 1);
                    px[y * w + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        // A compass rose in sepia ink: a four-point star with a ring and N on top.
        static Texture2D CompassTexture()
        {
            const int n = 48;
            var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var ink = new Color(0.27f, 0.15f, 0.06f, 0.85f);
            var red = new Color(0.6f, 0.12f, 0.08f, 0.85f);
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    float dx = x - 23.5f, dy = y - 21.5f;
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    var c = Color.clear;
                    if (d > 15f && d < 16.5f) c = ink;
                    var ax = Mathf.Abs(dx); var ay = Mathf.Abs(dy);
                    if (ax + ay * 0.22f < 3.2f - ay * 0.08f && ay < 19f) c = dy > 0 ? red : ink;  // north-south needle
                    if (ay + ax * 0.22f < 3.2f - ax * 0.08f && ax < 19f) c = ink;                  // east-west
                    // the letter N above
                    int lx = x - 21, ly = y - 42;
                    if (ly >= 0 && ly < 6 && lx >= 0 && lx < 5 && (lx == 0 || lx == 4 || lx == (5 - ly) * 4 / 5)) c = ink;
                    tex.SetPixel(x, y, c);
                }
            tex.Apply();
            return tex;
        }

        static Texture2D VignetteTexture(float strength)
        {
            const int n = 64;
            var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var d = new Vector2(x / (n - 1f) - 0.5f, y / (n - 1f) - 0.5f).magnitude * 2f;
                    px[y * n + x] = new Color(0.06f, 0.02f, 0.02f, Mathf.SmoothStep(0.6f, 1.45f, d) * strength);
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        // ---------- screens ----------

        void BuildTopBar()
        {
            var bar = Framed(canvas, "TopBar", StoneTint, new Vector2(0, 0.94f), Vector2.one).transform;
            // One cell per number: an icon and its value; hover a cell for what it means.
            var ids = new[] { "coin", "skull", "hourglass", "sun", "star", "chest", "scroll", "seal", "cage", "bag", "sword" };
            for (var i = 0; i < ids.Length; i++)
            {
                var x0 = 0.006f + i * 0.0499f;
                var cell = Panel(bar, "Stat_" + ids[i], new Color(0, 0, 0, 0.18f), new Vector2(x0, 0.14f), new Vector2(x0 + 0.0475f, 0.86f));
                var icon = Panel(cell.transform, "Icon", Color.white, new Vector2(0.04f, 0.1f), new Vector2(0.4f, 0.9f));
                icon.sprite = Icons.Get(ids[i]);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                var value = Label(cell.transform, "", 19, Parchment, TextAnchor.MiddleLeft, new Vector2(0.42f, 0f), new Vector2(1.05f, 1f));
                value.fontStyle = FontStyle.Bold;
                value.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.9f);
                statCells[ids[i]] = (cell.rectTransform, value);
                statTips[cell.gameObject] = ids[i];
            }
            speedBtn = Btn(bar, $"×{GameSettings.Speed}", new Color(0.3f, 0.32f, 0.36f), CycleSpeed, new Vector2(0.56f, 0.1f), new Vector2(0.6f, 0.9f), 20);
            topSpeedLabel = speedBtn.GetComponentInChildren<Text>();
            Btn(bar, "Меню", new Color(0.25f, 0.25f, 0.3f), () => ShowMenu(true), new Vector2(0.605f, 0.1f), new Vector2(0.665f, 0.9f), 20);
            traderBtn = Btn(bar, "Торговец", new Color(0.45f, 0.3f, 0.12f), () => OpenModal(Modal.Trader), new Vector2(0.67f, 0.1f), new Vector2(0.77f, 0.9f));
            Btn(bar, "Инкубатор", new Color(0.2f, 0.36f, 0.18f), () => OpenModal(Modal.Incubator), new Vector2(0.78f, 0.1f), new Vector2(0.88f, 0.9f));
            pauseLabel = Btn(bar, "Пауза", new Color(0.25f, 0.27f, 0.42f), TogglePause, new Vector2(0.89f, 0.1f), new Vector2(0.99f, 0.9f)).GetComponentInChildren<Text>();
        }

        void BuildBlueprint()
        {
            blueprint = Panel(canvas, "Blueprint", new Color(0.16f, 0.1f, 0.05f, 1f), new Vector2(0, 0.14f), new Vector2(1, 0.94f)).rectTransform;
            grid = Box(blueprint, "Parchment", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            grid.texture = ParchmentTexture();
            grid.raycastTarget = false;
            var vignette = Box(blueprint, "Vignette", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            vignette.texture = VignetteTexture(0.5f);
            vignette.raycastTarget = false;

            // Ground levels: a dashed line between floors and the floor number on the left.
            var faint = new Color(Ink.r, Ink.g, Ink.b, 0.22f);
            Panel(blueprint, "Surface", new Color(Ink.r, Ink.g, Ink.b, 0.6f), new Vector2(0.01f, 0.935f), new Vector2(0.99f, 0.938f)).raycastTarget = false;
            float[] floors = { 0.86f, 0.68f, 0.49f, 0.30f, 0.11f };
            string[] numerals = { "I", "II", "III", "IV", "V" };
            for (var i = 0; i < floors.Length; i++)
            {
                Label(blueprint, $"ЯРУС\n{numerals[i]}", 20, Ink, TextAnchor.MiddleCenter,
                    new Vector2(0.022f, floors[i] - 0.05f), new Vector2(0.078f, floors[i] + 0.05f)); // clear of the burnt rim
                if (i == 0) continue;
                var y = (floors[i - 1] + floors[i]) / 2f;
                for (var x = 0.08f; x < 0.975f; x += 0.02f)
                    Panel(blueprint, "Dash", faint, new Vector2(x, y), new Vector2(x + 0.01f, y + 0.002f)).raycastTarget = false;
            }

            // Corridors as tunnels: a wide dim body with a bright centre line, bending at right angles.
            // Corridors drawn the old way: two ink walls with the paper showing between them.
            var tunnel = CorridorLines("Tunnels", 14f, new Color(0.85f, 0.74f, 0.53f, 1f));
            var wall = CorridorLines("TunnelWalls", 20f, new Color(Ink.r, Ink.g, Ink.b, 0.9f));
            var core = CorridorLines("TunnelCore", 2f, new Color(Ink.r, Ink.g, Ink.b, 0.25f));
            wall.transform.SetSiblingIndex(tunnel.transform.GetSiblingIndex()); // walls under the dark body
            tunnels = new[] { wall, tunnel, core };
            RebuildTunnels();

            Label(blueprint, "~ КАРТА ПОДЗЕМЕЛЬЯ ~", 30, Ink, TextAnchor.MiddleCenter, new Vector2(0.3f, 0.94f), new Vector2(0.7f, 1f)).fontStyle = FontStyle.BoldAndItalic;
            var plate = Panel(blueprint, "LegendPlate", new Color(0.97f, 0.92f, 0.78f), new Vector2(0.705f, 0.948f), new Vector2(0.965f, 0.99f));
            plate.raycastTarget = false;
            var po = plate.gameObject.AddComponent<Outline>();
            po.effectColor = Ink;
            po.effectDistance = new Vector2(2, -2);
            Label(plate.transform, "<color=#c0281e>●</color> авантюристы  <color=#b07a00>●</color> бегут  <color=#2a7a2a>●</color> монстры", 20,
                Ink, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
            var rose = Box(blueprint, "Compass", new Vector2(0.925f, 0.02f), new Vector2(0.925f, 0.02f)).gameObject.AddComponent<RawImage>();
            rose.texture = CompassTexture();
            rose.raycastTarget = false;
            rose.rectTransform.pivot = Vector2.zero;
            rose.rectTransform.sizeDelta = new Vector2(120, 120);

            foreach (var r in g.rooms)
            {
                var room = r;
                var bg = Panel(blueprint, r.name, new Color(0.96f, 0.9f, 0.74f, 1f), r.pos - RoomSize / 2, r.pos + RoomSize / 2);
                var outline = bg.gameObject.AddComponent<Outline>();
                outline.effectColor = Ink;
                outline.effectDistance = new Vector2(2, -2);
                var b = bg.gameObject.AddComponent<Button>();
                b.targetGraphic = bg;
                b.onClick.AddListener(() => { if (room.locked) g.BuildRoom(room); else ShowRoom(room); });
                var stripe = Panel(bg.transform, "Stripe", Color.Lerp(RoomColor(r.type), Paper, 0.25f), new Vector2(0, 0.74f), Vector2.one);
                stripe.raycastTarget = false;
                Label(stripe.transform, r.name, 17, Paper, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one).fontStyle = FontStyle.Bold;
                var label = Label(bg.transform, "", 14, Ink, TextAnchor.UpperCenter, new Vector2(0.03f, 0.4f), new Vector2(0.97f, 0.72f));
                roomWidgets.Add((r, outline, label, bg.gameObject.AddComponent<CanvasGroup>()));
            }
            markerLayer = Box(blueprint, "Markers", Vector2.zero, Vector2.one);

            // Who comes next: lets the player prepare the right monsters and traps.
            // A scrap of paper pinned to the map: the scouts' note on who comes next.
            var next = Panel(blueprint, "NextParty", new Color(0.97f, 0.92f, 0.78f), new Vector2(0.03f, 0.03f), new Vector2(0.29f, 0.225f));
            next.raycastTarget = false;
            var nOut = next.gameObject.AddComponent<Outline>();
            nOut.effectColor = Ink;
            nOut.effectDistance = new Vector2(2, -2);
            next.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(5, -5);
            // on a paper plate like the legend: the burnt rim under it would swallow the text
            var orderPlate = Panel(blueprint, "OrderPlate", new Color(0.97f, 0.92f, 0.78f), new Vector2(0.035f, 0.93f), new Vector2(0.262f, 0.99f)); // left of the toast, above the old well
            orderPlate.raycastTarget = false;
            var op = orderPlate.gameObject.AddComponent<Outline>();
            op.effectColor = Ink;
            op.effectDistance = new Vector2(2, -2);
            orderText = Label(orderPlate.transform, "", 20, Ink, TextAnchor.MiddleCenter, new Vector2(0.03f, 0f), new Vector2(0.97f, 1f));
            orderText.lineSpacing = 0.85f;
            nextPartyText = Label(next.transform, "", 15, Ink, TextAnchor.UpperLeft, new Vector2(0.06f, 0.08f), new Vector2(0.95f, 0.92f));
            var bf = Box(blueprint, "BlueprintFrame", Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            bf.sprite = UiArt.Frame;
            bf.type = Image.Type.Sliced;
            bf.raycastTarget = false;
        }

        public void RebuildTunnels()
        {
            foreach (var l in tunnels) l.segs.Clear();
            foreach (var r in g.rooms)
            {
                if (r.locked) continue;
                foreach (var n in r.next)
                {
                    var p = Path(r.index, n);
                    for (var i = 1; i < p.Count; i++)
                        foreach (var l in tunnels) l.segs.Add((p[i - 1], p[i]));
                }
            }
            foreach (var l in tunnels) l.SetVerticesDirty();
        }

        const float SideBar = 0.305f;

        void BuildRoomView()
        {
            roomView = Box(canvas, "RoomView", new Vector2(0, 0.14f), new Vector2(1, 0.94f));
            // A column of its own on the left: the room is drawn to the right of it (see PlaceCamera), nothing covers the fight.
            var side = Panel(roomView, "Sidebar", new Color(0.3f, 0.26f, 0.25f), Vector2.zero, new Vector2(SideBar, 1f));
            side.sprite = UiArt.Bricks;
            side.type = Image.Type.Tiled;
            side.pixelsPerUnitMultiplier = 0.35f;
            var info = Framed(roomView, "Info", new Color(0.22f, 0.2f, 0.19f, 0.95f), new Vector2(0.005f, 0.3f), new Vector2(SideBar - 0.005f, 0.995f));
            backButton = (RectTransform)Btn(info.transform, "← К чертежу", new Color(0.22f, 0.3f, 0.42f), ShowBlueprint, new Vector2(0.05f, 0.85f), new Vector2(0.62f, 0.96f), 22).transform;
            roomInfo = Label(info.transform, "", 18, Parchment, TextAnchor.UpperLeft, new Vector2(0.06f, 0.04f), new Vector2(0.95f, 0.83f));
            expandBtn = Btn(roomView, "", new Color(0.2f, 0.35f, 0.25f), () => g.Expand(viewing), new Vector2(0.005f, 0.21f), new Vector2(SideBar - 0.005f, 0.29f), 18);
            expandLabel = expandBtn.GetComponentInChildren<Text>();
            wrathBtn = Btn(roomView, "", new Color(0.55f, 0.1f, 0.1f), () => g.BossWrath(viewing), new Vector2(0.005f, 0.12f), new Vector2(SideBar - 0.005f, 0.2f), 18);
            wrathLabel = wrathBtn.GetComponentInChildren<Text>();
            darkBtn = Btn(roomView, "", new Color(0.25f, 0.12f, 0.4f), () => g.Darkness(viewing), new Vector2(0.005f, 0.015f), new Vector2(0.1f, 0.11f), 15);
            summonBtn = Btn(roomView, "", new Color(0.15f, 0.3f, 0.4f), () => g.SummonGuard(viewing), new Vector2(0.105f, 0.015f), new Vector2(0.2f, 0.11f), 15);
            caveBtn = Btn(roomView, "", new Color(0.4f, 0.3f, 0.15f), () => g.CaveIn(viewing), new Vector2(0.205f, 0.015f), new Vector2(SideBar - 0.005f, 0.11f), 15);
            darkLabel = darkBtn.GetComponentInChildren<Text>();
            summonLabel = summonBtn.GetComponentInChildren<Text>();
            caveLabel = caveBtn.GetComponentInChildren<Text>();
            Label(roomView, "Выберите карту внизу и нажмите на светящуюся ячейку (ловушку — в любое место пола).\nНажмите на поставленное, чтобы забрать обратно в руку.", 18,
                new Color(1, 1, 1, 0.9f), TextAnchor.UpperRight, new Vector2(0.4f, 0.9f), new Vector2(0.995f, 0.995f)).gameObject.AddComponent<Shadow>();

            // A small copy of the map: rooms in battle blink, a click jumps there.
            var mm = Panel(roomView, "Minimap", Color.white, new Vector2(0.855f, 0.6f), new Vector2(0.995f, 0.88f));
            mm.sprite = null;
            var paper = Box(mm.transform, "Paper", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            paper.texture = ParchmentTexture();
            paper.raycastTarget = false;
            minimap = mm.rectTransform;
            var mf = Box(mm.transform, "Frame", Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            mf.sprite = UiArt.Frame;
            mf.type = Image.Type.Sliced;
            mf.pixelsPerUnitMultiplier = 1.4f;
            mf.raycastTarget = false;
            foreach (var r in g.rooms)
            {
                var room = r;
                var c = new Vector2(0.08f + r.pos.x * 0.84f, 0.06f + r.pos.y * 0.84f);
                var cell = Panel(mm.transform, r.name, Paper, c - new Vector2(0.075f, 0.045f), c + new Vector2(0.075f, 0.045f));
                cell.gameObject.AddComponent<Outline>().effectColor = Ink;
                var b = cell.gameObject.AddComponent<Button>();
                b.targetGraphic = cell;
                b.onClick.AddListener(() => { if (!room.locked) ShowRoom(room); });
                miniRooms.Add((r, cell));
            }
        }

        void BuildHand()
        {
            var bar = Framed(canvas, "Hand", StoneTint, Vector2.zero, new Vector2(0.72f, 0.14f));
            handRow = Box(bar.transform, "Cards", Vector2.zero, Vector2.one);
            var hl = handRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 5;
            hl.padding = new RectOffset(18, 18, 16, 16);
            hl.childControlWidth = hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = true;
            hl.childAlignment = TextAnchor.MiddleLeft;

            var logBg = Framed(canvas, "Log", StoneDeep, new Vector2(0.72f, 0), new Vector2(1, 0.14f));
            logBg.gameObject.AddComponent<RectMask2D>().padding = new Vector4(0, 12, 0, 12); // older lines scroll away under the frame
            logText = Label(logBg.transform, "", 14, Parchment, TextAnchor.LowerLeft, new Vector2(0.05f, 0.1f), new Vector2(0.96f, 0.92f));

            // While paused only the incubator works: this veil swallows every click below the top bar.
            // Speech of newcomers, the hover tooltip and the card being dragged: above the room and the hand.
            var sp = Framed(canvas, "Speech", new Color(0.3f, 0.26f, 0.22f, 0.97f), new Vector2(0.31f, 0.75f), new Vector2(0.69f, 0.875f));
            sp.raycastTarget = false;
            speech = sp.gameObject;
            speechPortrait = Panel(sp.transform, "Portrait", Color.white, new Vector2(0.02f, 0.06f), new Vector2(0.2f, 0.94f));
            speechPortrait.preserveAspect = true;
            speechPortrait.raycastTarget = false;
            speechText = Label(sp.transform, "", 19, Parchment, TextAnchor.MiddleLeft, new Vector2(0.22f, 0.08f), new Vector2(0.96f, 0.92f));
            speech.SetActive(false);
            var tip = Framed(canvas, "Tooltip", new Color(0.2f, 0.18f, 0.17f, 0.97f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            tip.raycastTarget = false;
            tip.rectTransform.pivot = new Vector2(0, 1);
            tip.rectTransform.sizeDelta = new Vector2(340, 150);
            tooltip = tip.gameObject;
            tooltipText = Label(tip.transform, "", 16, Parchment, TextAnchor.UpperLeft, new Vector2(0.07f, 0.08f), new Vector2(0.94f, 0.9f));
            tooltip.SetActive(false);
            var gh = Panel(canvas, "DragGhost", new Color(1f, 0.9f, 0.5f, 0.85f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            gh.sprite = UiArt.Button;
            gh.type = Image.Type.Sliced;
            gh.raycastTarget = false;
            gh.rectTransform.sizeDelta = new Vector2(120, 70);
            ghost = gh.gameObject;
            ghostText = Label(gh.transform, "", 14, Color.black, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f));
            ghost.SetActive(false);

            var veil = Panel(canvas, "PauseOverlay", new Color(0.02f, 0.01f, 0.01f, 0.8f), Vector2.zero, new Vector2(1, 0.94f));
            pauseOverlay = veil.gameObject;
            pausedBanner = Label(veil.transform, "ПАУЗА\n<size=26>Подземелье замерло. Можно только заготовить монстров в Инкубаторе.</size>", 96, Gold, TextAnchor.MiddleCenter, new Vector2(0.15f, 0.35f), new Vector2(0.85f, 0.65f));
            pausedBanner.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(3, -3);
            pauseOverlay.SetActive(false);
            var toast = Framed(canvas, "Toast", new Color(0.42f, 0.33f, 0.22f, 0.97f), new Vector2(0.27f, 0.882f), new Vector2(0.73f, 0.942f));
            toast.raycastTarget = false;
            toastText = Label(toast.transform, "", 19, new Color(1f, 0.92f, 0.6f), TextAnchor.MiddleCenter, new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f));
            toastText.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.9f);
            toastPanel = toast.gameObject;
            BuildGuide();
        }

        void BuildModal()
        {
            var m = Framed(canvas, "Modal", StoneDeep, new Vector2(0.18f, 0.08f), new Vector2(0.82f, 0.92f));
            modal = m.rectTransform;
            modalTitle = Label(modal, "", 34, Gold, TextAnchor.MiddleCenter, new Vector2(0.02f, 0.92f), new Vector2(0.8f, 0.99f));
            modalClose = Btn(modal, "Закрыть", new Color(0.35f, 0.1f, 0.1f), CloseModal, new Vector2(0.82f, 0.93f), new Vector2(0.98f, 0.99f), 22);

            modalTitle.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);
            var view = Box(modal, "Viewport", new Vector2(0.025f, 0.03f), new Vector2(0.975f, 0.91f));
            view.gameObject.AddComponent<RectMask2D>();
            view.gameObject.AddComponent<Image>().color = Color.clear; // something for the scroll wheel to hit
            modalContent = Box(view, "Content", new Vector2(0, 1), Vector2.one);
            modalContent.pivot = new Vector2(0.5f, 1);
            var vl = modalContent.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 6;
            vl.padding = new RectOffset(8, 8, 8, 8);
            vl.childControlHeight = vl.childControlWidth = true;
            vl.childForceExpandHeight = false;
            vl.childForceExpandWidth = true;
            modalContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = modalContent;
            scroll.viewport = view;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30;
            modal.gameObject.SetActive(false);
        }

        // ---------- main menu ----------

        readonly List<(RectTransform rt, Func<bool> visible)> menuButtons = new();
        GameObject settingsPanel;
        Text volumeLabel, musicLabel, speedLabel, topSpeedLabel;
        public bool Started => started;

        void MenuButton(string text, Color color, Action click, Func<bool> visible)
        {
            var b = Btn(menu.transform, text, color, click, new Vector2(0.38f, 0.5f), new Vector2(0.62f, 0.57f), 28);
            menuButtons.Add(((RectTransform)b.transform, visible));
        }

        void BuildMenu()
        {
            var bg = Panel(canvas, "Menu", new Color(0.24f, 0.2f, 0.2f, 1f), Vector2.zero, Vector2.one);
            bg.sprite = UiArt.Bricks;
            bg.type = Image.Type.Tiled;
            bg.pixelsPerUnitMultiplier = 0.35f;
            menu = bg.gameObject;
            Torch(bg.transform, new Vector2(0.27f, 0.45f), 120);
            Torch(bg.transform, new Vector2(0.73f, 0.45f), 120);
            var vignette = Box(bg.transform, "Vignette", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            vignette.texture = VignetteTexture(0.85f);
            vignette.raycastTarget = false;

            var title = Label(bg.transform, "КАМЕНЬ ЛАПЛАСА", 84, new Color(0.85f, 0.2f, 0.13f), TextAnchor.MiddleCenter, new Vector2(0.1f, 0.74f), new Vector2(0.9f, 0.9f));
            title.fontStyle = FontStyle.Bold;
            title.gameObject.AddComponent<Outline>().effectColor = new Color(0.05f, 0.01f, 0.01f, 1f);
            title.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(5, -5);
            Label(bg.transform, "Расставляйте монстров и ловушки, приманивайте авантюристов сокровищами\nи приносите их в жертву Лапласу. Не дайте им сломать врата Лапласа!", 24,
                Parchment, TextAnchor.MiddleCenter, new Vector2(0.1f, 0.64f), new Vector2(0.9f, 0.74f)).gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);

            var green = new Color(0.12f, 0.45f, 0.2f);
            MenuButton("Продолжить", green, () => ShowMenu(false), () => started);
            MenuButton("Продолжить сохранение", green, () =>
            {
                started = true;
                SaveSystem.Load(g);
                ShowMenu(false);
            }, () => !started && SaveSystem.Exists);
            MenuButton("Новая игра", !SaveSystem.Exists ? green : new Color(0.3f, 0.36f, 0.2f), OpenNewGame, () => !started);
            MenuButton("Как играть", new Color(0.22f, 0.3f, 0.42f), () => help.SetActive(true), () => true);
            MenuButton("Обучение", new Color(0.4f, 0.22f, 0.45f), ReplayTutorial, () => true);
            MenuButton("Исследования", new Color(0.3f, 0.2f, 0.42f), () => { RebuildResearch(); researchPanel.SetActive(true); }, () => true);
            MenuButton("Достижения и рекорды", new Color(0.45f, 0.36f, 0.12f), () => { RebuildAchievements(); achievePanel.SetActive(true); }, () => Meta.Played);
            MenuButton("Настройки", new Color(0.3f, 0.32f, 0.36f), () => settingsPanel.SetActive(true), () => true);
            MenuButton("Начать заново", new Color(0.45f, 0.3f, 0.1f), () => { SaveSystem.Delete(); g.Restart(); }, () => started);
            MenuButton("Выход", new Color(0.42f, 0.12f, 0.12f), Quit, () => true);
            Label(bg.transform, "Игра сохраняется сама: в начале уровня, раз в минуту и при выходе в меню", 18, new Color(0.96f, 0.9f, 0.78f, 0.6f), TextAnchor.MiddleCenter, new Vector2(0.2f, 0.0f), new Vector2(0.8f, 0.03f));

            BuildHelp(bg.transform);
            BuildSettings(bg.transform);
            BuildResearch(bg.transform);
            BuildNameEntry(bg.transform);
            BuildAchievements(bg.transform);
            RefreshMenuLabels();
        }

        Text modeLabel, diffLabel;
        GameObject modeBtn, diffBtn, firstGameNote;
        GameObject namePanel;
        InputField nameInput;

        // "New game" first asks for the manager's name; then the scene reloads and the tutorial starts.
        void BuildNameEntry(Transform parent)
        {
            var p = Framed(parent, "NameEntry", StoneDeep, new Vector2(0.3f, 0.22f), new Vector2(0.7f, 0.78f));
            namePanel = p.gameObject;
            Label(p.transform, "Новый менеджер подземелья", 36, Gold, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.85f), new Vector2(0.95f, 0.96f)).fontStyle = FontStyle.Bold;
            Label(p.transform, "Как вас зовут?", 22, Parchment, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.76f), new Vector2(0.95f, 0.85f));
            var purple = new Color(0.36f, 0.28f, 0.4f);
            modeBtn = Btn(p.transform, "", purple, () => { Meta.Mode = (Meta.Mode + 1) % Meta.ModeNames.Length; RefreshMenuLabels(); }, new Vector2(0.12f, 0.43f), new Vector2(0.88f, 0.55f), 24).gameObject;
            modeLabel = modeBtn.GetComponentInChildren<Text>();
            diffBtn = Btn(p.transform, "", purple, () => { Meta.Difficulty = (Meta.Difficulty + 1) % 3; RefreshMenuLabels(); }, new Vector2(0.12f, 0.29f), new Vector2(0.88f, 0.41f), 24).gameObject;
            diffLabel = diffBtn.GetComponentInChildren<Text>();
            firstGameNote = Label(p.transform, "Первая игра — классика на обычной сложности.\nРежим и сложность откроются после неё.", 20, new Color(0.75f, 0.7f, 0.65f), TextAnchor.MiddleCenter, new Vector2(0.08f, 0.29f), new Vector2(0.92f, 0.55f)).gameObject;
            var field = Panel(p.transform, "Name", new Color(0.97f, 0.92f, 0.78f), new Vector2(0.12f, 0.59f), new Vector2(0.88f, 0.74f));
            field.sprite = UiArt.Button;
            field.type = Image.Type.Sliced;
            var text = Label(field.transform, "", 30, Ink, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f));
            text.supportRichText = false;
            var hint = Label(field.transform, "введите имя", 30, new Color(Ink.r, Ink.g, Ink.b, 0.4f), TextAnchor.MiddleCenter, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f));
            nameInput = field.gameObject.AddComponent<InputField>();
            nameInput.textComponent = text;
            nameInput.placeholder = hint;
            nameInput.characterLimit = 18;
            nameInput.caretColor = Ink;
            nameInput.customCaretColor = true;
            nameInput.onSubmit.AddListener(_ => BeginNewGame());
            Btn(p.transform, "Назад", new Color(0.35f, 0.3f, 0.28f), () => namePanel.SetActive(false), new Vector2(0.12f, 0.06f), new Vector2(0.46f, 0.2f), 24);
            Btn(p.transform, "Начать", new Color(0.12f, 0.45f, 0.2f), BeginNewGame, new Vector2(0.54f, 0.06f), new Vector2(0.88f, 0.2f), 24);
            namePanel.SetActive(false);
        }

        void BeginNewGame()
        {
            var name = nameInput.text.Trim();
            if (name == "") name = "Безымянный";
            Meta.LastName = name;
            if (!Meta.Played) { Meta.Mode = 0; Meta.Difficulty = 1; GameSettings.TutorialDone = false; } // the first game is the plain one, with the tutorial
            PendingName = name;
            SaveSystem.Delete();
            g.Restart();
        }

        void RefreshMenuLabels()
        {
            modeLabel.text = $"Режим: {Meta.ModeNames[Meta.Mode]}";
            diffLabel.text = $"Сложность: {Meta.DifficultyNames[Meta.Difficulty]}";
            if (slotLabel) slotLabel.text = $"Слот сохранения: {Meta.Slot + 1}" + (started ? " (меняется в главном меню)" : "");
        }

        // Souls from every sacrifice buy lasting upgrades for all later games.
        void BuildResearch(Transform parent)
        {
            var p = Framed(parent, "Research", StoneDeep, new Vector2(0.22f, 0.12f), new Vector2(0.78f, 0.88f));
            researchPanel = p.gameObject;
            Label(p.transform, "Исследования", 40, Gold, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.88f), new Vector2(0.95f, 0.98f)).fontStyle = FontStyle.Bold;
            researchText = Label(p.transform, "", 20, Parchment, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.8f), new Vector2(0.95f, 0.88f));
            researchList = Box(p.transform, "List", new Vector2(0.06f, 0.16f), new Vector2(0.94f, 0.79f));
            Btn(p.transform, "Закрыть", new Color(0.12f, 0.45f, 0.2f), () => researchPanel.SetActive(false), new Vector2(0.38f, 0.04f), new Vector2(0.62f, 0.12f), 24);
            researchPanel.SetActive(false);
        }

        void RebuildResearch()
        {
            Clear(researchList);
            researchText.text = $"Души: <color=#c8a0ff><b>{Meta.Souls}</b></color> — по одной за каждую жертву, пять за героя. Улучшения действуют во всех следующих играх.";
            var n = Meta.Researches.Count;
            for (var i = 0; i < n; i++)
            {
                var r = Meta.Researches[i];
                var lvl = Meta.Level(r.id);
                float top = 1f - i / (float)n, bottom = 1f - (i + 1) / (float)n + 0.02f;
                Label(researchList, $"<b>{r.name}</b>  {new string('●', lvl)}{new string('○', r.max - lvl)}\n<size=17>{r.desc}</size>", 21, Parchment, TextAnchor.MiddleLeft, new Vector2(0, bottom), new Vector2(0.68f, top));
                var b = Btn(researchList, lvl >= r.max ? "изучено" : $"{Meta.Cost(r)} душ", new Color(0.3f, 0.2f, 0.42f), () => { if (Meta.Buy(r)) { Sfx.Chime(); RebuildResearch(); } }, new Vector2(0.72f, bottom + 0.02f), new Vector2(1f, top - 0.02f), 22);
                b.interactable = lvl < r.max && Meta.Souls >= Meta.Cost(r);
            }
        }

        void BuildAchievements(Transform parent)
        {
            var p = Framed(parent, "Achievements", StoneDeep, new Vector2(0.2f, 0.08f), new Vector2(0.8f, 0.92f));
            achievePanel = p.gameObject;
            Label(p.transform, "Достижения и рекорды", 40, Gold, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.89f), new Vector2(0.95f, 0.98f)).fontStyle = FontStyle.Bold;
            achieveText = Label(p.transform, "", 19, Parchment, TextAnchor.UpperLeft, new Vector2(0.07f, 0.13f), new Vector2(0.95f, 0.88f));
            Btn(p.transform, "Закрыть", new Color(0.12f, 0.45f, 0.2f), () => achievePanel.SetActive(false), new Vector2(0.38f, 0.03f), new Vector2(0.62f, 0.1f), 24);
            achievePanel.SetActive(false);
        }

        void RebuildAchievements()
        {
            var got = 0;
            var s = "";
            foreach (var (id, name, desc) in Meta.Achievements)
            {
                var has = Meta.Has(id);
                if (has) got++;
                s += has ? $"<color=#ffd84a>★ <b>{name}</b></color> — {desc}\n" : $"<color=#8a8070>☆ {name} — {desc}</color>\n";
            }
            s = $"<b>Открыто {got} из {Meta.Achievements.Length}</b>\n\n" + s + "\n<color=#ffd84a><b>Лучшие игры</b></color>\n";
            var scores = Meta.Scores;
            if (scores.Count == 0) s += "пока нет — счёт записывается, когда менеджера увольняют";
            for (var i = 0; i < scores.Count; i++) s += $"{i + 1}. {Meta.ScoreLine(scores[i])}\n";
            achieveText.text = s;
        }

        // A new game starts with the tutorial; in a running game Laplace walks you through it right here.
        void ReplayTutorial()
        {
            if (started) { ShowMenu(false); ShowBlueprint(); StartTutorial(true); return; }
            GameSettings.TutorialDone = false;
            OpenNewGame();
        }

        // Name, mode and difficulty are chosen together; the first game is always the plain one.
        void OpenNewGame()
        {
            nameInput.text = Meta.LastName;
            modeBtn.SetActive(Meta.Played);
            diffBtn.SetActive(Meta.Played);
            firstGameNote.SetActive(!Meta.Played);
            RefreshMenuLabels();
            namePanel.SetActive(true);
            nameInput.ActivateInputField();
        }

        // Twelve short cards with an icon each: one idea per card, read at a glance.
        void BuildHelp(Transform parent)
        {
            var h = Framed(parent, "Help", StoneDeep, new Vector2(0.1f, 0.06f), new Vector2(0.9f, 0.94f));
            help = h.gameObject;
            Label(h.transform, "Как играть", 44, Gold, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.89f), new Vector2(0.95f, 0.98f)).fontStyle = FontStyle.Bold;
            var cards = new (string icon, string title, string text)[]
            {
                ("map", "Чертёж", "Нажмите на комнату, чтобы войти. Красные точки — враги, зелёные — ваши монстры."),
                ("cards", "Карты", "Монстров — в ячейки, ловушки — на пол, сундуки — в сокровищницы."),
                ("skull", "Сила жертв", "Нищий — 1, авантюрист — 1 + уровень, герой — 10. Наберите за день."),
                ("hourglass", "Срок", "Не успели набрать силу жертв — Лаплас ломает печать."),
                ("seal", "Врата и печати", "Удар по вратам — минус печать, потом 30 с защиты. Нет печатей — конец."),
                ("chest", "Сундуки", "Без них приходят только нищие. Убитый с сундуком — жадная душа ×2."),
                ("trap", "Ловушки", "До двух на комнату. Заряды кончаются, после удара — перезарядка."),
                ("orb", "Пульт", "Тьма пугает, Призыв поднимает стражей, Обвал заваливает вход."),
                ("star", "Слава", "Сбежавшие разносят слухи: приходят сильнее и чаще."),
                ("moon", "Ночь", "Зарплата, дар Лапласа, ночной аукцион и казино."),
                ("bag", "Торговец и инкубатор", "Торговец скупает добычу и продаёт карты. Инкубатор растит монстров."),
                ("scroll", "Клавиши", "1–9 — карта, Tab — комната, пробел — пауза, Esc — меню."),
            };
            const int cols = 3;
            for (var i = 0; i < cards.Length; i++)
            {
                var (icon, title, text) = cards[i];
                int c = i % cols, r = i / cols;
                var x0 = 0.035f + c * 0.315f;
                var y1 = 0.87f - r * 0.18f;
                var card = Panel(h.transform, "Card", new Color(0.1f, 0.08f, 0.08f, 0.75f), new Vector2(x0, y1 - 0.165f), new Vector2(x0 + 0.3f, y1));
                card.raycastTarget = false;
                var img = Panel(card.transform, "Icon", Color.white, new Vector2(0.03f, 0.18f), new Vector2(0.24f, 0.82f));
                img.sprite = icon == "trap" && SpriteLib.Clip("Trap", "spikes") is { } spikes ? spikes[0] : Icons.Get(icon);
                img.preserveAspect = true;
                img.raycastTarget = false;
                Label(card.transform, title, 24, Gold, TextAnchor.LowerLeft, new Vector2(0.28f, 0.6f), new Vector2(0.97f, 0.94f)).fontStyle = FontStyle.Bold;
                Label(card.transform, text, 19, Parchment, TextAnchor.UpperLeft, new Vector2(0.28f, 0.06f), new Vector2(0.97f, 0.58f)).lineSpacing = 1.05f;
            }
            Btn(h.transform, "Понятно", new Color(0.12f, 0.45f, 0.2f), () => help.SetActive(false), new Vector2(0.27f, 0.025f), new Vector2(0.48f, 0.12f), 26);
            Btn(h.transform, "Пройти обучение", new Color(0.4f, 0.22f, 0.45f), () => { help.SetActive(false); ReplayTutorial(); }, new Vector2(0.52f, 0.025f), new Vector2(0.73f, 0.12f), 24);
            help.SetActive(false);
        }

        void BuildSettings(Transform parent)
        {
            var p = Framed(parent, "Settings", StoneDeep, new Vector2(0.3f, 0.2f), new Vector2(0.7f, 0.8f));
            settingsPanel = p.gameObject;
            Label(p.transform, "Настройки", 40, Gold, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.84f), new Vector2(0.95f, 0.97f)).fontStyle = FontStyle.Bold;
            var c = new Color(0.3f, 0.32f, 0.36f);
            volumeLabel = Btn(p.transform, "", c, () => { GameSettings.Volume = GameSettings.Next(GameSettings.Volume); RefreshSettings(); }, new Vector2(0.1f, 0.66f), new Vector2(0.9f, 0.78f), 26).GetComponentInChildren<Text>();
            musicLabel = Btn(p.transform, "", c, () => { GameSettings.MusicVolume = GameSettings.Next(GameSettings.MusicVolume); RefreshSettings(); }, new Vector2(0.1f, 0.51f), new Vector2(0.9f, 0.63f), 26).GetComponentInChildren<Text>();
            speedLabel = Btn(p.transform, "", c, CycleSpeed, new Vector2(0.1f, 0.36f), new Vector2(0.9f, 0.48f), 26).GetComponentInChildren<Text>();
            Btn(p.transform, "Полный экран: вкл/выкл", c, () => Screen.fullScreen = !Screen.fullScreen, new Vector2(0.1f, 0.255f), new Vector2(0.9f, 0.345f), 26);
            slotLabel = Btn(p.transform, "", c, () =>
            {
                if (started) return; // switching mid-game would copy this game into the other slot
                Meta.Slot = (Meta.Slot + 1) % 3;
                RefreshMenuLabels();
                ShowMenu(true);
                settingsPanel.SetActive(true);
            }, new Vector2(0.1f, 0.155f), new Vector2(0.9f, 0.245f), 22).GetComponentInChildren<Text>();
            Btn(p.transform, "Готово", new Color(0.12f, 0.45f, 0.2f), () => settingsPanel.SetActive(false), new Vector2(0.3f, 0.03f), new Vector2(0.7f, 0.13f), 26);
            settingsPanel.SetActive(false);
            RefreshSettings();
        }

        void CycleSpeed()
        {
            GameSettings.Speed = GameSettings.Speed % 3 + 1;
            RefreshSettings();
        }

        void RefreshSettings()
        {
            volumeLabel.text = $"Громкость: {GameSettings.Volume * 100:0}%";
            musicLabel.text = $"Музыка: {GameSettings.MusicVolume * 100:0}%";
            speedLabel.text = $"Скорость игры: ×{GameSettings.Speed}";
            if (topSpeedLabel) topSpeedLabel.text = $"×{GameSettings.Speed}";
        }

        void ShowMenu(bool on)
        {
            menu.SetActive(on);
            menu.transform.SetAsLastSibling();
            help.SetActive(false);
            settingsPanel.SetActive(false);
            researchPanel.SetActive(false);
            achievePanel.SetActive(false);
            namePanel.SetActive(false);
            RefreshMenuLabels();
            // Stack the buttons that apply right now, top to bottom, without gaps.
            var y = 0.575f;
            foreach (var (rt, visible) in menuButtons)
            {
                var show = visible();
                rt.gameObject.SetActive(show);
                if (!show) continue;
                rt.anchorMin = new Vector2(0.38f, y);
                rt.anchorMax = new Vector2(0.62f, y + 0.06f);
                y -= 0.068f;
            }
            if (on && started && !g.gameOver) SaveSystem.Save(g);
            g.SetMenu(on);
        }

        void Quit()
        {
            if (started && !g.gameOver) SaveSystem.Save(g);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------- tutorial ----------

        int tutorial = -1;
        Room tutorialRoom;

        void StartTutorial(bool replay = false)
        {
            if (GameSettings.TutorialDone && !replay) return;
            tutorial = 0;
            guideStep = -1;
            tutMonsters = tutTraps = 0;
            foreach (var r in g.rooms) { tutMonsters += r.MonsterCount(); tutTraps += r.traps.Count; }
            tutChests = g.ChestCount;
            g.tutorialHold = true;
            if (replay)
            {
                // the lesson needs one card of each kind: Laplace lends them
                if (!g.hand.Exists(c => c.kind == CardKind.Monster)) g.hand.Add(new Card { kind = CardKind.Monster, monster = DB.Monster("skel_w") });
                if (!g.hand.Exists(c => c.kind == CardKind.Trap)) g.hand.Add(new Card { kind = CardKind.Trap, trap = DB.Traps[0] });
                if (!g.hand.Exists(c => c.kind == CardKind.Treasure)) g.hand.Add(new Card { kind = CardKind.Treasure, treasure = DB.Treasures[0] });
                g.Notify();
                return;
            }
            g.nextParty.Clear();
            g.nextParty.Add((DB.Rabble[1], 1, null)); // the very first visitor: one lonely beggar
        }

        const int TutorialSteps = 9;
        int tutMonsters, tutTraps, tutChests, guideStep;
        float guideAt;
        GameObject guide;
        Image guidePortrait, arrow;
        Text guideText, guideNextLabel;
        Sprite[] laplaceFace;

        // What Laplace says at each step: the first five are done with the hands, the rest are read.
        string TutorialLine => tutorial switch
        {
            0 => "Это чертёж моего подземелья. Начнём с «Зала стражи» — нажми на него.",
            1 => "Внизу твои карты. Возьми монстра, например «Скелета-воина».",
            2 => "Теперь нажми на светящуюся ячейку. Там он и встанет на стражу.",
            3 => "Ловушки ставятся куда угодно на пол. Возьми «Шипы» и выбери место.",
            4 => viewing == g.rooms[7] ? "Сундук ставь в ячейку. Жадные полезут за ним прямо в ловушки."
                : "Сокровища — приманка. Без сундуков сюда приползут одни нищие. Отнеси «Сундук с медью» в «Склеп».",
            5 => "Песочные часы — срок дня. Не наберёшь силу жертв вовремя — я сломаю печать.",
            6 => "Это твои печати. В «Приёмной» стоят мои врата: удар по ним ломает печать, потом магия держит их 30 секунд. Убей наглецов до следующего удара.",
            7 => "Каждый сундук усиливает ловушки, монстров и пульт: Тьму, Призыв и Обвал в любой комнате. Убитый с сундуком — жадная душа, вдвое ценнее.",
            _ => $"Наберёшь силу жертв — день кончится, ночью город твой: аукцион, казино. Ступай, {g.managerName}. Я жду.",
        };

        void BuildGuide()
        {
            var p = Framed(canvas, "Guide", new Color(0.22f, 0.14f, 0.26f, 0.97f), new Vector2(0.3f, 0.7f), new Vector2(0.72f, 0.875f));
            guide = p.gameObject;
            guidePortrait = Panel(p.transform, "Laplace", Color.white, new Vector2(0.015f, 0.05f), new Vector2(0.19f, 0.95f));
            guidePortrait.preserveAspect = true;
            guidePortrait.raycastTarget = false;
            guideText = Label(p.transform, "", 19, Parchment, TextAnchor.UpperLeft, new Vector2(0.21f, 0.3f), new Vector2(0.97f, 0.92f));
            guideNextLabel = Btn(p.transform, "Дальше →", new Color(0.12f, 0.45f, 0.2f), AdvanceTutorial, new Vector2(0.74f, 0.05f), new Vector2(0.97f, 0.3f), 18).GetComponentInChildren<Text>();
            Btn(p.transform, "Закончить обучение", new Color(0.3f, 0.25f, 0.28f), EndTutorial, new Vector2(0.45f, 0.05f), new Vector2(0.72f, 0.3f), 15);
            guide.SetActive(false);
            arrow = Panel(canvas, "GuideArrow", Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            arrow.sprite = Icons.Get("arrow");
            arrow.raycastTarget = false;
            arrow.rectTransform.sizeDelta = new Vector2(54, 54);
            arrow.gameObject.SetActive(false);
            laplaceFace = SpriteLib.Clip("Laplace", "Idle");
        }

        void AdvanceTutorial()
        {
            if (tutorial < 0) return;
            if (++tutorial == 5)
            {
                g.tutorialHold = false;
                g.spawnTimer = Mathf.Min(g.spawnTimer, 8f);
            }
            if (tutorial >= TutorialSteps) EndTutorial();
        }

        void EndTutorial()
        {
            tutorial = -1;
            g.tutorialHold = false;
            GameSettings.TutorialDone = true;
        }

        void UpdateTutorial()
        {
            if (tutorial < 0) return;
            var monsters = 0;
            var traps = 0;
            foreach (var r in g.rooms) { monsters += r.MonsterCount(); traps += r.traps.Count; }
            tutorialRoom = tutorial == 0 ? g.rooms[1] : tutorial == 4 ? g.rooms[7] : null;
            if (tutorial == 0 && viewing != null && viewing.type == RoomType.Monster) AdvanceTutorial();
            else if (tutorial == 1 && g.Selected?.kind == CardKind.Monster) AdvanceTutorial();
            else if (tutorial == 2 && monsters > tutMonsters) AdvanceTutorial();
            else if (tutorial == 3 && traps > tutTraps) AdvanceTutorial();
            else if (tutorial == 4 && g.ChestCount > tutChests) AdvanceTutorial();
        }

        // Laplace's panel types out his line; a bobbing arrow shows where to click.
        void UpdateGuide()
        {
            var on = tutorial >= 0 && !menu.activeSelf && open == Modal.None;
            guide.SetActive(on);
            if (!on) { arrow.gameObject.SetActive(false); return; }
            guide.transform.SetAsLastSibling();
            if (guideStep != tutorial) { guideStep = tutorial; guideAt = Time.unscaledTime; Sfx.Coin(); }
            var line = TutorialLine;
            var shown = Mathf.Min(line.Length, (int)((Time.unscaledTime - guideAt) * 50f));
            guideText.text = $"<color=#ffd84a><b>Лаплас</b></color>  <color=#a090a0>{tutorial + 1}/{TutorialSteps}</color>\n{line.Substring(0, shown)}";
            guideNextLabel.text = tutorial < 5 ? "Пропустить шаг" : tutorial == TutorialSteps - 1 ? "Начать!" : "Дальше →";
            Animate(guidePortrait, laplaceFace);
            var target = GuideTarget(out var world);
            arrow.gameObject.SetActive(target != null || world.HasValue);
            if (!arrow.gameObject.activeSelf) return;
            Vector2 screen;
            float topY, bottomY;
            if (target != null)
            {
                var corners = new Vector3[4];
                target.GetWorldCorners(corners); // overlay canvas: world corners are screen pixels
                screen = (corners[1] + corners[2]) / 2f;
                topY = corners[1].y;
                bottomY = corners[0].y;
            }
            else
            {
                screen = cam.WorldToScreenPoint(world.Value);
                topY = screen.y + 30f;
                bottomY = screen.y - 10f;
            }
            var below = topY > Screen.height * 0.8f;       // things in the top bar get the arrow from below
            var side = target == backButton;                // the back button: from the right, pointing left
            var bob = Mathf.Sin(Time.unscaledTime * 6f) * 8f;
            Vector2 pos;
            if (side)
            {
                var c = new Vector3[4];
                target.GetWorldCorners(c);
                pos = new Vector2(c[2].x + 40f + bob, (c[0].y + c[1].y) / 2f);
            }
            else pos = new Vector2(screen.x, below ? bottomY - 40f - bob : topY + 40f + bob);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, pos, null, out var lp);
            var rt = arrow.rectTransform;
            rt.anchoredPosition = lp;
            rt.localRotation = Quaternion.Euler(0, 0, side ? -90f : below ? 180f : 0f);
            arrow.transform.SetAsLastSibling();
        }

        RectTransform RoomWidget(Room r)
        {
            foreach (var (room, outline, _, _) in roomWidgets)
                if (room == r) return (RectTransform)outline.transform;
            return null;
        }

        RectTransform CardOf(CardKind kind)
        {
            for (var i = 0; i < g.hand.Count && i < handCards.Count; i++)
                if (g.hand[i].kind == kind && handCards[i]) return handCards[i];
            return null;
        }

        Vector3? FreeCell(Room r, CardKind kind)
        {
            for (var i = 0; i < r.slots.Length; i++)
                if (!r.Occupied(i, kind)) return r.arena.TransformPoint(r.slots[i] + new Vector3(0, 1.2f));
            return null;
        }

        RectTransform GuideTarget(out Vector3? world)
        {
            world = null;
            switch (tutorial)
            {
                case 0: return viewing == null ? RoomWidget(g.rooms[1]) : backButton;
                case 1: return CardOf(CardKind.Monster);
                case 2:
                    if (viewing == null) return RoomWidget(g.rooms[1]);
                    if (!viewing.Accepts(CardKind.Monster)) return backButton;
                    if (g.Selected?.kind != CardKind.Monster) return CardOf(CardKind.Monster);
                    world = FreeCell(viewing, CardKind.Monster);
                    return null;
                case 3:
                    if (g.Selected?.kind != CardKind.Trap) return CardOf(CardKind.Trap);
                    if (viewing == null) return RoomWidget(g.rooms[1]);
                    world = viewing.arena.TransformPoint(new Vector3(-3f, -2.4f));
                    return null;
                case 4:
                    var crypt = g.rooms[7];
                    if (viewing == null) return RoomWidget(crypt);
                    if (viewing != crypt) return backButton;
                    if (g.Selected?.kind != CardKind.Treasure) return CardOf(CardKind.Treasure);
                    world = FreeCell(crypt, CardKind.Treasure);
                    return null;
                case 5: return statCells["hourglass"].rt;
                case 6: return statCells["seal"].rt;
                case 7: return statCells["chest"].rt;
                default: return statCells["skull"].rt;
            }
        }

        // ---------- navigation ----------

        void ShowBlueprint()
        {
            viewing = null;
            blueprint.gameObject.SetActive(true);
            roomView.gameObject.SetActive(false);
            cam.rect = new Rect(0, 0, 1, 1);
            cam.transform.position = new Vector3(0, 0, -10); // nothing lives here; the blueprint covers the screen anyway
        }

        void ShowRoom(Room r)
        {
            viewing = r;
            blueprint.gameObject.SetActive(false);
            roomView.gameObject.SetActive(true);
            r.RefreshViews(g.Selected);
        }

        // The battleground fills the strip between the top bar and the hand; its floor stays on screen.
        void PlaceCamera()
        {
            cam.rect = new Rect(SideBar, 0.14f, 1f - SideBar, 0.8f);
            var size = Mathf.Min(5.75f, 9.1f / cam.aspect); // the whole walkable floor fits beside the sidebar
            cam.orthographicSize = size;
            cam.transform.position = viewing.arena.position + new Vector3(0, size - 5.4f, -10) + (Vector3)(UnityEngine.Random.insideUnitCircle * shake);
            shake = Mathf.Max(0, shake - Time.deltaTime * 1.2f);
        }

        void OpenModal(Modal m)
        {
            if (g.inAuction || g.gameOver) return;
            if (g.paused && m != Modal.Incubator) return;
            open = open == m ? Modal.None : m;
            modal.gameObject.SetActive(open != Modal.None);
            modalClose.gameObject.SetActive(true);
            RebuildModal();
        }

        void CloseModal()
        {
            open = Modal.None;
            modal.gameObject.SetActive(false);
        }

        public void ShowAuction()
        {
            open = Modal.Auction;
            modal.gameObject.SetActive(true);
            modalClose.gameObject.SetActive(false);
            RebuildModal();
        }

        public void ShowGameOver()
        {
            open = Modal.GameOver;
            modal.gameObject.SetActive(true);
            modalClose.gameObject.SetActive(false);
            RebuildModal();
        }

        // Pausing shuts the trader; the incubator stays open for planning.
        void TogglePause()
        {
            g.TogglePause();
            if (g.paused && open == Modal.Trader) CloseModal();
        }

        // ---------- per-frame ----------

        void Refresh()
        {
            RebuildHand();
            if (open != Modal.None) RebuildModal();
            viewing?.RefreshViews(g.Selected);
        }

        // A night visitor: Laplace offers the job and the stone. Click, Space or Enter types out the line or moves on.
        void BuildIntro()
        {
            var n = g.managerName;
            introLines = new[]
            {
                ($"Город Сумрак, глухая осень.\n\n{n} третий месяц без работы. Долги, сырая каморка под лестницей и свеча, которая вот-вот погаснет.", false),
                ("В полночь в дверь постучали. Трижды.\n\nНа пороге стоял высокий незнакомец в чёрном плаще. Его глаза тлели, как угли в остывшем камине.", false),
                ($"«Меня зовут Лаплас. Я знаю всё, что было, и всё, что будет. И я знаю, что тебе нужна работа, {n}.»", true),
                ("«Под городом лежит моё подземелье. Ему нужен менеджер. Расставляй монстров и ловушки, заманивай авантюристов сокровищами и приноси их мне в жертву.»", true),
                ("«Плата щедрая. Наберёшь довольно жертв — и я отдам тебе ИИлософский камень. Он превращает в золото что угодно. Даже душу.»", true),
                ($"Лаплас протянул договор. Чернила были тёплыми и красными.\n\n{n} подписал.", false),
            };
            intro = Panel(canvas, "Intro", Color.black, Vector2.zero, Vector2.one).gameObject;
            var vignette = Box(intro.transform, "Vignette", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            vignette.texture = VignetteTexture(1f);
            vignette.raycastTarget = false;
            var candle = Panel(intro.transform, "Candle", new Color(1f, 0.55f, 0.15f, 0.25f), new Vector2(0.78f, 0.12f), new Vector2(1f, 0.8f));
            candle.sprite = UiArt.Glow;
            candle.raycastTarget = false;
            introHero = Panel(intro.transform, "Hero", Color.white, new Vector2(0.8f, 0.2f), new Vector2(0.98f, 0.66f));
            introHero.preserveAspect = true;
            introHero.raycastTarget = false;
            heroFrames = SpriteLib.Clip("Hero", "Idle");
            introAura = Panel(intro.transform, "Aura", new Color(0.5f, 0.2f, 0.9f, 0.35f), new Vector2(0.02f, 0.12f), new Vector2(0.44f, 0.94f));
            introAura.sprite = UiArt.Glow;
            introAura.raycastTarget = false;
            introLaplace = Panel(intro.transform, "Laplace", new Color(1f, 1f, 1f, 0f), new Vector2(0.06f, 0.18f), new Vector2(0.4f, 0.88f));
            introLaplace.preserveAspect = true;
            laplaceFrames = SpriteLib.Clip("Laplace", "Idle");
            introText = Label(intro.transform, "", 30, Parchment, TextAnchor.MiddleLeft, new Vector2(0.42f, 0.25f), new Vector2(0.79f, 0.8f));
            introText.lineSpacing = 1.15f;
            Label(intro.transform, "щёлкните или нажмите пробел", 18, new Color(0.6f, 0.55f, 0.5f), TextAnchor.MiddleCenter, new Vector2(0.3f, 0.06f), new Vector2(0.7f, 0.11f));
            Btn(intro.transform, "Пропустить", StoneTint, EndIntro, new Vector2(0.84f, 0.04f), new Vector2(0.97f, 0.11f), 20);
            introStep = 0;
            introStart = Time.unscaledTime;
            intro.transform.SetAsLastSibling();
            g.SetMenu(true);
        }

        void UpdateIntro()
        {
            var (line, laplace) = introLines[introStep];
            var shown = Mathf.Min(line.Length, (int)((Time.unscaledTime - introStart) * 45f));
            introText.text = line.Substring(0, shown);
            introText.color = laplace ? new Color(0.78f, 0.62f, 1f) : Parchment;
            var c = introLaplace.color;
            c.a = Mathf.MoveTowards(c.a, introStep >= 1 ? (introStep == 1 ? 0.35f : 1f) : 0f, Time.unscaledDeltaTime);
            introLaplace.color = c;
            introAura.color = new Color(0.5f, 0.2f, 0.9f, 0.35f * c.a);
            Animate(introLaplace, laplaceFrames);
            Animate(introHero, heroFrames);
            introHero.rectTransform.localScale = new Vector3(introStep >= 2 ? -1f : 1f, 1f, 1f); // turns to the visitor
            var kb = Keyboard.current;
            var next = (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
                       (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame));
            if (!next) return;
            if (shown < line.Length) { introStart = -999f; return; } // finish typing the line first
            if (++introStep >= introLines.Length) { EndIntro(); return; }
            introStart = Time.unscaledTime;
        }

        void EndIntro()
        {
            if (!intro) return;
            Destroy(intro);
            introPending = false;
            g.SetMenu(false);
            StartTutorial();
            g.Log($"<color=#ffd84a>Лаплас нанял нового менеджера подземелья: {g.managerName}.</color>");
            Toast($"Добро пожаловать, {g.managerName}. Лаплас ждёт жертв.");
            Speak("Laplace", "Лаплас", $"Не подведи меня, {g.managerName}. Камень ждёт.");
        }

        void Update()
        {
            if (intro) { UpdateIntro(); return; }
            if (night) { UpdateNight(); return; }
            if (open == Modal.Casino) UpdateCasino();
            UpdateStats();
            pauseLabel.text = g.paused ? "Продолжить" : "Пауза";
            pauseOverlay.SetActive(g.paused);
            traderBtn.interactable = speedBtn.interactable = !g.paused;
            logText.text = string.Join("\n", g.log);
            UpdateTutorial();
            toastPanel.SetActive(Time.unscaledTime < toastUntil && open == Modal.None);
            UpdateGuide();

            if (viewing == null) UpdateBlueprint();
            else UpdateRoomView();
            if (open == Modal.Incubator) UpdateIncubRows();

            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame && !menu.activeSelf && !g.inAuction && !g.gameOver) TogglePause();
            Hotkeys(Keyboard.current);
            foreach (var (img, frames) in handIcons) if (img) Animate(img, frames);
            UpdateDrag(Mouse.current);
            UpdateTooltip(Mouse.current);
            speech.SetActive(Time.unscaledTime < speakUntil && !menu.activeSelf && open == Modal.None && tutorial < 0); // the guide takes its place
            if (speech.activeSelf) Animate(speechPortrait, speechFrames);
            Sfx.Battle(g.rooms.Exists(x => x.InBattle) && !g.inAuction, GameSettings.MusicVolume);
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (help.activeSelf) help.SetActive(false);
                else if (researchPanel.activeSelf) researchPanel.SetActive(false);
                else if (namePanel.activeSelf) namePanel.SetActive(false);
                else if (achievePanel.activeSelf) achievePanel.SetActive(false);
                else if (settingsPanel.activeSelf) settingsPanel.SetActive(false);
                else if (menu.activeSelf) { if (started) ShowMenu(false); }
                else if (open is Modal.Trader or Modal.Incubator) CloseModal();
                else if (viewing != null) ShowBlueprint();
                else if (open == Modal.None) ShowMenu(true);
            }
        }

        void Hotkeys(Keyboard kb)
        {
            if (kb == null || menu.activeSelf || g.inAuction || g.gameOver || g.paused) return; // also keeps digits out of the name field
            for (var i = 0; i < 9; i++)
                if (kb[Key.Digit1 + i].wasPressedThisFrame && i < g.hand.Count) g.Select(i);
            if (!kb.tabKey.wasPressedThisFrame || open != Modal.None) return;
            var start = viewing == null ? -1 : viewing.index;
            for (var k = 1; k <= g.rooms.Count; k++)
            {
                var r = g.rooms[(start + k + g.rooms.Count) % g.rooms.Count];
                if (!r.locked) { ShowRoom(r); return; }
            }
        }

        void UpdateBlueprint()
        {
            var size = blueprint.rect.size;
            nextPartyText.text = $"<color=#8a1a10><b>СЛЕДУЮЩИЙ ОТРЯД</b></color> · через {Mathf.Max(0, g.spawnTimer):0} с\n{g.NextPartyText()}\n" +
                                 $"<color=#8a1a10><b>СЛАВА:</b></color> {g.Fame} · {g.PartySizeMin}–{g.PartySizeMax} чел., ур. {g.PartyLevel}, раз в {g.SpawnInterval:0} с";
            orderText.text = $"<color=#8a1a10><b>ЗАКАЗ ЛАПЛАСА:</b></color>\n{g.OrderShort}";
            foreach (var (r, outline, label, group) in roomWidgets)
            {
                group.gameObject.SetActive(!r.hidden);
                group.alpha = r.locked ? 0.45f : 1f;
                var flash = roomFlash.TryGetValue(r, out var until) && Time.unscaledTime < until;
                outline.effectColor = flash ? Color.red
                    : r.InBattle ? Color.Lerp(Color.red, Color.yellow, Mathf.PingPong(Time.unscaledTime * 3f, 1f))
                    : tutorialRoom == r ? Color.Lerp(Color.green, Color.white, Mathf.PingPong(Time.unscaledTime * 2f, 1f))
                    : Ink;
                outline.effectDistance = flash ? new Vector2(5, -5) : new Vector2(2, -2);
                label.text = RoomSummary(r);
            }

            var k = 0;

            // In a room: a centred row of dots; in a corridor: a small bunch moving along it.
            var inRoom = new Dictionary<Room, List<Adventurer>>();
            var inCorridor = new Dictionary<(int, int), int>();
            foreach (var a in g.adventurers)
            {
                if (!a || a.Dead || a.gone) continue;
                if (!a.inTransit)
                {
                    if (!inRoom.TryGetValue(a.room, out var list)) inRoom[a.room] = list = new List<Adventurer>();
                    list.Add(a);
                    continue;
                }
                var key = (a.transitFrom, a.transitTo);
                inCorridor.TryGetValue(key, out var n);
                inCorridor[key] = n + 1;
                var p = Along(Path(a.transitFrom, a.transitTo), a.transitT / a.transitDur);
                var spread = new Vector2((n % 3 - 1) * 0.006f, (n / 3 - 1) * 0.012f);
                Marker(k++, p + spread, DotColor(a), a.cls.rich || a.cls.hero ? 18 : 13);
            }
            foreach (var (r, list) in inRoom)
                for (var i = 0; i < list.Count; i++)
                    Marker(k++, RowSpot(r, i, list.Count, -RoomSize.y * 0.22f), DotColor(list[i]), list[i].cls.rich || list[i].cls.hero ? 18 : 13);

            foreach (var r in g.rooms)
            {
                var alive = new List<Monster>();
                foreach (var m in r.monsters)
                    if (m && !m.Dead) alive.Add(m);
                for (var i = 0; i < alive.Count; i++)
                    Marker(k++, RowSpot(r, i, alive.Count, -RoomSize.y * 0.4f), new Color(0.35f, 1f, 0.45f), 10);
            }
            for (; k < markers.Count; k++) markers[k].gameObject.SetActive(false);
        }

        // Adventurers on the minimap, coloured as on the big map: a row in their room, or sliding along the corridor.
        void UpdateMiniDots()
        {
            static Vector2 Mini(Vector2 pos) => new(0.08f + pos.x * 0.84f, 0.06f + pos.y * 0.84f);
            var k = 0;
            var perRoom = new Dictionary<Room, int>();
            var total = new Dictionary<Room, int>();
            foreach (var a in g.adventurers)
                if (a && !a.Dead && !a.gone && !a.inTransit) { total.TryGetValue(a.room, out var t); total[a.room] = t + 1; }
            foreach (var a in g.adventurers)
            {
                if (!a || a.Dead || a.gone) continue;
                Vector2 at;
                if (a.inTransit) at = Vector2.Lerp(Mini(g.rooms[a.transitFrom].pos), Mini(g.rooms[a.transitTo].pos), a.transitT / a.transitDur);
                else
                {
                    perRoom.TryGetValue(a.room, out var n);
                    perRoom[a.room] = n + 1;
                    var inRow = Mathf.Min(5, total[a.room] - n / 5 * 5); // rows of five, each centred in the room cell
                    at = Mini(a.room.pos) + new Vector2((n % 5 - (inRow - 1) / 2f) * 0.026f, -(n / 5) * 0.03f);
                }
                if (k >= miniDots.Count)
                {
                    var img = Box(minimap, "Dot", Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
                    img.sprite = SpriteLib.Circle;
                    img.raycastTarget = false;
                    img.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);
                    miniDots.Add(img);
                }
                var d = miniDots[k++];
                d.gameObject.SetActive(true);
                d.transform.SetAsLastSibling(); // over the room cells
                d.color = DotColor(a);
                d.rectTransform.anchorMin = d.rectTransform.anchorMax = at;
                d.rectTransform.sizeDelta = Vector2.one * (a.cls.rich || a.cls.hero ? 11 : 8);
            }
            for (; k < miniDots.Count; k++) miniDots[k].gameObject.SetActive(false);
        }

        // Red: adventurer, yellow: fleeing, big pulsing gold: the rich man.
        static Color DotColor(Adventurer a) => a.cls.hero ? Color.Lerp(new Color(0.8f, 0.3f, 1f), Color.white, Mathf.PingPong(Time.unscaledTime * 2f, 1f))
            : a.cls.rich ? Color.Lerp(new Color(1f, 0.85f, 0.2f), Color.white, Mathf.PingPong(Time.unscaledTime * 2f, 1f))
            : a.fleeing ? new Color(1f, 0.88f, 0.25f) : new Color(1f, 0.3f, 0.25f);

        // The i-th of n dots in a row centred in the room box, dy below its centre.
        static Vector2 RowSpot(Room r, int i, int n, float dy) => r.pos + new Vector2((i - (n - 1) / 2f) * 0.011f, dy);

        void Marker(int i, Vector2 pos, Color color, float size)
        {
            if (i >= markers.Count)
            {
                var img = Box(markerLayer, "Marker", Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
                img.sprite = SpriteLib.Circle;
                img.raycastTarget = false;
                markers.Add(img);
            }
            var m = markers[i];
            m.gameObject.SetActive(true);
            m.color = color;
            m.rectTransform.anchorMin = m.rectTransform.anchorMax = pos;
            m.rectTransform.sizeDelta = new Vector2(size, size);
        }

        string RoomSummary(Room r)
        {
            if (r.locked) return $"<color=#8a5a00>пристроить · {r.buildCost} мон.</color>\n<size=12>нажмите, чтобы выкопать</size>";
            var s = r.type switch
            {
                RoomType.Monster => $"монстры {r.MonsterCount()}/{r.slots.Length}",
                RoomType.Boss => $"врата Лапласа · печатей {g.lives} · стража {r.MonsterCount()}/{r.slots.Length}",
                RoomType.Vault => "здесь менеджер · пульт управления",
                RoomType.Treasure => $"сокровища {r.Count(r.treasures)}/{r.slots.Length}",
                _ => "сюда входят авантюристы",
            };
            if (r.traps.Count > 0) s += $"  <color=#5a2a8a>· ловушки {r.traps.Count}</color>";
            if (r.Blocked) s += $"  <color=#8a4a00>· завалено {r.blockedUntil - Time.time:0} с</color>";
            if (g.rumors.ContainsKey(r.index)) s += "  <color=#a04a00>· слухи</color>";
            if (r.effect != null) s += $"\n<color=#5a2a7a><i>{Room.EffectName(r.effect)}</i></color>";
            return s;
        }

        void UpdateRoomView()
        {
            PlaceCamera();
            var r = viewing;
            var s = $"<size=26><b>{r.name}</b></size>\n<color=#9cf>{r.TypeName}</color>\n";
            if (r.effect != null) s += $"<color=#c8a0ff>{Room.EffectName(r.effect)}: {Room.EffectText(r.effect)}</color>\n";
            if (r.InBattle) s += "<color=#ff5050><b>ИДЁТ БОЙ!</b></color>\n";
            foreach (var m in r.monsters)
                if (m && !m.Dead) s += $"• {m.name}  HP {m.hp:0}/{m.maxHp:0}  брн {m.armor:0}" + (m.mlevel < 3 ? $"  <color=#ffe14a>опыт {m.xp}/{3 * (m.mlevel + 1)}</color>" : "") + "\n";
            foreach (var t in r.traps)
            {
                s += $"• ловушка «{t.def.name}» · заряды {t.charges}/{t.def.charges}" + (t.Ready ? "" : " · <color=#ffb347>перезарядка</color>") + "\n";
                t.view.color = t.Ready ? Color.white : new Color(0.55f, 0.55f, 0.6f); // dim while it re-arms
            }
            s += $"<color=#9a9a9a>ловушек {r.traps.Count}/{r.TrapMax}</color>\n";
            if (r.Blocked) s += $"<color=#d0a070>Вход завален ещё {r.blockedUntil - Time.time:0} с</color>\n";
            if (r.type is RoomType.Vault or RoomType.Treasure) s += $"<color=#ffd84a>Сундуков в подземелье: {g.ChestCount}. Их сила ({g.ChestPower} из 6): ловушки перезаряжаются быстрее на {25 * g.ChestPower}%, монстры +{5 * g.ChestPower}% урона, пульт на {Mathf.RoundToInt((1 - g.CdMul) * 100)}% быстрее.</color>\n";
            if (r.type == RoomType.Boss) s += $"<color=#c8a0ff>Врата Лапласа: печатей {g.lives}." + (g.GateWarded ? $" Магия держит врата ещё {g.gateWardUntil - Time.time:0} с." : " Следующий удар сломает печать!") + "</color>\n";
            if (r.type == RoomType.Vault) s += "<color=#c8a0ff>Сюда не войдёт никто: путь закрывают врата Лапласа в приёмной.</color>\n";
            for (var i = 0; i < r.slots.Length; i++)
            {
                if (r.treasures[i] != null) s += $"• сокровище «{r.treasures[i].name}» (ячейка {i + 1})\n";
            }
            if (r.type == RoomType.Entrance) s += "Здесь можно ставить только ловушки.\n";

            if (g.rumors.TryGetValue(r.index, out var rumor))
            {
                s += "\n<color=#ffb347>Слухи у авантюристов:</color>\n";
                var knownTraps = 0;
                foreach (var t in r.traps)
                    if (rumor.traps.Contains(t)) knownTraps++;
                if (knownTraps > 0) s += $"– знают {knownTraps} ловушк. на этих местах: переставьте их!\n";
                if (rumor.monsterCount > 0 && rumor.monsterSig == r.MonsterSignature()) s += "– знают расположение монстров (+25% к их урону): переставьте!\n";
                if (rumor.treasureCount > 0) s += $"– помнят здесь сокровища ({rumor.treasureCount})\n";
            }
            var card = g.Selected;
            if (card != null) s += r.Accepts(card.kind) ? $"\nВыбрано: «{card.Title}» — нажмите {(card.kind == CardKind.Trap ? "в любое место пола" : "на ячейку")}" : $"\n«{card.Title}» сюда не ставится";
            roomInfo.text = s;
            wrathLabel.text = g.wrath > 0 ? $"Гнев Лапласа (зарядов: {g.wrath})" : "Гнев Лапласа — заряд на следующем уровне";
            wrathBtn.interactable = g.wrath > 0 && r.HasAdventurers();
            var v = g.ChestPower;
            darkLabel.text = g.darkCd > 0 ? $"Тьма\n<size=12>{g.darkCd:0} с</size>" : "Тьма\n<size=12>напугать всех</size>";
            summonLabel.text = v < 1 ? "Призыв\n<size=12>нужен 1 сундук в подземелье</size>" : g.summonCd > 0 ? $"Призыв\n<size=12>{g.summonCd:0} с</size>" : $"Призыв\n<size=12>стражей: {1 + v / 2}</size>";
            caveLabel.text = v < 2 ? "Обвал\n<size=12>нужно 2 сундука в подземелье</size>" : g.caveCd > 0 ? $"Обвал\n<size=12>{g.caveCd:0} с</size>" : $"Обвал\n<size=12>завал на {15 + 5 * v} с</size>";
            darkBtn.interactable = g.CanDark(r);
            summonBtn.interactable = g.CanSummon(r);
            caveBtn.interactable = g.CanCave(r);
            expandBtn.gameObject.SetActive(r.CanExpand);
            if (r.CanExpand)
            {
                expandLabel.text = $"Расширить комнату (+1 ячейка) · {r.ExpandCost} мон.";
                expandBtn.interactable = g.money >= r.ExpandCost;
            }

            foreach (var (mr, img) in miniRooms)
                if (img.gameObject.activeSelf != !mr.hidden) img.gameObject.SetActive(!mr.hidden);
            foreach (var (mr, img) in miniRooms)
                img.color = mr.locked ? new Color(Paper.r, Paper.g, Paper.b, 0.3f)
                    : mr == r ? Gold
                    : mr.InBattle ? Color.Lerp(new Color(0.9f, 0.15f, 0.1f), Paper, Mathf.PingPong(Time.unscaledTime * 3f, 1f))
                    : Paper;
            UpdateMiniDots();

            var mouse = Mouse.current;
            if (open == Modal.None && dragCard < 0 && mouse != null && mouse.leftButton.wasPressedThisFrame && !EventSystem.current.IsPointerOverGameObject())
            {
                var world = cam.ScreenToWorldPoint(mouse.position.ReadValue());
                g.ClickRoom(r, r.arena.InverseTransformPoint(world));
            }
        }

        void UpdateIncubRows()
        {
            foreach (var (slot, text, fill, portrait) in incubRows)
            {
                if (slot.def == null)
                {
                    text.text = "<b>Камера пуста</b>\n<size=14>выберите рецепт ниже</size>";
                    portrait.enabled = false;
                    fill.anchorMax = new Vector2(0.36f, 0.3f);
                    continue;
                }
                text.text = $"<b>{slot.def.name}{DB.AttrSuffix(slot.attr)}</b>\n<size=15>{slot.Progress * 100:0}% · ещё {Mathf.Max(0, slot.def.grow - slot.t):0} с</size>";
                portrait.enabled = true;
                Animate(portrait, SpriteLib.Clip(slot.def.folder, "Idle", "Idle_2", "Walk"));
                fill.anchorMax = new Vector2(0.36f + 0.6f * slot.Progress, 0.3f);
            }
            foreach (var (img, frames) in portraits) Animate(img, frames);
        }

        static void Animate(Image img, Sprite[] frames)
        {
            if (frames != null && frames.Length > 0) img.sprite = frames[(int)(Time.unscaledTime * 8f) % frames.Length];
        }

        // ---------- hand ----------

        void BeginCardDrag(int idx)
        {
            if (idx >= g.hand.Count || g.paused) return;
            dragCard = idx;
            if (g.selected != idx) g.Select(idx);
            ghostText.text = $"<b>{g.hand[idx].Title}</b>";
        }

        // The drag survives the hand being rebuilt (selecting a card rebuilds it), so the drop is read from the mouse here.
        void UpdateDrag(Mouse mouse)
        {
            if (dragCard < 0 || mouse == null) return;
            var pos = mouse.position.ReadValue();
            ghost.SetActive(true);
            ghost.transform.SetAsLastSibling();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, pos, null, out var local);
            ((RectTransform)ghost.transform).anchoredPosition = local;
            if (mouse.leftButton.isPressed) return;
            ghost.SetActive(false);
            var card = dragCard;
            dragCard = -1;
            if (viewing == null || pos.y < Screen.height * 0.14f || pos.y > Screen.height * 0.94f || card != g.selected) return;
            var world = cam.ScreenToWorldPoint(pos);
            g.ClickRoom(viewing, viewing.arena.InverseTransformPoint(world));
        }

        // What is under the mouse: a card in the hand, or a fighter or trap in the room.
        void UpdateTooltip(Mouse mouse)
        {
            string tip = null;
            if (mouse != null && dragCard < 0 && !menu.activeSelf)
            {
                var pos = mouse.position.ReadValue();
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pos }, hits);
                foreach (var h in hits)
                    for (var t = h.gameObject.transform; t && tip == null; t = t.parent)
                        if (cardTips.TryGetValue(t.gameObject, out var card) && t.gameObject.activeInHierarchy) tip = $"<b>{card.Title}</b>\n{card.Details}\n<color=#a09080>нажмите или перетащите в комнату</color>";
                        else if (statTips.TryGetValue(t.gameObject, out var stat)) tip = StatTip(stat);
                if (tip == null && hits.Count == 0 && viewing != null && open == Modal.None)
                {
                    var local = (Vector2)viewing.arena.InverseTransformPoint(cam.ScreenToWorldPoint(pos));
                    Fighter best = null;
                    var bestD = 0.9f;
                    foreach (var f in Fighter.All)
                    {
                        if (f.room != viewing || f.Dead) continue;
                        var d = Vector2.Distance(local, (Vector2)f.Pos + Vector2.up * 0.8f);
                        if (d < bestD) { bestD = d; best = f; }
                    }
                    if (best is Monster m)
                        tip = $"<b>{m.name}</b>\nHP {m.hp:0}/{m.maxHp:0} · урон {m.damage:0} · броня {m.armor:0}" + (m.summoned ? "\n<color=#b0ffb0>призван, исчезнет после боя</color>" : $"\nопыт {m.xp}") +
                              (m.def.ability != null ? $"\n<color=#c8a0ff>{DB.AbilityText(m.def.ability)}</color>" : "");
                    else if (best is Adventurer a)
                        tip = $"<b>{a.name}</b> · ур. {a.level}\nHP {a.hp:0}/{a.maxHp:0} · урон {a.damage:0} · броня {a.armor:0}\nхрабрость {a.courage:0}/{a.maxCourage:0}" +
                              (a.cls.weak != Attr.None ? $"\n<color=#ff9a4a>слабость: {DB.AttrName(a.cls.weak)}</color>" : "") + (a.fleeing ? "\n<color=#ffe14a>бежит!</color>" : "");
                    else if (viewing.TrapNear(local, 0.7f) is { } trap)
                        tip = $"<b>{trap.def.name}</b>\n{trap.def.desc}\n<color=#a09080>нажмите без карты, чтобы забрать</color>";
                }
                if (tip != null)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, pos, null, out var lp);
                    var size = canvas.rect.size;
                    var rt = (RectTransform)tooltip.transform;
                    rt.anchoredPosition = new Vector2(Mathf.Min(lp.x + 18, size.x / 2 - rt.sizeDelta.x), Mathf.Max(lp.y - 18, -size.y / 2 + rt.sizeDelta.y));
                }
            }
            tooltip.SetActive(tip != null);
            if (tip == null) return;
            tooltipText.text = tip;
            tooltip.transform.SetAsLastSibling();
        }

        void UpdateStats()
        {
            var left = (int)Mathf.Max(0, g.deadline);
            void Set(string id, string text, string color = null) => statCells[id].value.text = color == null ? text : $"<color={color}>{text}</color>";
            Set("coin", g.money.ToString(), "#ffd84a");
            Set("skull", $"{g.kills}/{g.Goal}", "#d8b0ff");
            Set("hourglass", $"{left / 60}:{left % 60:00}", left < 60 ? "#ff5050" : null);
            Set("sun", g.level.ToString());
            Set("star", $"{g.popularity:0}");
            Set("chest", g.ChestCount.ToString(), g.ChestCount == 0 ? "#ff5050" : "#ffd84a");
            Set("scroll", g.rumors.Count.ToString());
            Set("seal", g.lives.ToString(), g.lives <= 1 ? "#ff5050" : "#c8a0ff");
            Set("cage", $"{g.prisoners.Count}/{DungeonGame.PrisonMax}");
            Set("bag", g.loot.Count.ToString());
            Set("sword", $"{Mathf.Max(0, g.spawnTimer):0}с");
        }

        string StatTip(string id) => id switch
        {
            "coin" => $"<b>Монеты: {g.money}</b>\nНа них покупают карты у Торговца, монстров в Инкубаторе и лоты ночью.",
            "skull" => $"<b>Сила жертв: {g.kills} из {g.Goal}</b>\nНищий — 1, авантюрист — 1 + уровень, герой — 10. Жадная душа ×2. Наберёте — день закончится.",
            "hourglass" => "<b>Срок дня</b>\nНе наберёте силу жертв вовремя — Лаплас сломает печать врат.",
            "sun" => $"<b>День {g.level}</b>\nС каждым днём Лаплас требует больше жертв.",
            "star" => $"<b>Популярность: {g.popularity:0}</b>\nЧем выше, тем сильнее и чаще отряды. Без сундуков тает. Интерес сундуков: {g.Interest:0.#}",
            "chest" => $"<b>Сундуки в подземелье: {g.ChestCount}</b>\nБез них приходят одни нищие. Сила сундуков ({g.ChestPower} из 6) ускоряет ловушки, усиливает монстров и пульт.",
            "scroll" => $"<b>Слухи: {g.rumors.Count} комн.</b>\nАвантюристы знают эти комнаты и обходят знакомые ловушки. Переставляйте!",
            "seal" => $"<b>Печати врат: {g.lives}</b>\nВаши жизни. Удар по вратам Лапласа или пропущенный срок ломают печать.",
            "cage" => "<b>Темница</b>\nПойманные сетью: выкуп или жертва Лапласу.",
            "bag" => $"<b>Добыча: {g.loot.Count}</b>\nВещи погибших. Продайте их Торговцу.",
            _ => "<b>Следующий отряд</b>\nСекунд до прихода. Кто придёт — смотрите на чертеже.",
        };

        void RebuildHand()
        {
            Clear(handRow);
            cardTips.Clear();
            handIcons.Clear();
            handCards.Clear();
            if (g.hand.Count == 0)
            {
                var t = Label(handRow, "Карт нет — вырастите монстров в Инкубаторе или купите ловушки и сокровища у Торговца.", 20, Color.gray, TextAnchor.MiddleLeft, Vector2.zero, Vector2.one);
                t.gameObject.AddComponent<LayoutElement>().preferredWidth = 1300;
                return;
            }
            for (var i = 0; i < g.hand.Count; i++)
            {
                var idx = i;
                var card = g.hand[i];
                var sel = idx == g.selected;
                var b = Btn(handRow, "", sel ? Color.Lerp(card.Color, Color.white, 0.35f) : card.Color, () => g.Select(idx), Vector2.zero, Vector2.one, 12);
                var label = b.GetComponentInChildren<Text>();
                label.text = card.Title; // stats are in the hover tooltip
                label.fontSize = 20;
                label.alignment = TextAnchor.LowerCenter;
                label.rectTransform.anchorMin = new Vector2(0.04f, 0.05f);
                label.rectTransform.anchorMax = new Vector2(0.96f, 0.45f);
                var frames = card.kind switch
                {
                    CardKind.Monster => SpriteLib.Face(card.monster.folder),
                    CardKind.Trap => SpriteLib.Clip("Trap", card.trap.id),
                    _ => SpriteLib.Clip("Chest", card.treasure.id),
                };
                if (frames != null)
                {
                    var icon = Panel(b.transform, "Icon", Color.white, new Vector2(0.14f, 0.44f), new Vector2(0.86f, 0.95f));
                    icon.preserveAspect = true;
                    icon.raycastTarget = false;
                    icon.sprite = frames[0];
                    if (card.kind == CardKind.Monster) icon.color = card.attr switch { Attr.Fire => new Color(1f, 0.75f, 0.6f), Attr.Stone => new Color(0.75f, 0.78f, 0.9f), Attr.Troll => new Color(0.75f, 1f, 0.75f), _ => Color.white };
                    handIcons.Add((icon, frames));
                }
                b.gameObject.AddComponent<LayoutElement>().preferredWidth = 106;
                cardTips[b.gameObject] = card;
                handCards.Add((RectTransform)b.transform);
                var drag = b.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                var begin = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = EventTriggerType.BeginDrag };
                begin.callback.AddListener(_ => BeginCardDrag(idx));
                drag.triggers.Add(begin);
                foreach (var id in new[] { EventTriggerType.Drag, EventTriggerType.EndDrag }) drag.triggers.Add(new UnityEngine.EventSystems.EventTrigger.Entry { eventID = id }); // keeps the drag events here
                if (!sel) continue;
                var o = b.gameObject.AddComponent<Outline>();
                o.effectColor = Color.yellow;
                o.effectDistance = new Vector2(3, -3);
            }
        }

        static void Clear(Transform t)
        {
            foreach (Transform c in t)
            {
                c.gameObject.SetActive(false); // out of the layout now; Destroy happens at the end of the frame
                Destroy(c.gameObject);
            }
        }

        // ---------- modal windows ----------

        RectTransform Row(float height)
        {
            var rt = Box(modalContent, "Row", Vector2.zero, Vector2.one);
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = height;
            return rt;
        }

        void Header(string s)
        {
            var row = Row(46);
            Label(row, s, 24, Gold, TextAnchor.LowerLeft, Vector2.zero, new Vector2(1, 0.92f)).gameObject.AddComponent<Shadow>();
            Panel(row, "Rule", new Color(0.72f, 0.5f, 0.24f, 0.7f), Vector2.zero, new Vector2(1, 0.04f)).raycastTarget = false; // bronze rule under the header
        }

        void TextRow(string s, float h = 34) => Label(Row(h), s, 19, Color.white, TextAnchor.MiddleLeft, Vector2.zero, Vector2.one);

        void ActionRow(string s, string button, Action act, bool enabled, Color color)
        {
            var r = Row(44);
            Label(r, s, 19, Color.white, TextAnchor.MiddleLeft, Vector2.zero, new Vector2(0.72f, 1));
            Btn(r, button, enabled ? color : Gray, act, new Vector2(0.74f, 0.05f), new Vector2(1, 0.95f), 19).interactable = enabled;
        }

        // Cards in rows of `cols`; the last row is padded with empty cells so every card keeps the same width.
        void CardGrid<T>(IList<T> items, int cols, float height, Action<RectTransform, T> build)
        {
            for (var i = 0; i < items.Count; i += cols)
            {
                var row = Row(height);
                var hl = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 12;
                hl.childControlWidth = hl.childControlHeight = true;
                hl.childForceExpandWidth = hl.childForceExpandHeight = true;
                for (var j = 0; j < cols; j++)
                {
                    var cell = Box(row, "Cell", Vector2.zero, Vector2.one);
                    cell.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    if (i + j < items.Count) build(cell, items[i + j]);
                }
            }
        }

        RectTransform Card(RectTransform cell, Color accent)
        {
            var bg = Framed(cell, "Card", new Color(0.27f, 0.25f, 0.24f), Vector2.zero, Vector2.one);
            Panel(bg.transform, "Accent", accent, new Vector2(0.06f, 0.9f), new Vector2(0.94f, 0.93f)).raycastTarget = false; // a coloured enamel strip
            return bg.rectTransform;
        }

        Image Icon(RectTransform card, Sprite sprite, Color color, Vector2 min, Vector2 max)
        {
            var img = Panel(card, "Icon", color, min, max);
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        // Character frames are mostly empty space around the figure: grow the image from its bottom edge,
        // so the figure fills the card and its transparent margins overflow unseen.
        Image Portrait(RectTransform card, Sprite sprite, Color color, Vector2 min, Vector2 max)
        {
            var img = Icon(card, sprite, color, min, max);
            img.rectTransform.pivot = new Vector2(0.5f, 0f);
            img.rectTransform.localScale = Vector3.one * 1.8f;
            return img;
        }

        void RebuildModal()
        {
            Clear(modalContent);
            incubRows.Clear();
            portraits.Clear();
            switch (open)
            {
                case Modal.Trader: BuildTrader(); break;
                case Modal.Incubator: BuildIncubator(); break;
                case Modal.Auction: BuildAuction(); break;
                case Modal.GameOver: BuildGameOver(); break;
                case Modal.City: BuildCity(); break;
                case Modal.Casino: BuildCasino(); break;
            }
        }

        void BuildTrader()
        {
            modalTitle.text = $"Лавка торговца   ·   <color=#ffd84a>{g.money} мон.</color>";
            var gold = new Color(0.62f, 0.47f, 0.1f);
            var muted = new Color(0.65f, 0.8f, 0.95f);

            Header(g.SellMul > 1 ? "Скупка добычи   <color=#ffd84a>ЯРМАРКА: цены ×2!</color>" : "Скупка добычи");
            if (g.loot.Count == 0) TextRow("Добычи пока нет: сюда попадают вещи погибших авантюристов. Чем сильнее авантюрист, тем дороже его снаряжение.", 50);
            else
            {
                var sum = 0;
                foreach (var l in g.loot) sum += l.value * g.SellMul;
                var r = Row(56);
                Label(r, $"В мешке {g.loot.Count} вещ. на <color=#ffd84a>{sum} мон.</color>", 21, Color.white, TextAnchor.MiddleLeft, Vector2.zero, new Vector2(0.6f, 1));
                Btn(r, $"Продать всё · {sum}", gold, g.SellAll, new Vector2(0.62f, 0.08f), new Vector2(1, 0.92f), 21);
                var indices = new List<int>();
                for (var i = 0; i < g.loot.Count; i++) indices.Add(i);
                CardGrid(indices, 5, 118, (cell, i) =>
                {
                    var item = g.loot[i];
                    var precious = item.value >= 300;
                    var c = Card(cell, precious ? new Color(1f, 0.85f, 0.25f) : new Color(0.35f, 0.5f, 0.65f));
                    Label(c, item.name, 16, precious ? new Color(1f, 0.88f, 0.4f) : Color.white, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.45f), new Vector2(0.95f, 0.92f));
                    Btn(c, $"Продать · {item.value * g.SellMul}", gold, () => g.Sell(i), new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.4f), 16);
                });
            }

            Header($"Темница — пленники {g.prisoners.Count}/{DungeonGame.PrisonMax}");
            if (g.prisoners.Count == 0) TextRow("Пусто. Ловчая сеть ловит раненых и оборванцев: за них платят выкуп, а в жертве они дают опыт всем монстрам.", 50);
            else CardGrid(g.prisoners, 3, 150, (cell, p) =>
            {
                var c = Card(cell, new Color(0.66f, 0.48f, 0.26f));
                Label(c, $"<b>{p.name}</b>\n<size=14>ур. {p.level} · {p.gear.name}</size>", 18, Color.white, TextAnchor.MiddleCenter, new Vector2(0.03f, 0.5f), new Vector2(0.97f, 0.95f));
                Btn(c, $"Выкуп · {g.Ransom(p)}", gold, () => g.ReleaseForRansom(p), new Vector2(0.05f, 0.08f), new Vector2(0.48f, 0.42f), 16);
                Btn(c, "В жертву", new Color(0.5f, 0.12f, 0.12f), () => g.SacrificePrisoner(p), new Vector2(0.52f, 0.08f), new Vector2(0.95f, 0.42f), 16);
            });

            Header("Ловушки — карта сразу в руку");
            CardGrid(DB.Traps, 4, 250, (cell, t) =>
            {
                var c = Card(cell, t.color);
                var tf = SpriteLib.Clip("Trap", t.id);
                Icon(c, tf != null ? tf[0] : SpriteLib.Triangle, tf != null ? Color.white : t.color, new Vector2(0.25f, 0.6f), new Vector2(0.75f, 0.95f));
                Label(c, t.name, 20, Color.white, TextAnchor.MiddleCenter, new Vector2(0.03f, 0.5f), new Vector2(0.97f, 0.6f)).fontStyle = FontStyle.Bold;
                Label(c, $"урон {t.damage} · страх {t.fear}\n<size=13>{t.desc}</size>", 15, muted, TextAnchor.MiddleCenter, new Vector2(0.03f, 0.24f), new Vector2(0.97f, 0.5f));
                var ok = g.money >= t.cost && !g.HandFull;
                Btn(c, $"Купить · {t.cost}", ok ? new Color(0.36f, 0.16f, 0.5f) : Gray,
                    () => g.Buy(new Card { kind = CardKind.Trap, trap = t }, t.cost), new Vector2(0.1f, 0.04f), new Vector2(0.9f, 0.2f), 18).interactable = ok;
            });

            Header("Сокровища — приманка: чем ценнее, тем больше интерес");
            CardGrid(DB.Treasures, 3, 210, (cell, t) =>
            {
                var c = Card(cell, t.color);
                Icon(c, SpriteLib.Circle, t.color, new Vector2(0.35f, 0.6f), new Vector2(0.65f, 0.9f));
                Label(c, t.name, 20, Color.white, TextAnchor.MiddleCenter, new Vector2(0.03f, 0.43f), new Vector2(0.97f, 0.58f)).fontStyle = FontStyle.Bold;
                Label(c, $"интерес +{t.interest}", 15, muted, TextAnchor.MiddleCenter, new Vector2(0.03f, 0.29f), new Vector2(0.97f, 0.43f));
                var ok = g.money >= t.cost && !g.HandFull;
                Btn(c, $"Купить · {t.cost}", ok ? gold : Gray,
                    () => g.Buy(new Card { kind = CardKind.Treasure, treasure = t }, t.cost), new Vector2(0.1f, 0.06f), new Vector2(0.9f, 0.26f), 18).interactable = ok;
            });
            if (g.HandFull) TextRow("<color=#ff8080>Рука полна (12 карт) — сначала расставьте карты.</color>");
        }

        // The text shrinks instead of spilling over its neighbours.
        static Text Fit(Text t)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 10;
            t.resizeTextMaxSize = t.fontSize;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        static void Fit(Button b, bool interactable)
        {
            Fit(b.GetComponentInChildren<Text>());
            b.interactable = interactable;
        }

        void BuildIncubator()
        {
            modalTitle.text = $"Инкубатор   ·   <color=#ffd84a>{g.money} мон.</color>";
            var green = new Color(0.25f, 0.75f, 0.4f);
            var muted = new Color(0.65f, 0.8f, 0.95f);

            Header("Камеры роста");
            CardGrid(g.incubator, 3, 150, (cell, slot) =>
            {
                var c = Card(cell, slot.def == null ? new Color(0.3f, 0.4f, 0.5f) : green);
                var portrait = Portrait(c, null, Color.white, new Vector2(0.03f, 0.04f), new Vector2(0.34f, 0.6f));
                var text = Label(c, "", 18, Color.white, TextAnchor.UpperLeft, new Vector2(0.37f, 0.36f), new Vector2(0.97f, 0.9f));
                Panel(c, "BarBack", new Color(0.03f, 0.06f, 0.05f), new Vector2(0.36f, 0.14f), new Vector2(0.96f, 0.3f)).raycastTarget = false;
                var fill = Panel(c, "Bar", green, new Vector2(0.36f, 0.14f), new Vector2(0.36f, 0.3f));
                fill.raycastTarget = false;
                incubRows.Add((slot, text, fill.rectTransform, portrait));
            });
            UpdateIncubRows();

            Header("Ресурс для следующего монстра — с аукциона и магов");
            CardGrid(new[] { Attr.None, Attr.Fire, Attr.Stone, Attr.Troll }, 4, 92, (cell, a) =>
            {
                var have = a == Attr.None || g.resources[a] > 0;
                var chosen = g.incubAttr == a;
                var label = a == Attr.None ? "Без ресурса" : $"{DB.AttrName(a)} ×{g.resources[a]}\n<size=13>{DB.AttrEffect(a)} · {DB.StrongVs(a)}</size>";
                var b = Btn(cell, label, chosen ? new Color(0.2f, 0.45f, 0.62f) : have ? new Color(0.12f, 0.18f, 0.28f) : Gray,
                    () => { g.incubAttr = a; g.Notify(); }, Vector2.zero, Vector2.one, 16);
                b.interactable = have;
                if (!chosen) return;
                var o = b.gameObject.AddComponent<Outline>();
                o.effectColor = Color.yellow;
                o.effectDistance = new Vector2(2, -2);
            });

            var recipes = DB.Monsters.FindAll(m => !m.hireOnly);
            Header($"Рецепты — открыто {recipes.FindAll(m => g.unlocked.Contains(m.id)).Count} из {recipes.Count}. Чем сильнее монстр, тем дороже и дольше растёт");
            CardGrid(DB.Monsters.FindAll(m => !m.hireOnly), 4, 330, (cell, d) =>
            {
                var known = g.unlocked.Contains(d.id);
                var c = Card(cell, known ? new Color(0.7f, 0.25f, 0.25f) : Gray);
                var frames = SpriteLib.Clip(d.folder, "Idle", "Idle_2", "Walk");
                var img = Portrait(c, frames?[0], known ? Color.white : new Color(0.15f, 0.15f, 0.18f), new Vector2(0.2f, 0.54f), new Vector2(0.8f, 0.95f));
                if (known) portraits.Add((img, frames));
                Fit(Label(c, d.name, 19, known ? Color.white : Color.gray, TextAnchor.MiddleCenter, new Vector2(0.03f, 0.44f), new Vector2(0.97f, 0.53f))).fontStyle = FontStyle.Bold;
                Fit(Label(c, $"HP {d.hp} · броня {d.armor} · урон {d.damage}\n{(d.ranged ? "дальний бой · " : "")}растёт {d.grow} с" + (d.ability != null ? $"\n<color=#ffe14a>{DB.AbilityText(d.ability)}</color>" : ""), 15, muted,
                    TextAnchor.MiddleCenter, new Vector2(0.04f, 0.17f), new Vector2(0.96f, 0.43f)));
                var ok = known && g.money >= d.cost && g.FreeIncubator;
                Fit(Btn(c, known ? $"Вырастить · {d.cost}" : "рецепт на аукционе", ok ? new Color(0.15f, 0.45f, 0.22f) : Gray,
                    () => g.Incubate(d), new Vector2(0.08f, 0.03f), new Vector2(0.92f, 0.15f), 16), ok);
            });
            if (!g.FreeIncubator) TextRow("<color=#ff8080>Все камеры заняты — дождитесь, пока монстр вырастет.</color>");
        }

        // ---------- end of the day: the manager walks out into the night city, and back at dawn ----------

        GameObject night;
        CanvasGroup nightGroup;
        Image nightHero;
        Image[] nightStars;
        Sprite[] nightWalk;
        float nightStart;
        bool morning;
        const float NightLength = 5.5f, MorningLength = 3.8f;
        static Texture2D cityTex;

        public void ShowNightfall() => BuildNight(false);

        void BuildNight(bool dawn)
        {
            morning = dawn;
            if (night) Destroy(night);
            CloseModal();
            var root = Panel(canvas, "Night", new Color(0.03f, 0.04f, 0.1f), Vector2.zero, Vector2.one);
            night = root.gameObject;
            nightGroup = night.AddComponent<CanvasGroup>();
            nightGroup.alpha = 0;
            var t = root.transform;
            var dusk = Panel(t, "Dusk", dawn ? new Color(0.75f, 0.4f, 0.35f, 0.55f) : new Color(0.35f, 0.12f, 0.35f, 0.5f), new Vector2(-0.2f, 0.05f), new Vector2(1.2f, 0.65f));
            dusk.sprite = UiArt.Glow;
            dusk.raycastTarget = false;
            nightStars = new Image[50];
            for (var i = 0; i < nightStars.Length; i++)
            {
                var x = Random.value;
                var y = Random.Range(0.45f, 0.98f);
                nightStars[i] = Panel(t, "Star", Color.white, new Vector2(x, y), new Vector2(x + 0.0025f, y + 0.0045f));
                nightStars[i].raycastTarget = false;
            }
            var mg = Panel(t, "MoonGlow", new Color(1f, 0.95f, 0.7f, 0.3f), new Vector2(0.68f, 0.58f), new Vector2(0.92f, 0.98f));
            mg.sprite = UiArt.Glow;
            mg.raycastTarget = false;
            var moon = Panel(t, "Moon", new Color(0.96f, 0.93f, 0.78f), new Vector2(0.765f, 0.71f), new Vector2(0.835f, 0.85f));
            moon.sprite = SpriteLib.Circle;
            moon.preserveAspect = true;
            moon.raycastTarget = false;
            var city = Box(t, "City", new Vector2(0, 0.08f), new Vector2(1, 0.52f)).gameObject.AddComponent<RawImage>();
            city.texture = cityTex ? cityTex : cityTex = CityTexture();
            city.raycastTarget = false;
            Panel(t, "Ground", new Color(0.05f, 0.04f, 0.06f), Vector2.zero, new Vector2(1, 0.1f)).raycastTarget = false;
            // the dungeon's door, its sign turned to "closed" for the night
            var door = Panel(t, "Door", new Color(0.24f, 0.22f, 0.27f), new Vector2(0.05f, 0.1f), new Vector2(0.17f, 0.37f));
            door.raycastTarget = false;
            Panel(door.transform, "Dark", dawn ? new Color(0.25f, 0.12f, 0.05f) : Color.black, new Vector2(0.17f, 0f), new Vector2(0.83f, 0.86f)).raycastTarget = false;
            var sign = Panel(t, "Sign", new Color(0.35f, 0.2f, 0.1f), new Vector2(0.06f, 0.38f), new Vector2(0.16f, 0.43f));
            sign.raycastTarget = false;
            Label(sign.transform, dawn ? "ОТКРЫТО" : "ЗАКРЫТО", 18, dawn ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.5f, 0.4f), TextAnchor.MiddleCenter, Vector2.zero, Vector2.one).fontStyle = FontStyle.Bold;
            nightHero = Panel(t, "Hero", Color.white, new Vector2(0.08f, 0.1f), new Vector2(0.16f, 0.28f));
            nightHero.preserveAspect = true;
            nightHero.raycastTarget = false;
            nightWalk = SpriteLib.Clip("Hero", "Walk");
            var title = Label(t, dawn ? $"День {g.level + 1}" : $"Конец дня {g.level}", 60, Parchment, TextAnchor.MiddleCenter, new Vector2(0.15f, 0.76f), new Vector2(0.85f, 0.92f));
            title.fontStyle = FontStyle.Bold;
            title.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(3, -3);
            Label(t, dawn ? $"Рассвет. {g.managerName} спускается обратно в подземелье. Лаплас ждёт новых жертв."
                          : $"Подземелье закрыто на ночь. {g.managerName} выбирается в город Сумрак: до утра открыты аукцион и казино.",
                30, new Color(0.85f, 0.8f, 0.95f), TextAnchor.MiddleCenter, new Vector2(0.08f, 0.6f), new Vector2(0.92f, 0.76f));
            Label(t, "щёлкните, чтобы продолжить", 16, new Color(0.55f, 0.5f, 0.6f), TextAnchor.MiddleCenter, new Vector2(0.35f, 0.02f), new Vector2(0.65f, 0.07f));
            nightStart = Time.unscaledTime;
            night.transform.SetAsLastSibling();
        }

        void UpdateNight()
        {
            var t = Time.unscaledTime - nightStart;
            var len = morning ? MorningLength : NightLength;
            nightGroup.alpha = Mathf.Clamp01(t / 0.8f) * (morning ? Mathf.Clamp01((len - t) / 0.7f) : 1f);
            for (var i = 0; i < nightStars.Length; i++)
                nightStars[i].color = new Color(1f, 1f, 0.9f, (morning ? 0.35f : 0.7f) * (0.5f + 0.5f * Mathf.Sin(t * 2.3f + i * 1.7f)));
            // the manager walks out of the door towards the town, or back into it at dawn
            var k = Mathf.Clamp01((t - 0.7f) / (len - 1.4f));
            var x = morning ? Mathf.Lerp(0.6f, 0.08f, k) : Mathf.Lerp(0.08f, 0.6f, k);
            var rt = nightHero.rectTransform;
            rt.anchorMin = new Vector2(x, 0.1f);
            rt.anchorMax = new Vector2(x + 0.08f, 0.28f);
            rt.localScale = new Vector3(morning ? -1f : 1f, 1f, 1f);
            nightHero.color = new Color(1f, 1f, 1f, morning ? Mathf.Clamp01((1f - k) * 6f) : Mathf.Clamp01(k * 6f));
            if (k < 1f) Animate(nightHero, nightWalk);
            var skip = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && t > 0.4f;
            if (t < len && !skip) return;
            Destroy(night);
            night = null;
            if (morning) g.NextLevel();
            else { open = Modal.City; modal.gameObject.SetActive(true); modalClose.gameObject.SetActive(false); RebuildModal(); }
        }

        // The town of Sumrak at night: two rows of roofs with a few lit windows and a clock tower.
        static Texture2D CityTexture()
        {
            const int w = 320, h = 96;
            var px = new Color[w * h];
            var rnd = new System.Random(7);
            void Set(int x, int y, Color c) { if (x >= 0 && x < w && y >= 0 && y < h) px[y * w + x] = c; }
            for (var layer = 0; layer < 2; layer++)
            {
                var body = layer == 0 ? new Color(0.1f, 0.09f, 0.17f) : new Color(0.045f, 0.04f, 0.08f);
                var x = layer * 9 - 6;
                while (x < w)
                {
                    var bw = 14 + rnd.Next(22);
                    var bh = (layer == 0 ? 34 : 14) + rnd.Next(layer == 0 ? 36 : 30);
                    for (var yy = 0; yy < bh; yy++) for (var xx = 0; xx < bw; xx++) Set(x + xx, yy, body);
                    var peaked = rnd.Next(3) > 0;
                    if (peaked) for (var r = 0; r < bw / 2; r++) for (var xx = r; xx < bw - r; xx++) Set(x + xx, bh + r, body);
                    if (rnd.Next(2) == 0) for (var yy = 0; yy < 7; yy++) { Set(x + bw - 5, bh + yy, body); Set(x + bw - 4, bh + yy, body); } // chimney
                    for (var wy = 4; wy < bh - 4; wy += 7)
                        for (var wx = 3; wx < bw - 3; wx += 6)
                            if (rnd.NextDouble() < (layer == 0 ? 0.12 : 0.28))
                            {
                                var lit = rnd.NextDouble() < 0.8 ? new Color(1f, 0.78f, 0.35f) : new Color(0.6f, 0.75f, 1f);
                                if (layer == 0) lit *= 0.6f;
                                lit.a = 1f;
                                for (var yy = 0; yy < 3; yy++) { Set(x + wx, wy + yy, lit); Set(x + wx + 1, wy + yy, lit); }
                            }
                    x += bw + rnd.Next(4);
                }
            }
            // the clock tower
            var tower = new Color(0.06f, 0.05f, 0.1f);
            for (var y = 0; y < 86; y++) for (var x = 214; x < 228; x++) Set(x, y, tower);
            for (var r = 0; r < 8; r++) for (var x = 214 + r; x < 228 - r; x++) Set(x, 86 + r, tower);
            for (var y = 66; y < 77; y++) for (var x = 215; x < 227; x++) if ((x - 220.5f) * (x - 220.5f) + (y - 71.5f) * (y - 71.5f) < 22f) Set(x, y, new Color(0.95f, 0.85f, 0.55f));
            Set(220, 72, tower); Set(220, 73, tower); Set(220, 74, tower); Set(221, 72, tower); Set(222, 72, tower);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        void BuildCity()
        {
            modalTitle.text = $"Ночь после дня {g.level}. Город Сумрак   ·   <color=#ffd84a>{g.money} мон.</color>";
            TextRow($"Лаплас доволен жертвами и платит зарплату: <color=#ffd84a>+{g.lastSalary}</color>.   Ударов по вратам за день: <b>{g.gateHits}</b>.   Печатей осталось: <b>{g.lives}</b>.", 40);
            if (g.rewards.Count > 0)
            {
                Header("Дар Лапласа — выберите один");
                for (var i = 0; i < g.rewards.Count; i++)
                {
                    var k = i;
                    ActionRow($"<b>{g.rewards[i].title}</b> — {g.rewards[i].desc}", "Взять", () => g.TakeReward(k), true, new Color(0.45f, 0.3f, 0.55f));
                }
            }
            Header("Куда пойти этой ночью?");
            ActionRow("<b>Ночной аукцион</b> — рецепты, монстры и ресурсы для подземелья", "На аукцион", () => { open = Modal.Auction; RebuildModal(); }, true, new Color(0.5f, 0.38f, 0.08f));
            ActionRow("<b>Казино «Кость Лапласа»</b> — приумножить богатство или спустить всё", "В казино", () => { open = Modal.Casino; casinoMsg = ""; RebuildModal(); }, true, new Color(0.42f, 0.12f, 0.35f));
            Header("Итоги дня");
            var best = "";
            foreach (var (k, v) in g.roomStats) if (best == "" || v > g.roomStats[best]) best = k;
            var bestTrap = "";
            foreach (var (k, v) in g.trapStats) if (bestTrap == "" || v > g.trapStats[bestTrap]) bestTrap = k;
            Monster star = null;
            foreach (var room in g.rooms)
                foreach (var m in room.monsters)
                    if (m && !m.Dead && (!star || m.mlevel * 10 + m.xp > star.mlevel * 10 + star.xp)) star = m;
            TextRow($"Самая смертоносная комната: <b>{(best == "" ? "—" : $"{best} ({g.roomStats[best]})")}</b>   ·   " +
                    $"Лучшая ловушка: <b>{(bestTrap == "" ? "—" : $"{bestTrap} ({g.trapStats[bestTrap]} раз)")}</b>", 34);
            TextRow($"Ветеран подземелья: <b>{(star ? star.name : "—")}</b>   ·   Сундуков в подземелье: <b>{g.ChestCount}</b>   ·   В темнице: <b>{g.prisoners.Count}</b>", 34);
            var r = Row(64);
            Btn(r, $"Спуститься в подземелье: день {g.level + 1} →", new Color(0.12f, 0.45f, 0.2f), () => BuildNight(true), new Vector2(0.2f, 0.08f), new Vector2(0.8f, 0.92f), 26);
        }

        // ---------- casino «Кость Лапласа» ----------

        int casinoBet = 50, casinoStake, casinoPick = -1;
        float spinEnd;
        string casinoMsg = "", casinoWheelText = "крутите колесо";
        Text casinoWheel;
        bool Spinning => casinoPick >= 0;

        void BuildCasino()
        {
            modalTitle.text = $"Казино «Кость Лапласа»   ·   <color=#ffd84a>{g.money} мон.</color>";
            TextRow("Дым, свечи и стук костей. Говорят, хозяин казино — старый должник Лапласа. Играют на ваши монеты.", 40);
            Header($"Ставка: {casinoBet} мон.");
            var bets = Row(48);
            var options = new[] { 25, 50, 100, 250, 500 };
            for (var i = 0; i < options.Length; i++)
            {
                var b = options[i];
                Btn(bets, b.ToString(), b == casinoBet ? new Color(0.62f, 0.47f, 0.1f) : new Color(0.2f, 0.16f, 0.12f), () => { casinoBet = b; RebuildModal(); },
                    new Vector2(i / 6f + 0.004f, 0.05f), new Vector2((i + 1) / 6f - 0.004f, 0.95f), 20).interactable = g.money >= b && !Spinning;
            }
            Btn(bets, "Ва-банк", new Color(0.5f, 0.1f, 0.1f), () => { casinoBet = g.money; RebuildModal(); }, new Vector2(5 / 6f + 0.004f, 0.05f), new Vector2(1f, 0.95f), 20).interactable = g.money > 0 && !Spinning;
            var ok = !Spinning && casinoBet > 0 && g.money >= casinoBet;
            Header("Рулетка: красное и чёрное платят ×2, череп (зеро) — ×30");
            casinoWheel = Label(Row(70), casinoWheelText, 40, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
            casinoWheel.fontStyle = FontStyle.Bold;
            var spin = Row(52);
            Btn(spin, "На красное ×2", new Color(0.55f, 0.08f, 0.08f), () => Spin(1), new Vector2(0, 0.05f), new Vector2(0.32f, 0.95f), 20).interactable = ok;
            Btn(spin, "На чёрное ×2", new Color(0.12f, 0.12f, 0.14f), () => Spin(2), new Vector2(0.34f, 0.05f), new Vector2(0.66f, 0.95f), 20).interactable = ok;
            Btn(spin, "На череп ×30", new Color(0.35f, 0.15f, 0.5f), () => Spin(0), new Vector2(0.68f, 0.05f), new Vector2(1f, 0.95f), 20).interactable = ok;
            Header("Кости: две ваши кости против двух у крупье. Больше — ×2, поровну — ставка назад");
            ActionRow("Бросить кости против крупье", $"Бросить · {casinoBet}", () => Spin(3), ok, new Color(0.45f, 0.3f, 0.12f));
            if (casinoMsg != "") TextRow(casinoMsg, 44);
            var back = Row(60);
            Btn(back, "← Обратно в город", StoneTint, () => { open = Modal.City; RebuildModal(); }, new Vector2(0.3f, 0.08f), new Vector2(0.7f, 0.92f), 22).interactable = !Spinning;
        }

        void Spin(int pick)
        {
            if (Spinning || casinoBet <= 0 || g.money < casinoBet) return;
            g.money -= casinoBet;
            casinoStake = casinoBet;
            casinoPick = pick;
            spinEnd = Time.unscaledTime + 1.5f;
            casinoMsg = "";
            Sfx.Coin();
            RebuildModal();
        }

        static bool RedNumber(int n) => n is 1 or 3 or 5 or 7 or 9 or 12 or 14 or 16 or 18 or 19 or 21 or 23 or 25 or 27 or 30 or 32 or 34 or 36;
        static string WheelFace(int n) => n == 0 ? "<color=#c080ff>0 · ЧЕРЕП</color>" : RedNumber(n) ? $"<color=#ff4a4a>{n} · КРАСНОЕ</color>" : $"<color=#cfcfcf>{n} · ЧЁРНОЕ</color>";

        void UpdateCasino()
        {
            if (!Spinning || !casinoWheel) return;
            if (Time.unscaledTime < spinEnd)
            {
                casinoWheel.text = casinoPick == 3
                    ? $"{Random.Range(1, 7)} + {Random.Range(1, 7)}   против   {Random.Range(1, 7)} + {Random.Range(1, 7)}"
                    : WheelFace(Random.Range(0, 37));
                return;
            }
            var pick = casinoPick;
            casinoPick = -1;
            int win;
            if (pick == 3)
            {
                int a = Random.Range(1, 7), b = Random.Range(1, 7), c = Random.Range(1, 7), d = Random.Range(1, 7);
                casinoWheelText = $"Вы: {a} + {b} = {a + b}     Крупье: {c} + {d} = {c + d}";
                win = a + b > c + d ? casinoStake * 2 : a + b == c + d ? casinoStake : 0;
            }
            else
            {
                var n = Random.Range(0, 37);
                casinoWheelText = WheelFace(n);
                var color = n == 0 ? 0 : RedNumber(n) ? 1 : 2;
                win = color != pick ? 0 : pick == 0 ? casinoStake * 30 : casinoStake * 2;
            }
            g.money += win;
            casinoMsg = win > casinoStake ? $"<color=#7dff7d><b>Выигрыш! +{win - casinoStake} мон.</b></color>"
                : win == casinoStake ? "Ничья — ставка вернулась."
                : $"<color=#ff7070>Проигрыш: −{casinoStake} мон.</color>  Где-то в темноте тихо смеётся Лаплас.";
            if (win > casinoStake) Sfx.Fanfare();
            if (casinoBet > g.money) casinoBet = g.money >= 25 ? 25 : g.money;
            g.Notify();
            RebuildModal();
        }

        void BuildAuction()
        {
            modalTitle.text = $"Ночной аукцион   ·   <color=#ffd84a>{g.money} мон.</color>";
            TextRow("В подвале таверны «Сломанный меч» продают то, о чём не говорят днём.", 36);
            Header("Лоты");
            foreach (var lot in g.lots)
            {
                var l = lot;
                ActionRow(l.title, l.sold ? "Куплено" : $"{l.price} мон.", () => g.BuyLot(l), !l.sold && g.money >= l.price && !(l.needsHand && g.HandFull), new Color(0.5f, 0.38f, 0.08f));
            }
            var r = Row(64);
            Btn(r, "← Обратно в город", StoneTint, () => { open = Modal.City; RebuildModal(); }, new Vector2(0.3f, 0.08f), new Vector2(0.7f, 0.92f), 24);
        }

        void BuildGameOver()
        {
            modalTitle.text = "Игра окончена";
            TextRow($"Последняя печать врат сломана. Лаплас расторг договор с {g.managerName}. ИИлософский камень достанется другому.", 60);
            TextRow($"Пройдено уровней: {g.level - 1}.   Жертв на последнем уровне: {g.kills}/{g.Goal}.");
            TextRow($"Счёт: <color=#ffd84a><b>{g.Score}</b></color>.   Души: <color=#c8a0ff><b>{Meta.Souls}</b></color> — потратьте их в «Исследованиях» главного меню.");
            var r = Row(64);
            Btn(r, "Начать заново", new Color(0.45f, 0.12f, 0.12f), g.Restart, new Vector2(0.3f, 0.08f), new Vector2(0.7f, 0.92f), 26);
        }
    }
}
