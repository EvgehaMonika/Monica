#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace Dungeon
{
    // Shoots the 1:50 trailer in Play mode: scripted shots of the real game cut with black intertitles, a letterbox,
    // a dark grade, and a score synthesized to the same timeline (Score.Cards), all written frame by frame into an MP4
    // with the editor's own encoder. Start it on the intro of a new game.
    public class TrailerDirector : MonoBehaviour
    {
        public const int Fps = 30, Rate = 48000, W = 1920, H = 1080;
        public const float Length = 110f;
        public static string OutDir;

        DungeonGame g;
        DungeonUI ui;
        MediaEncoder enc;
        int frame;
        float[] music;
        RenderTexture rt;
        Texture2D frameTex;
        bool recording, clampKills = true;

        Image black, grade, flash, barTop, barBottom;
        RawImage vignette;
        Text card, caption, title, subtitle, small;
        float captionFrom = -1, captionUntil = -1, titleFrom = -1;

        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        public static void Begin(string outDir)
        {
            OutDir = outDir;
            new GameObject("TrailerDirector").AddComponent<TrailerDirector>();
        }

        // ---------- reflection on the game's private parts ----------

        object Call(object o, string m, params object[] a) => o.GetType().GetMethod(m, Any).Invoke(o, a);
        void Set(object o, string f, object v) => o.GetType().GetField(f, Any).SetValue(o, v);
        T Get<T>(object o, string f) => (T)o.GetType().GetField(f, Any).GetValue(o);

        void Start()
        {
            g = DungeonGame.I;
            ui = g.GetComponent<DungeonUI>();
            Directory.CreateDirectory(OutDir);
            music = Score.Render(Length, Rate);
            Score.WriteWav(Path.Combine(OutDir, "trailer_music.wav"), music, Rate);
            var video = new VideoTrackAttributes { frameRate = new MediaRational(Fps), width = W, height = H, includeAlpha = false, bitRateMode = UnityEditor.VideoBitrateMode.High };
            var audio = new AudioTrackAttributes { sampleRate = new MediaRational(Rate), channelCount = 2, language = "ru" };
            enc = new MediaEncoder(Path.Combine(OutDir, "КАМЕНЬ ЛАПЛАСА — трейлер v2.mp4"), video, audio);
            // The screenshot already holds gamma-encoded colours; a linear target keeps the blit from encoding them twice
            // (that was the washed-out look of the first cut).
            rt = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            frameTex = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            BuildOverlay();
            GameSettings.Speed = 1;
            GameSettings.TutorialDone = true;
            Clock.Lock(1f / Fps);
            g.ApplyTimeScale();
            recording = true;
            StartCoroutine(Capture());
            StartCoroutine(Shots());
        }

        void Update()
        {
            // only the parties the director sends; no random events, and the day must not end before the night shot
            g.spawnTimer = 45f;
            Set(g, "eventTimer", 9999f);
            if (clampKills) g.kills = Mathf.Min(g.kills, Mathf.Max(0, g.Goal - 10)); // a greedy kill is worth several: keep well short of the goal
            g.deadline = Mathf.Max(g.deadline, 200f);
            UpdateOverlay();
        }

        // the mouse stays wherever it was left over the game view: no hover tips in the film
        void LateUpdate()
        {
            Get<GameObject>(ui, "tooltip").SetActive(false);
            Get<Text>(ui, "topSpeedLabel").text = "×1";
        }

        IEnumerator Capture()
        {
            var perFrame = Rate / Fps;
            while (recording)
            {
                yield return new WaitForEndOfFrame();
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                Graphics.Blit(shot, rt);
                Destroy(shot);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                frameTex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                frameTex.Apply();
                RenderTexture.active = prev;
                enc.AddFrame(frameTex);
                using (var buf = new NativeArray<float>(perFrame * 2, Allocator.Temp))
                {
                    var b = buf;
                    for (var i = 0; i < perFrame * 2; i++)
                    {
                        var k = frame * perFrame * 2 + i;
                        b[i] = k < music.Length ? music[k] : 0f;
                    }
                    enc.AddSamples(b);
                }
                if (frame % 90 == 45) File.WriteAllBytes(Path.Combine(OutDir, $"frame_{frame / (float)Fps:000.0}s.png"), frameTex.EncodeToPNG()); // stills to check
                if (++frame >= Length * Fps) Finish();
            }
        }

        void Finish()
        {
            recording = false;
            enc.Dispose();
            Clock.Unlock();
            File.WriteAllText(Path.Combine(OutDir, "done.txt"), $"{frame} frames, {W}x{H}");
            Debug.Log($"Trailer written: {frame} frames {W}x{H}");
        }

        IEnumerator Wait(float seconds)
        {
            for (var i = Mathf.RoundToInt(seconds * Fps); i > 0; i--) yield return null;
        }

        float T => frame / (float)Fps;

        IEnumerator Until(float t)
        {
            while (T < t) yield return null;
        }

        // ---------- the shots (intertitles come from Score.Cards and cover the cuts) ----------

        IEnumerator Shots()
        {
            // 0:07 Laplace introduces himself, in the game's own intro
            yield return IntroLine(2, 6.8f);
            yield return IntroLine(4, 10.4f);

            // behind «ЕМУ НУЖЕН МЕНЕДЖЕР»: the dungeon a few days in
            yield return Until(14.5f);
            Call(ui, "EndIntro");
            Setup();
            Call(ui, "ShowBlueprint");
            Caption("Подземелье Лапласа ждёт своего менеджера", 17.6f, 23.5f);

            // behind «РАССТАВЬ ЧУДОВИЩ»: into the guardroom
            yield return Until(24.5f);
            var guard = g.rooms[2];
            Show(guard);
            yield return Until(26.6f);
            Caption("Монстры, ловушки, сокровища — каждая карта на своём месте", 26.8f, 35.6f);
            foreach (var (id, cell) in new[] { ("kitsune", 0), ("gorgon", 1), ("skel_s", 2), ("skel_a", 3), ("karasu", 4) })
            {
                Place(new Card { kind = CardKind.Monster, monster = DB.Monster(id) }, guard, guard.slots[cell] + new Vector3(0, 0.5f));
                yield return Wait(1.15f);
            }
            Place(new Card { kind = CardKind.Trap, trap = DB.Traps.Find(t => t.id == "spikes2"), charges = 4 }, guard, new Vector3(-4.5f, -2.6f));
            yield return Wait(0.9f);
            Place(new Card { kind = CardKind.Trap, trap = DB.Traps.Find(t => t.id == "fire") }, guard, new Vector3(-1.6f, -3.8f));

            // «ЗАМАНИ ЖАДНЫХ»: the crypt and its chests
            yield return Until(37.4f);
            var crypt = g.rooms[7];
            Show(crypt);
            Send(Goal.Greed, crypt, 2, -7.5f, -5f);
            Caption("Золото манит их прямо в ловушки", 38.8f, 47.6f);

            // «ПРИНЕСИ ИХ В ЖЕРТВУ»: a real fight
            yield return Until(49.2f);
            var hall = g.rooms[1];
            Show(hall);
            Send(Goal.Glory, hall, 2, -7f, -3f);
            Caption("Каждая смерть — сила для Лапласа", 50.8f, 59.6f);

            // «ПОВЕЛЕВАЙ ТЬМОЙ»: the control point
            yield return Until(61.2f);
            var barracks = g.rooms[4];
            Show(barracks);
            Send(Goal.Glory, barracks, 2, -6f, -2f);
            yield return Until(63f);
            Caption("Тьма", 63f, 65.3f);
            g.darkCd = 0; g.Darkness(barracks);
            ui.Shake(0.3f);
            yield return Until(65.6f);
            Caption("Призыв", 65.6f, 67.9f);
            g.summonCd = 0; g.SummonGuard(barracks);
            yield return Until(68.2f);
            Caption("Обвал", 68.2f, 70.6f);
            g.caveCd = 0; g.CaveIn(barracks);
            ui.Shake(0.6f);

            // «ОНИ ПРИДУТ К ВРАТАМ»
            yield return Until(72.3f);
            var gate = g.rooms[10];
            Show(gate);
            Send(Goal.Raid, gate, 2, 0.5f, 3f);
            Caption("Каждый удар по вратам ломает печать", 73.8f, 82.6f);

            // «ГНЕВ»
            yield return Until(84.6f);
            g.wrath = 1;
            g.BossWrath(gate);
            ui.Shake(1f);
            Caption("Гнев Лапласа", 84.9f, 89.5f);

            // 1:30 the day ends: the manager walks out into the night town
            yield return Until(90f);
            clampKills = false;
            g.kills = g.Goal;
            Call(g, "LevelComplete");

            // 1:36 the casino
            yield return Until(96f);
            var modalType = typeof(DungeonUI).GetNestedType("Modal", Any);
            Set(ui, "casinoBet", 250);
            Set(ui, "open", Enum.Parse(modalType, "Casino"));
            Call(ui, "RebuildModal");
            Caption("А ночью — казино «Кость Лапласа»", 96.2f, 99.7f);
            yield return Wait(0.8f);
            Call(ui, "Spin", 1);

            // 1:43 the title
            yield return Until(103f);
            titleFrom = T;
            yield return Until(106.6f);
            small.text = "СКОРО";
        }

        IEnumerator IntroLine(int step, float at)
        {
            yield return Until(at);
            Set(ui, "introStep", step);
            Set(ui, "introStart", Clock.Unscaled);
        }

        void Show(Room r) => Call(ui, "ShowRoom", r);

        void Place(Card c, Room r, Vector3 at)
        {
            g.hand.Add(c);
            g.selected = g.hand.Count - 1;
            g.Notify();
            g.ClickRoom(r, at);
        }

        // The dungeon as a player would have it a few days in.
        void Setup()
        {
            g.level = 3;
            g.popularity = 40;
            g.money = 640;
            void Mon(int room, int cell, string id, int lvl = 0)
            {
                var r = g.rooms[room];
                var m = new GameObject("Monster").AddComponent<Monster>();
                m.Setup(r, cell, DB.Monster(id), Attr.None, 1f, lvl, 0);
                r.monsters[cell] = m;
            }
            foreach (var (room, ids) in new[] { (1, new[] { "skel_w", "skel_w", "skel_a", "gorgon", "red_slime" }), (3, new[] { "skel_w", "slime", "skel_a" }),
                                               (4, new[] { "skel_s", "karasu", "skel_a" }), (5, new[] { "yamabushi", "skel_w" }), (9, new[] { "minotaur", "skel_a" }) })
                for (var i = 0; i < ids.Length; i++) Mon(room, i, ids[i], room == 9 ? 2 : 1);
            foreach (var (room, id, x, y) in new[] { (1, "spikes2", -5f, -2.2f), (1, "gas", -2.5f, -4f), (7, "spikes", -2.3f, -3f), (7, "fire", 2.2f, -2.6f), (0, "terror", -2f, -3f) })
                g.rooms[room].AddTrap(DB.Traps.Find(t => t.id == id), new Vector3(x, y));
            var crypt = g.rooms[7];
            crypt.treasures[0] = DB.Treasures[2];
            crypt.treasures[1] = DB.Treasures[1];
            crypt.treasures[2] = DB.Treasures[0];
            crypt.RefreshViews();
            var stash = g.rooms[8];
            stash.treasures[1] = DB.Treasures[1];
            stash.RefreshViews();
            g.hand.Clear();
            g.Notify();
        }

        // A party appears in a room at once, standing between x0 and x1, with a goal.
        void Send(Goal goal, Room r, int lvl, float x0, float x1)
        {
            g.RollNextParty();
            Set(g, "nextGoal", goal);
            g.nextParty.Clear();
            var classes = DB.Classes.FindAll(c => !c.hero && !c.rich && c.role != Role.Leader);
            for (var i = 0; i < 5; i++) g.nextParty.Add((classes[(i * 3 + (int)goal) % classes.Count], lvl, null));
            Call(g, "SpawnParty");
            var p = g.parties[g.parties.Count - 1];
            foreach (var a in p.members)
            {
                a.EnterRoom(r, true);
                a.transform.localPosition = new Vector3(Random.Range(x0, x1), Random.Range(Room.Walk.yMin + 0.4f, Room.Walk.yMax - 0.4f));
            }
        }

        // ---------- the look: grade, vignette, letterbox, intertitles, captions, flashes ----------

        static readonly Color Gold = new(0.98f, 0.8f, 0.42f);

        void BuildOverlay()
        {
            var go = new GameObject("TrailerOverlay");
            var overlay = go.AddComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 5000;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            var font = FindAnyObjectByType<Text>().font;
            var p = go.transform;
            grade = Img(p, new Color(0.08f, 0.01f, 0.03f, 0.22f), Vector2.zero, Vector2.one); // a darker, bloodier world
            vignette = new GameObject("Vignette").AddComponent<RawImage>();
            vignette.transform.SetParent(p, false);
            vignette.texture = Vignette();
            vignette.raycastTarget = false;
            Stretch(vignette.rectTransform, Vector2.zero, Vector2.one);
            barTop = Img(p, Color.black, new Vector2(0, 0.885f), Vector2.one);
            barBottom = Img(p, Color.black, Vector2.zero, new Vector2(1, 0.125f));
            caption = Txt(p, font, 40, Gold, new Vector2(0.05f, 0.01f), new Vector2(0.95f, 0.115f));
            black = Img(p, Color.black, Vector2.zero, Vector2.one);
            card = Txt(p, font, 96, Gold, new Vector2(0.02f, 0.38f), new Vector2(0.98f, 0.62f));
            card.gameObject.AddComponent<Outline>().effectColor = new Color(0.35f, 0.02f, 0.02f);
            title = Txt(p, font, 150, new Color(0.85f, 0.15f, 0.1f), new Vector2(0.03f, 0.47f), new Vector2(0.97f, 0.7f));
            title.gameObject.AddComponent<Outline>().effectColor = new Color(0.05f, 0, 0);
            title.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(8, -8);
            subtitle = Txt(p, font, 46, Gold, new Vector2(0.05f, 0.36f), new Vector2(0.95f, 0.46f));
            small = Txt(p, font, 38, new Color(0.8f, 0.75f, 0.85f), new Vector2(0.3f, 0.2f), new Vector2(0.7f, 0.29f));
            flash = Img(p, new Color(1, 0.95f, 0.85f, 0), Vector2.zero, Vector2.one);
        }

        static Texture2D Vignette()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                var d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 0.8f);
                t.SetPixel(x, y, new Color(0, 0, 0, Mathf.SmoothStep(0f, 0.75f, (d - 0.45f) / 0.75f)));
            }
            t.Apply();
            return t;
        }

        static void Stretch(RectTransform r, Vector2 min, Vector2 max)
        {
            r.anchorMin = min;
            r.anchorMax = max;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        static Image Img(Transform p, Color c, Vector2 min, Vector2 max)
        {
            var img = new GameObject("Img").AddComponent<Image>();
            img.transform.SetParent(p, false);
            img.color = c;
            img.raycastTarget = false;
            Stretch(img.rectTransform, min, max);
            return img;
        }

        static Text Txt(Transform p, Font font, int size, Color c, Vector2 min, Vector2 max)
        {
            var t = new GameObject("Text").AddComponent<Text>();
            t.transform.SetParent(p, false);
            t.font = font;
            t.fontSize = size;
            t.color = c;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.raycastTarget = false;
            Stretch(t.rectTransform, min, max);
            t.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.9f);
            return t;
        }

        void Caption(string s, float from, float until)
        {
            caption.text = s;
            captionFrom = from;
            captionUntil = until;
        }

        static float Fade(float t, float from, float to, float fin, float fout) =>
            t < from || t > to ? 0f : Mathf.Min(Mathf.Clamp01((t - from) / fin), Mathf.Clamp01((to - t) / fout));

        void UpdateOverlay()
        {
            var t = T;
            // intertitles: black screen, gold words that slowly push in
            var cardOn = false;
            card.text = "";
            var flashA = 0f;
            foreach (var (from, to, text, size) in Score.Cards)
            {
                if (t >= from && t < to)
                {
                    cardOn = true;
                    card.text = text;
                    card.fontSize = size;
                    card.color = new Color(Gold.r, Gold.g, Gold.b, Fade(t, from, to, 0.2f, 0.25f));
                    card.transform.localScale = Vector3.one * Mathf.Lerp(1.1f, 1f, Mathf.Clamp01((t - from) / (to - from)));
                }
                if (t >= to && t - to < 0.35f && to < 103f) flashA = 0.45f * (1f - (t - to) / 0.35f); // a hit of light on every cut back
            }
            var titleOn = titleFrom >= 0;
            black.color = new Color(0, 0, 0, cardOn || titleOn ? 1f : 0f);
            flash.color = new Color(1, 0.95f, 0.85f, flashA);

            var k = titleOn ? Mathf.Clamp01((t - titleFrom) / 0.6f) : 0f;
            var flicker = 0.9f + 0.1f * Mathf.PerlinNoise(t * 7f, 0.3f);
            title.text = titleOn ? "КАМЕНЬ ЛАПЛАСА" : "";
            title.color = new Color(0.85f * flicker, 0.15f, 0.1f, k);
            title.transform.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, Mathf.SmoothStep(0, 1, k));
            subtitle.text = titleOn ? "Подпиши договор. Принеси жертвы. Получи камень." : "";
            subtitle.color = new Color(Gold.r, Gold.g, Gold.b, titleOn ? Mathf.Clamp01((t - titleFrom - 1.2f) / 0.8f) : 0f);
            small.color = new Color(0.8f, 0.75f, 0.85f, Mathf.Clamp01((t - 106.6f) / 0.6f));

            var c = Fade(t, captionFrom, captionUntil, 0.4f, 0.4f);
            caption.color = new Color(Gold.r, Gold.g, Gold.b, c);
            caption.enabled = !cardOn && !titleOn;
        }

        void OnDestroy()
        {
            if (recording) { recording = false; enc?.Dispose(); Clock.Unlock(); }
        }
    }
}
#endif
