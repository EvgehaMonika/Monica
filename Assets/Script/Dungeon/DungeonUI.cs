using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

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
        static readonly Color Cyan = new(0.55f, 0.9f, 1f);             // ink of the magic blueprint
        static readonly Color Gold = new(1f, 0.82f, 0.45f);            // titles and headers on stone
        static readonly Color Parchment = new(0.96f, 0.9f, 0.78f);     // text on buttons
        static readonly Color StoneTint = new(0.34f, 0.31f, 0.29f);    // brick panels
        static readonly Color StoneDeep = new(0.22f, 0.2f, 0.19f);     // panels that hold a lot of text
        static readonly Color Gray = new(0.25f, 0.25f, 0.28f);

        enum Modal { None, Trader, Incubator, Auction, GameOver }

        DungeonGame g;
        Font font;
        Camera cam;
        RectTransform canvas, blueprint, roomView, handRow, modal, modalContent, markerLayer;
        RawImage grid;
        Text stats, logText, roomInfo, pauseLabel, pausedBanner, modalTitle, fameText, nextPartyText, toastText, expandLabel;
        Button modalClose, expandBtn, wrathBtn, traderBtn, speedBtn;
        GameObject pauseOverlay;
        Text wrathLabel;
        GameObject toastPanel;
        float toastUntil, shake;

        public Room Viewing => viewing;
        public static bool SkipMenu;

        GameObject menu, help;
        bool started;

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
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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
            ShowMenu(!started);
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
            var t = Box(parent, "Text", min, max).gameObject.AddComponent<Text>();
            t.font = font;
            t.text = s;
            t.fontSize = size;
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

        static Texture2D GridTexture()
        {
            // Major line every 4 cells, faint minor lines in between.
            const int n = 80;
            var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var px = new Color[n * n];
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                    px[y * n + x] = x == 0 || y == 0 ? new Color(0.45f, 0.75f, 1f, 0.2f)
                        : x % 20 == 0 || y % 20 == 0 ? new Color(0.45f, 0.75f, 1f, 0.07f)
                        : Color.clear;
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        static Texture2D VignetteTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var d = new Vector2(x / (n - 1f) - 0.5f, y / (n - 1f) - 0.5f).magnitude * 2f;
                    px[y * n + x] = new Color(0, 0.02f, 0.06f, Mathf.SmoothStep(0.55f, 1.4f, d) * 0.7f);
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        // ---------- screens ----------

        void BuildTopBar()
        {
            var bar = Framed(canvas, "TopBar", StoneTint, new Vector2(0, 0.94f), Vector2.one).transform;
            stats = Label(bar, "", 17, Parchment, TextAnchor.MiddleLeft, new Vector2(0.012f, 0), new Vector2(0.555f, 1));
            stats.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.9f);
            speedBtn = Btn(bar, $"×{GameSettings.Speed}", new Color(0.3f, 0.32f, 0.36f), CycleSpeed, new Vector2(0.56f, 0.1f), new Vector2(0.6f, 0.9f), 20);
            topSpeedLabel = speedBtn.GetComponentInChildren<Text>();
            Btn(bar, "Меню", new Color(0.25f, 0.25f, 0.3f), () => ShowMenu(true), new Vector2(0.605f, 0.1f), new Vector2(0.665f, 0.9f), 20);
            traderBtn = Btn(bar, "Торговец", new Color(0.45f, 0.3f, 0.12f), () => OpenModal(Modal.Trader), new Vector2(0.67f, 0.1f), new Vector2(0.77f, 0.9f));
            Btn(bar, "Инкубатор", new Color(0.2f, 0.36f, 0.18f), () => OpenModal(Modal.Incubator), new Vector2(0.78f, 0.1f), new Vector2(0.88f, 0.9f));
            pauseLabel = Btn(bar, "Пауза", new Color(0.25f, 0.27f, 0.42f), TogglePause, new Vector2(0.89f, 0.1f), new Vector2(0.99f, 0.9f)).GetComponentInChildren<Text>();
        }

        void BuildBlueprint()
        {
            blueprint = Panel(canvas, "Blueprint", new Color(0.05f, 0.14f, 0.29f, 1f), new Vector2(0, 0.14f), new Vector2(1, 0.94f)).rectTransform;
            grid = Box(blueprint, "Grid", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            grid.texture = GridTexture();
            grid.raycastTarget = false;
            var vignette = Box(blueprint, "Vignette", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            vignette.texture = VignetteTexture();
            vignette.raycastTarget = false;

            // Ground levels: a dashed line between floors and the floor number on the left.
            var faint = new Color(0.55f, 0.85f, 1f, 0.18f);
            Panel(blueprint, "Surface", new Color(0.55f, 0.85f, 1f, 0.5f), new Vector2(0, 0.935f), new Vector2(1, 0.938f)).raycastTarget = false;
            fameText = Label(blueprint, "", 15, new Color(0.75f, 0.9f, 1f, 0.95f), TextAnchor.MiddleLeft, new Vector2(0.008f, 0.94f), new Vector2(0.31f, 1f));
            float[] floors = { 0.86f, 0.68f, 0.49f, 0.30f, 0.11f };
            string[] numerals = { "I", "II", "III", "IV", "V" };
            for (var i = 0; i < floors.Length; i++)
            {
                Label(blueprint, $"ЯРУС\n{numerals[i]}", 15, new Color(0.6f, 0.85f, 1f, 0.55f), TextAnchor.MiddleCenter,
                    new Vector2(0.004f, floors[i] - 0.05f), new Vector2(0.06f, floors[i] + 0.05f));
                if (i == 0) continue;
                var y = (floors[i - 1] + floors[i]) / 2f;
                for (var x = 0.065f; x < 0.995f; x += 0.02f)
                    Panel(blueprint, "Dash", faint, new Vector2(x, y), new Vector2(x + 0.01f, y + 0.002f)).raycastTarget = false;
            }

            // Corridors as tunnels: a wide dim body with a bright centre line, bending at right angles.
            var tunnel = CorridorLines("Tunnels", 16f, new Color(0.02f, 0.06f, 0.14f, 0.9f));
            var wall = CorridorLines("TunnelWalls", 20f, new Color(0.45f, 0.8f, 1f, 0.35f));
            var core = CorridorLines("TunnelCore", 3f, new Color(0.6f, 0.9f, 1f, 0.9f));
            wall.transform.SetSiblingIndex(tunnel.transform.GetSiblingIndex()); // walls under the dark body
            tunnels = new[] { wall, tunnel, core };
            RebuildTunnels();

            Label(blueprint, "МАГИЧЕСКИЙ ЧЕРТЁЖ ПОДЗЕМЕЛЬЯ", 28, Cyan, TextAnchor.MiddleCenter, new Vector2(0.3f, 0.94f), new Vector2(0.7f, 1f)).fontStyle = FontStyle.Bold;
            Label(blueprint, "<color=#ff5a4a>●</color> авантюристы   <color=#ffe14a>●</color> бегут   <color=#5aff78>●</color> монстры   ·   нажмите на комнату, чтобы войти", 15,
                new Color(0.7f, 0.88f, 1f, 0.9f), TextAnchor.MiddleRight, new Vector2(0.7f, 0.94f), new Vector2(0.995f, 1f));

            foreach (var r in g.rooms)
            {
                var room = r;
                var bg = Panel(blueprint, r.name, new Color(0.06f, 0.17f, 0.34f, 0.96f), r.pos - RoomSize / 2, r.pos + RoomSize / 2);
                var outline = bg.gameObject.AddComponent<Outline>();
                outline.effectColor = Cyan;
                outline.effectDistance = new Vector2(2, -2);
                var b = bg.gameObject.AddComponent<Button>();
                b.targetGraphic = bg;
                b.onClick.AddListener(() => { if (room.locked) g.BuildRoom(room); else ShowRoom(room); });
                var stripe = Panel(bg.transform, "Stripe", RoomColor(r.type), new Vector2(0, 0.74f), Vector2.one);
                stripe.raycastTarget = false;
                Label(stripe.transform, r.name, 17, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one).fontStyle = FontStyle.Bold;
                var label = Label(bg.transform, "", 14, new Color(0.78f, 0.92f, 1f), TextAnchor.UpperCenter, new Vector2(0.03f, 0.4f), new Vector2(0.97f, 0.72f));
                roomWidgets.Add((r, outline, label, bg.gameObject.AddComponent<CanvasGroup>()));
            }
            markerLayer = Box(blueprint, "Markers", Vector2.zero, Vector2.one);
            Torch(blueprint, new Vector2(0.285f, 0.955f), 44);
            Torch(blueprint, new Vector2(0.715f, 0.955f), 44);

            // Who comes next: lets the player prepare the right monsters and traps.
            var next = Framed(blueprint, "NextParty", StoneDeep, new Vector2(0.065f, 0.015f), new Vector2(0.29f, 0.2f));
            next.raycastTarget = false;
            nextPartyText = Label(next.transform, "", 15, Parchment, TextAnchor.UpperLeft, new Vector2(0.06f, 0.08f), new Vector2(0.95f, 0.92f));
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

        void BuildRoomView()
        {
            roomView = Box(canvas, "RoomView", new Vector2(0, 0.14f), new Vector2(1, 0.94f));
            var info = Framed(roomView, "Info", new Color(0.22f, 0.2f, 0.19f, 0.9f), new Vector2(0.005f, 0.5f), new Vector2(0.3f, 0.99f));
            Btn(info.transform, "← К чертежу", new Color(0.22f, 0.3f, 0.42f), ShowBlueprint, new Vector2(0.05f, 0.85f), new Vector2(0.62f, 0.96f), 22);
            roomInfo = Label(info.transform, "", 18, Parchment, TextAnchor.UpperLeft, new Vector2(0.06f, 0.04f), new Vector2(0.95f, 0.83f));
            expandBtn = Btn(roomView, "", new Color(0.2f, 0.35f, 0.25f), () => g.Expand(viewing), new Vector2(0.005f, 0.43f), new Vector2(0.3f, 0.49f), 18);
            expandLabel = expandBtn.GetComponentInChildren<Text>();
            wrathBtn = Btn(roomView, "", new Color(0.55f, 0.1f, 0.1f), () => g.BossWrath(viewing), new Vector2(0.005f, 0.36f), new Vector2(0.3f, 0.42f), 18);
            wrathLabel = wrathBtn.GetComponentInChildren<Text>();
            Label(roomView, "Выберите карту внизу и нажмите на светящуюся ячейку (ловушку — в любое место пола).\nНажмите на поставленное, чтобы забрать обратно в руку.", 18,
                new Color(1, 1, 1, 0.9f), TextAnchor.UpperRight, new Vector2(0.4f, 0.9f), new Vector2(0.995f, 0.995f));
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
            logText = Label(logBg.transform, "", 14, Parchment, TextAnchor.LowerLeft, new Vector2(0.05f, 0.1f), new Vector2(0.96f, 0.92f));

            // While paused only the incubator works: this veil swallows every click below the top bar.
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
            var b = Btn(menu.transform, text, color, click, new Vector2(0.38f, 0.5f), new Vector2(0.62f, 0.57f), 30);
            menuButtons.Add(((RectTransform)b.transform, visible));
        }

        void BuildMenu()
        {
            var bg = Panel(canvas, "Menu", new Color(0.42f, 0.36f, 0.33f, 1f), Vector2.zero, Vector2.one);
            bg.sprite = UiArt.Bricks;
            bg.type = Image.Type.Tiled;
            bg.pixelsPerUnitMultiplier = 0.35f;
            menu = bg.gameObject;
            Torch(bg.transform, new Vector2(0.27f, 0.45f), 120);
            Torch(bg.transform, new Vector2(0.73f, 0.45f), 120);
            var vignette = Box(bg.transform, "Vignette", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            vignette.texture = VignetteTexture();
            vignette.raycastTarget = false;

            var title = Label(bg.transform, "МЕНЕДЖЕР ПОДЗЕМЕЛЬЯ", 84, Gold, TextAnchor.MiddleCenter, new Vector2(0.1f, 0.74f), new Vector2(0.9f, 0.9f));
            title.fontStyle = FontStyle.Bold;
            title.gameObject.AddComponent<Outline>().effectColor = new Color(0.15f, 0.06f, 0.02f, 1f);
            title.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(5, -5);
            Label(bg.transform, "Расставляйте монстров и ловушки, приманивайте авантюристов сокровищами\nи приносите их в жертву боссу. Не дайте им добраться до вашего кабинета!", 24,
                Parchment, TextAnchor.MiddleCenter, new Vector2(0.1f, 0.64f), new Vector2(0.9f, 0.74f)).gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);

            var green = new Color(0.12f, 0.45f, 0.2f);
            MenuButton("Продолжить", green, () => ShowMenu(false), () => started);
            MenuButton("Продолжить сохранение", green, () =>
            {
                started = true;
                SaveSystem.Load(g);
                ShowMenu(false);
            }, () => !started && SaveSystem.Exists);
            MenuButton("Новая игра", !SaveSystem.Exists ? green : new Color(0.3f, 0.36f, 0.2f), () =>
            {
                started = true;
                SaveSystem.Delete();
                StartTutorial();
                ShowMenu(false);
            }, () => !started);
            MenuButton("Как играть", new Color(0.22f, 0.3f, 0.42f), () => help.SetActive(true), () => true);
            MenuButton("Настройки", new Color(0.3f, 0.32f, 0.36f), () => settingsPanel.SetActive(true), () => true);
            MenuButton("Начать заново", new Color(0.45f, 0.3f, 0.1f), () => { SaveSystem.Delete(); g.Restart(); }, () => started);
            MenuButton("Выход", new Color(0.42f, 0.12f, 0.12f), Quit, () => true);
            Label(bg.transform, "Игра сохраняется сама: в начале уровня, раз в минуту и при выходе в меню", 18, new Color(0.96f, 0.9f, 0.78f, 0.6f), TextAnchor.MiddleCenter, new Vector2(0.2f, 0.03f), new Vector2(0.8f, 0.08f));

            BuildHelp(bg.transform);
            BuildSettings(bg.transform);
        }

        void BuildHelp(Transform parent)
        {
            var h = Framed(parent, "Help", StoneDeep, new Vector2(0.15f, 0.08f), new Vector2(0.85f, 0.92f));
            help = h.gameObject;
            Label(h.transform, "Как играть", 40, Gold, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.88f), new Vector2(0.95f, 0.98f)).fontStyle = FontStyle.Bold;
            Label(h.transform,
                "• <b>Чертёж</b> показывает подземелье: красные точки — авантюристы, зелёные — ваши монстры. Нажмите на комнату, чтобы войти. Тусклые комнаты можно пристроить за деньги.\n" +
                "• <b>Карты</b> внизу: выберите карту и нажмите на светящуюся ячейку. Монстров — в комнаты монстров, сокровища — в сокровищницы, ловушки — в любое место пола.\n" +
                "• <b>Инкубатор</b> выращивает монстров. Ресурс с аукциона даёт атрибут: огонь, камень и кровь тролля бьют вдвое по классам, слабым к ним. У слизи, горгоны и кицунэ есть особые умения.\n" +
                "• <b>Торговец</b> скупает вещи погибших и продаёт ловушки и сокровища. Сокровища приманивают авантюристов — ставьте ловушки на пути к сундукам. Пойманных сетью держит <b>темница</b>: выкуп или жертва.\n" +
                "• <b>Следующий отряд</b> виден на чертеже заранее. Каждый третий уровень приходит герой. Раз за уровень можно обрушить <b>гнев босса</b> на комнату.\n" +
                "• Напуганные авантюристы бегут и разносят <b>слухи</b>: популярность растёт, приходят сильнее и чаще. Знакомые ловушки и монстров они обходят — переставляйте.\n" +
                "• Наберите нужное число <b>жертв</b> — получите зарплату и аукцион. Три прорыва к менеджеру — и вас уволят.",
                22, Parchment, TextAnchor.UpperLeft, new Vector2(0.06f, 0.14f), new Vector2(0.94f, 0.86f)).lineSpacing = 1.2f;
            Btn(h.transform, "Понятно", new Color(0.12f, 0.45f, 0.2f), () => help.SetActive(false), new Vector2(0.4f, 0.03f), new Vector2(0.6f, 0.11f), 26);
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
            Btn(p.transform, "Полный экран: вкл/выкл", c, () => Screen.fullScreen = !Screen.fullScreen, new Vector2(0.1f, 0.21f), new Vector2(0.9f, 0.33f), 26);
            Btn(p.transform, "Готово", new Color(0.12f, 0.45f, 0.2f), () => settingsPanel.SetActive(false), new Vector2(0.3f, 0.04f), new Vector2(0.7f, 0.15f), 26);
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
            // Stack the buttons that apply right now, top to bottom, without gaps.
            var y = 0.56f;
            foreach (var (rt, visible) in menuButtons)
            {
                var show = visible();
                rt.gameObject.SetActive(show);
                if (!show) continue;
                rt.anchorMin = new Vector2(0.38f, y);
                rt.anchorMax = new Vector2(0.62f, y + 0.07f);
                y -= 0.085f;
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

        void StartTutorial()
        {
            if (GameSettings.TutorialDone) return;
            tutorial = 0;
            g.tutorialHold = true;
            g.nextParty.Clear();
            g.nextParty.Add((DB.Rabble[1], 1, null)); // the very first visitor: one lonely beggar
        }

        string TutorialText => tutorial switch
        {
            0 => "Обучение 1/5 · Нажмите на комнату «Зал стражи» на чертеже (она мигает зелёным)",
            1 => "Обучение 2/5 · Выберите внизу карту монстра, например «Скелет-воин»",
            2 => "Обучение 3/5 · Нажмите на светящуюся ячейку в комнате — монстр встанет на неё",
            3 => "Обучение 4/5 · Ловушки ставятся в любое место пола: выберите «Шипы» и нажмите на пол",
            _ => "Обучение 5/5 · Готово! Отряд уже идёт — следите за ним на чертеже (Esc). Подробнее — «Как играть» в меню",
        };

        void UpdateTutorial()
        {
            if (tutorial < 0) return;
            var monsters = 0;
            var traps = 0;
            foreach (var r in g.rooms) { monsters += r.MonsterCount(); traps += r.traps.Count; }
            tutorialRoom = tutorial == 0 ? g.rooms[1] : null;
            if (tutorial == 0 && viewing != null && viewing.type == RoomType.Monster) tutorial = 1;
            else if (tutorial == 1 && g.Selected?.kind == CardKind.Monster) tutorial = 2;
            else if (tutorial == 2 && monsters > 0) tutorial = 3;
            else if (tutorial == 3 && traps > 0)
            {
                tutorial = 4;
                g.tutorialHold = false;
                g.spawnTimer = Mathf.Min(g.spawnTimer, 8f);
            }
            else if (tutorial == 4 && g.kills + g.parties.Count > 0 && g.spawnTimer > 10f)
            {
                tutorial = -1;
                GameSettings.TutorialDone = true;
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
            cam.rect = new Rect(0, 0.14f, 1, 0.8f);
            var size = Mathf.Min(5.4f, 9.6f / cam.aspect);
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

        void Update()
        {
            stats.text = $"Монеты: <color=#ffd84a>{g.money}</color>  Жертвы: {g.kills}/{g.Goal}  Ур. {g.level}  Популярность: {g.popularity:0}  " +
                         $"Интерес: {g.Interest:0.#}  Слухи: {g.rumors.Count}  Жизни: {g.lives}  Пленники: {g.prisoners.Count}/{DungeonGame.PrisonMax}  Добыча: {g.loot.Count}  Отряд через: {Mathf.Max(0, g.spawnTimer):0} с";
            pauseLabel.text = g.paused ? "Продолжить" : "Пауза";
            pauseOverlay.SetActive(g.paused);
            traderBtn.interactable = speedBtn.interactable = !g.paused;
            logText.text = string.Join("\n", g.log);
            UpdateTutorial();
            var toastOn = Time.unscaledTime < toastUntil;
            if (!toastOn && tutorial >= 0) toastText.text = TutorialText;
            toastPanel.SetActive((toastOn || tutorial >= 0) && open == Modal.None);

            if (viewing == null) UpdateBlueprint();
            else UpdateRoomView();
            if (open == Modal.Incubator) UpdateIncubRows();

            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame && !menu.activeSelf && !g.inAuction && !g.gameOver) TogglePause();
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (help.activeSelf) help.SetActive(false);
                else if (settingsPanel.activeSelf) settingsPanel.SetActive(false);
                else if (menu.activeSelf) { if (started) ShowMenu(false); }
                else if (open is Modal.Trader or Modal.Incubator) CloseModal();
                else if (viewing != null) ShowBlueprint();
                else if (open == Modal.None) ShowMenu(true);
            }
        }

        void UpdateBlueprint()
        {
            var size = blueprint.rect.size;
            grid.uvRect = new Rect(0, 0, size.x / 80f, size.y / 80f);
            nextPartyText.text = $"<color=#ff8a7a><b>СЛЕДУЮЩИЙ ОТРЯД</b></color> · через {Mathf.Max(0, g.spawnTimer):0} с\n{g.NextPartyText()}";
            fameText.text = $"Слава: <b>{g.Fame}</b> — идут {g.Visitors}\n<size=13>отряды по {g.PartySizeMin}–{g.PartySizeMax} чел., ур. {g.PartyLevel}, примерно раз в {g.SpawnInterval:0} с</size>";
            foreach (var (r, outline, label, group) in roomWidgets)
            {
                group.alpha = r.locked ? 0.45f : 1f;
                var flash = roomFlash.TryGetValue(r, out var until) && Time.unscaledTime < until;
                outline.effectColor = flash ? Color.red
                    : r.InBattle ? Color.Lerp(Color.red, Color.yellow, Mathf.PingPong(Time.unscaledTime * 3f, 1f))
                    : tutorialRoom == r ? Color.Lerp(Color.green, Color.white, Mathf.PingPong(Time.unscaledTime * 2f, 1f))
                    : Cyan;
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
            if (r.locked) return $"<color=#ffd84a>пристроить · {r.buildCost} мон.</color>\n<size=12>нажмите, чтобы выкопать</size>";
            var s = r.type switch
            {
                RoomType.Monster => $"монстры {r.MonsterCount()}/{r.slots.Length}",
                RoomType.Boss => $"здесь менеджер · стража {r.MonsterCount()}/{r.slots.Length}",
                RoomType.Treasure => $"сокровища {r.Count(r.treasures)}/{r.slots.Length}",
                _ => "сюда входят авантюристы",
            };
            if (r.traps.Count > 0) s += $"  <color=#c9a0ff>· ловушки {r.traps.Count}</color>";
            if (g.rumors.ContainsKey(r.index)) s += "  <color=#ffb347>· слухи</color>";
            return s;
        }

        void UpdateRoomView()
        {
            PlaceCamera();
            var r = viewing;
            var s = $"<size=26><b>{r.name}</b></size>\n<color=#9cf>{r.TypeName}</color>\n";
            if (r.InBattle) s += "<color=#ff5050><b>ИДЁТ БОЙ!</b></color>\n";
            foreach (var m in r.monsters)
                if (m && !m.Dead) s += $"• {m.name}  HP {m.hp:0}/{m.maxHp:0}  брн {m.armor:0}" + (m.mlevel < 3 ? $"  <color=#ffe14a>опыт {m.xp}/{3 * (m.mlevel + 1)}</color>" : "") + "\n";
            foreach (var t in r.traps) s += $"• ловушка «{t.def.name}»\n";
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
            wrathLabel.text = g.wrath > 0 ? $"Гнев босса (зарядов: {g.wrath})" : "Гнев босса — заряд на следующем уровне";
            wrathBtn.interactable = g.wrath > 0 && r.HasAdventurers();
            expandBtn.gameObject.SetActive(r.CanExpand);
            if (r.CanExpand)
            {
                expandLabel.text = $"Расширить комнату (+1 ячейка) · {r.ExpandCost} мон.";
                expandBtn.interactable = g.money >= r.ExpandCost;
            }

            var mouse = Mouse.current;
            if (open == Modal.None && mouse != null && mouse.leftButton.wasPressedThisFrame && !EventSystem.current.IsPointerOverGameObject())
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

        void RebuildHand()
        {
            Clear(handRow);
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
                var b = Btn(handRow, "", sel ? Color.Lerp(card.Color, Color.white, 0.35f) : card.Color, () => g.Select(idx), Vector2.zero, Vector2.one, 13);
                b.GetComponentInChildren<Text>().text = $"<b>{card.Title}</b>\n{card.Details}";
                b.gameObject.AddComponent<LayoutElement>().preferredWidth = 106;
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
            CardGrid(DB.Monsters.FindAll(m => !m.hireOnly), 4, 250, (cell, d) =>
            {
                var known = g.unlocked.Contains(d.id);
                var c = Card(cell, known ? new Color(0.7f, 0.25f, 0.25f) : Gray);
                var frames = SpriteLib.Clip(d.folder, "Idle", "Idle_2", "Walk");
                var img = Portrait(c, frames?[0], known ? Color.white : new Color(0.15f, 0.15f, 0.18f), new Vector2(0.2f, 0.43f), new Vector2(0.8f, 0.83f));
                if (known) portraits.Add((img, frames));
                Label(c, d.name, 19, known ? Color.white : Color.gray, TextAnchor.MiddleCenter, new Vector2(0.03f, 0.33f), new Vector2(0.97f, 0.43f)).fontStyle = FontStyle.Bold;
                Label(c, $"HP {d.hp} · брн {d.armor} · урон {d.damage}{(d.ranged ? " · дальн." : "")}\nрастёт {d.grow} с" + (d.ability != null ? $"\n<color=#ffe14a>{DB.AbilityText(d.ability)}</color>" : ""), 14, muted,
                    TextAnchor.MiddleCenter, new Vector2(0.03f, 0.19f), new Vector2(0.97f, 0.33f));
                var ok = known && g.money >= d.cost && g.FreeIncubator;
                Btn(c, known ? $"Вырастить · {d.cost}" : "рецепт — на аукционе", ok ? new Color(0.15f, 0.45f, 0.22f) : Gray,
                    () => g.Incubate(d), new Vector2(0.08f, 0.04f), new Vector2(0.92f, 0.17f), 16).interactable = ok;
            });
            if (!g.FreeIncubator) TextRow("<color=#ff8080>Все камеры заняты — дождитесь, пока монстр вырастет.</color>");
        }

        void BuildAuction()
        {
            modalTitle.text = $"Уровень {g.level} пройден!  Аукцион";
            TextRow($"Босс доволен жертвами и платит зарплату: <color=#ffd84a>+{g.lastSalary}</color>.   Ваши монеты: <color=#ffd84a>{g.money}</color>", 40);
            Header("Итоги уровня");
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
            TextRow($"Ветеран подземелья: <b>{(star ? star.name : "—")}</b>   ·   Украдено авантюристами: <b>{g.stolenThisLevel} мон.</b>   ·   В темнице: <b>{g.prisoners.Count}</b>", 34);
            Header("Лоты");
            foreach (var lot in g.lots)
            {
                var l = lot;
                ActionRow(l.title, l.sold ? "Куплено" : $"{l.price} мон.", () => g.BuyLot(l), !l.sold && g.money >= l.price && !(l.needsHand && g.HandFull), new Color(0.5f, 0.38f, 0.08f));
            }
            var r = Row(64);
            Btn(r, $"Начать уровень {g.level + 1} →", new Color(0.12f, 0.45f, 0.2f), () => { CloseModal(); g.NextLevel(); }, new Vector2(0.25f, 0.08f), new Vector2(0.75f, 0.92f), 26);
        }

        void BuildGameOver()
        {
            modalTitle.text = "Игра окончена";
            TextRow("Авантюристы слишком часто добирались до вашего кабинета. Босс уволил менеджера подземелья.", 60);
            TextRow($"Пройдено уровней: {g.level - 1}.   Жертв на последнем уровне: {g.kills}/{g.Goal}.");
            var r = Row(64);
            Btn(r, "Начать заново", new Color(0.45f, 0.12f, 0.12f), g.Restart, new Vector2(0.3f, 0.08f), new Vector2(0.7f, 0.92f), 26);
        }
    }
}
