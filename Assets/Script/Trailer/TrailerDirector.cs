#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace Dungeon
{
    // Shoots the 1:50 trailer in Play mode: scripted shots of the real game, captions on top, a score synthesized here,
    // all written frame by frame into an MP4 with the editor's own encoder. Start it on the intro of a new game.
    public class TrailerDirector : MonoBehaviour
    {
        public const int Fps = 30, Rate = 48000;
        public const float Length = 110f;
        public static string OutDir;

        DungeonGame g;
        DungeonUI ui;
        MediaEncoder enc;
        int w, h, frame;
        float[] music;
        RenderTexture rt;
        Texture2D frameTex;
        bool recording, clampKills = true;

        Canvas overlay;
        Image black, band;
        Text caption, title, subtitle, small;
        float captionUntil = -1, captionFrom;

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
            w = Screen.width & ~1;
            h = Screen.height & ~1;
            if (Mathf.Abs(w / (float)h - 16f / 9f) > 0.02f) { w = 1920; h = 1080; } // odd window: scale to full HD
            Directory.CreateDirectory(OutDir);
            music = Score.Render(Length, Rate);
            Score.WriteWav(Path.Combine(OutDir, "trailer_music.wav"), music, Rate);
            var video = new VideoTrackAttributes { frameRate = new MediaRational(Fps), width = (uint)w, height = (uint)h, includeAlpha = false, bitRateMode = UnityEditor.VideoBitrateMode.High };
            var audio = new AudioTrackAttributes { sampleRate = new MediaRational(Rate), channelCount = 2, language = "ru" };
            enc = new MediaEncoder(Path.Combine(OutDir, "КАМЕНЬ ЛАПЛАСА — трейлер.mp4"), video, audio);
            rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
            frameTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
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
                frameTex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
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
                if (frame % 90 == 0) File.WriteAllBytes(Path.Combine(OutDir, $"frame_{frame / Fps:000}s.png"), frameTex.EncodeToPNG()); // stills to check
                if (++frame >= Length * Fps) Finish();
            }
        }

        void Finish()
        {
            recording = false;
            enc.Dispose();
            Clock.Unlock();
            File.WriteAllText(Path.Combine(OutDir, "done.txt"), $"{frame} frames, {w}x{h}");
            Debug.Log($"Trailer written: {frame} frames {w}x{h}");
        }

        // Waits whole frames: one frame of the game is one frame of the video.
        IEnumerator Wait(float seconds)
        {
            for (var i = Mathf.RoundToInt(seconds * Fps); i > 0; i--) yield return null;
        }

        float T => frame / (float)Fps;

        IEnumerator Until(float t)
        {
            while (T < t) yield return null;
        }

        // ---------- the shots ----------

        IEnumerator Shots()
        {
            // 0:00 Laplace's visit, told by the game's own intro
            yield return IntroLine(0, 0f);
            yield return IntroLine(2, 4.6f);
            yield return IntroLine(4, 9.6f);

            // 0:14.5 title card; behind it the dungeon is set up
            yield return Until(14.4f);
            Card("КАМЕНЬ ЛАПЛАСА", "ИИлософский камень — в обмен на жертвы");
            yield return null;
            Call(ui, "EndIntro");
            Setup();
            yield return Until(19f);
            Card(null, null);

            // 0:19 the blueprint
            Call(ui, "ShowBlueprint");
            Caption("Стань менеджером подземелья Лапласа", 19.3f, 26.6f);
            yield return Until(27f);

            // 0:27 building a room card by card
            var guard = g.rooms[2];
            Show(guard);
            Caption("Расставляй монстров и ловушки", 27.5f, 37.6f);
            yield return Wait(0.8f);
            foreach (var (id, cell) in new[] { ("kitsune", 0), ("gorgon", 1), ("skel_s", 2), ("skel_a", 3), ("karasu", 4) })
            {
                Place(new Card { kind = CardKind.Monster, monster = DB.Monster(id) }, guard, guard.slots[cell] + new Vector3(0, 0.5f));
                yield return Wait(1.3f);
            }
            Place(new Card { kind = CardKind.Trap, trap = DB.Traps.Find(t => t.id == "spikes2"), charges = 4 }, guard, new Vector3(-4.5f, -2.6f));
            yield return Wait(0.9f);
            Place(new Card { kind = CardKind.Trap, trap = DB.Traps.Find(t => t.id == "fire") }, guard, new Vector3(-1.6f, -3.8f));
            yield return Until(38f);

            // 0:38 greedy ones go for the chests and run into the traps
            var crypt = g.rooms[7];
            Show(crypt);
            Send(Goal.Greed, crypt, 2, -7.5f, -5f);
            Caption("Заманивай авантюристов сокровищами", 38.5f, 49.6f);
            yield return Until(50f);

            // 0:50 a real fight
            var hall = g.rooms[1];
            Show(hall);
            Send(Goal.Glory, hall, 2, -7f, -3f);
            Caption("Каждая жертва — сила для Лапласа", 50.5f, 61.6f);
            yield return Until(62f);

            // 0:62 the control point
            var barracks = g.rooms[4];
            Show(barracks);
            Send(Goal.Glory, barracks, 2, -6f, -2f);
            yield return Wait(1.2f);
            Caption("Тьма", 63.2f, 65.2f);
            g.darkCd = 0; g.Darkness(barracks);
            yield return Wait(2.3f);
            Caption("Призыв", 65.5f, 67.6f);
            g.summonCd = 0; g.SummonGuard(barracks);
            yield return Wait(2.4f);
            Caption("Обвал", 67.9f, 71.6f);
            g.caveCd = 0; g.CaveIn(barracks);
            yield return Until(72f);

            // 1:12 the gate
            var hallOfGate = g.rooms[10];
            Show(hallOfGate);
            Send(Goal.Raid, hallOfGate, 2, 0.5f, 3f);
            Caption("Защищай врата Лапласа — каждый удар ломает печать", 72.5f, 83.6f);
            yield return Until(84.2f);

            // 1:24 Laplace's wrath on the ones at the gate
            g.wrath = 1;
            g.BossWrath(hallOfGate);
            Caption("Обрушь на них гнев Лапласа", 84.4f, 89.4f);
            yield return Until(90f);

            // 1:30 the day ends: the manager walks out into the night town
            clampKills = false;
            g.kills = g.Goal;
            Call(g, "LevelComplete");
            yield return Until(98.6f);

            // 1:38 the casino
            var modalType = typeof(DungeonUI).GetNestedType("Modal", Any);
            Set(ui, "casinoBet", 100);
            Set(ui, "open", Enum.Parse(modalType, "Casino"));
            Call(ui, "RebuildModal");
            Caption("Ночью — город: аукцион и казино", 98.8f, 102.6f);
            yield return Wait(0.8f);
            Call(ui, "Spin", 1);
            yield return Until(103f);

            // 1:43 the end
            Card("КАМЕНЬ ЛАПЛАСА", "Принеси жертвы. Получи камень.");
            yield return Until(106.5f);
            small.text = "Скоро";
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

        // ---------- captions and title cards ----------

        void BuildOverlay()
        {
            var go = new GameObject("TrailerOverlay");
            overlay = go.AddComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 5000;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            var font = FindAnyObjectByType<Text>().font;
            black = Img(go.transform, new Color(0, 0, 0, 0), Vector2.zero, Vector2.one);
            band = Img(go.transform, new Color(0.04f, 0.01f, 0.02f, 0f), new Vector2(0, 0.17f), new Vector2(1, 0.27f));
            caption = Txt(go.transform, font, 48, new Color(0.97f, 0.9f, 0.75f), new Vector2(0.05f, 0.17f), new Vector2(0.95f, 0.27f));
            title = Txt(go.transform, font, 150, new Color(0.85f, 0.18f, 0.12f), new Vector2(0.03f, 0.47f), new Vector2(0.97f, 0.7f));
            title.gameObject.AddComponent<Outline>().effectColor = new Color(0.05f, 0, 0);
            title.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(8, -8);
            subtitle = Txt(go.transform, font, 46, new Color(0.85f, 0.75f, 0.95f), new Vector2(0.05f, 0.36f), new Vector2(0.95f, 0.46f));
            small = Txt(go.transform, font, 40, new Color(0.96f, 0.85f, 0.45f), new Vector2(0.3f, 0.18f), new Vector2(0.7f, 0.28f));
            Card(null, null);
        }

        static Image Img(Transform p, Color c, Vector2 min, Vector2 max)
        {
            var img = new GameObject("Img").AddComponent<Image>();
            img.transform.SetParent(p, false);
            img.color = c;
            img.raycastTarget = false;
            img.rectTransform.anchorMin = min;
            img.rectTransform.anchorMax = max;
            img.rectTransform.offsetMin = img.rectTransform.offsetMax = Vector2.zero;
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
            t.rectTransform.anchorMin = min;
            t.rectTransform.anchorMax = max;
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            t.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.9f);
            return t;
        }

        float cardFrom = -1;

        void Card(string big, string sub)
        {
            title.text = big ?? "";
            subtitle.text = sub ?? "";
            small.text = "";
            cardFrom = big == null ? -1 : T;
        }

        void Caption(string s, float from, float until)
        {
            caption.text = s;
            captionFrom = from;
            captionUntil = until;
        }

        void UpdateOverlay()
        {
            var t = T;
            var on = cardFrom >= 0;
            var k = on ? Mathf.Clamp01((t - cardFrom) / 0.5f) : 0f;
            black.color = new Color(0, 0, 0, on ? 1f : 0f);
            // the title burns in from dark red and flickers like a torch
            var flicker = 0.92f + 0.08f * Mathf.PerlinNoise(t * 7f, 0.3f);
            title.color = new Color(0.85f * flicker, 0.18f, 0.12f, k);
            subtitle.color = new Color(0.85f, 0.75f, 0.95f, on ? Mathf.Clamp01((t - cardFrom - 0.9f) / 0.8f) : 0f);
            title.transform.localScale = Vector3.one * Mathf.Lerp(1.12f, 1f, k);
            var c = t < captionFrom || t > captionUntil ? 0f : Mathf.Min(Mathf.Clamp01((t - captionFrom) / 0.4f), Mathf.Clamp01((captionUntil - t) / 0.4f));
            caption.color = new Color(0.97f, 0.9f, 0.75f, c);
            band.color = new Color(0.04f, 0.01f, 0.02f, 0.72f * c);
        }

        void OnDestroy()
        {
            if (recording) { recording = false; enc?.Dispose(); Clock.Unlock(); }
        }
    }
}
#endif
