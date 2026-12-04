using UnityEngine;

namespace Dungeon
{
    // One room of the dungeon: its place on the blueprint and its own battle arena in the world.
    public class Room
    {
        // Where fighters may stand, relative to the arena centre (the floor of the battleground picture).
        public static readonly Rect Walk = new(-8.8f, -4.7f, 17.6f, 3.9f);

        public int index;
        public string name;
        public RoomType type;
        public Vector2 pos;        // centre on the blueprint, 0..1
        public int[] next;         // rooms one level deeper
        public float blockedUntil;  // a cave-in keeps parties out until then
        public bool Blocked => Time.time < blockedUntil;
        public bool locked;        // not built yet: shown dim on the blueprint, adventurers can't reach it
        public bool hidden;        // opens by itself at a later level: not on the map until then
        public int[] linkFrom;     // rooms that get a corridor to this one once it is built
        public int buildCost;
        public string effect;      // damp, crypt, torture, mine or null

        public static string EffectName(string e) => e switch
        {
            "damp" => "Сырость",
            "crypt" => "Проклятый склеп",
            "torture" => "Стоны пыточной",
            "mine" => "Золотая жила",
            _ => null,
        };

        public static string EffectText(string e) => e switch
        {
            "damp" => "авантюристы вязнут в грязи и идут медленнее",
            "crypt" => "павший здесь встаёт скелетом и бьётся за вас",
            "torture" => "входящие теряют храбрость",
            "mine" => "+10 мон. за каждую жертву в этой комнате",
            _ => "",
        };
        public Transform arena;
        public Vector3[] slots;    // cells where cards can be placed
        public Monster[] monsters;
        public readonly System.Collections.Generic.List<PlacedTrap> traps = new(); // anywhere on the floor
        public TreasureDef[] treasures;
        SpriteRenderer[] cellViews, itemViews;

        // Cells a room can have; it starts with the first few and buys the rest (Expand).
        static readonly Vector3[] MonsterCells =
        {
            new(1.5f, -2.2f), new(4.2f, -2.2f), new(6.9f, -2.2f),
            new(1.5f, -4.2f), new(4.2f, -4.2f), new(6.9f, -4.2f),
            new(-1.2f, -2.2f), new(-1.2f, -4.2f), new(-3.9f, -3.2f),
        };
        static readonly Vector3[] TreasureCells = { new(-4.5f, -3.6f), new(0f, -3.6f), new(4.5f, -3.6f), new(-2.25f, -2.2f), new(2.25f, -2.2f) };

        Vector3[] Cells => type switch
        {
            RoomType.Monster or RoomType.Boss => MonsterCells,
            RoomType.Treasure => TreasureCells,
            _ => new Vector3[0],
        };

        int BaseCells => type switch { RoomType.Monster or RoomType.Boss => 6, RoomType.Treasure => 3, _ => 0 };
        public bool CanExpand => slots.Length < Cells.Length;
        public int ExpandCost => 80 + 60 * (slots.Length - BaseCells);

        public static Vector3 Clamp(Vector3 p) => new(Mathf.Clamp(p.x, Walk.xMin, Walk.xMax), Mathf.Clamp(p.y, Walk.yMin, Walk.yMax), 0);

        public bool Accepts(CardKind k) => k switch
        {
            CardKind.Monster => type is RoomType.Monster or RoomType.Boss,
            CardKind.Trap => true,
            _ => type == RoomType.Treasure,
        };

        public string TypeName => type switch
        {
            RoomType.Entrance => "вход",
            RoomType.Monster => "комната монстров",
            RoomType.Treasure => "сокровищница",
            RoomType.Boss => "приёмная: врата Лапласа, последний рубеж",
            _ => "кабинет менеджера и пульт управления",
        };

        public void Build(int bg)
        {
            arena = new GameObject($"Arena {index} {name}").transform;
            arena.position = new Vector3(100f * (index + 1), 0);
            var back = new GameObject("Background").AddComponent<SpriteRenderer>();
            back.transform.SetParent(arena, false);
            back.sprite = SpriteLib.Background(bg);
            back.sortingOrder = -5000;
            if (type == RoomType.Vault) { Decor.FurnishOffice(arena); ManagerNpc.Spawn(arena); }
            if (type == RoomType.Boss) LaplaceGate.Spawn(arena);

            slots = new Vector3[BaseCells];
            System.Array.Copy(Cells, slots, BaseCells);
            monsters = new Monster[slots.Length];
            treasures = new TreasureDef[slots.Length];
            cellViews = new SpriteRenderer[slots.Length];
            itemViews = new SpriteRenderer[slots.Length];
            for (var i = 0; i < slots.Length; i++) MakeCell(i);
        }

        void MakeCell(int i)
        {
            cellViews[i] = SpriteLib.Shape(arena, SpriteLib.Square, Color.clear, slots[i] + new Vector3(0, 0.5f), new Vector2(2f, 1.6f), -4000);
            itemViews[i] = SpriteLib.Shape(arena, null, Color.white, slots[i] + new Vector3(0, 0.1f), new Vector2(1.4f, 1.4f), -3000);
            itemViews[i].gameObject.AddComponent<Flipbook>();
            SpriteLib.AddShadow(itemViews[i].transform, new Vector3(0, 0.08f), 0.55f).sortingOrder = -3100;
        }

        public void AddSlot()
        {
            var n = slots.Length;
            System.Array.Resize(ref slots, n + 1);
            System.Array.Resize(ref monsters, n + 1);
            System.Array.Resize(ref treasures, n + 1);
            System.Array.Resize(ref cellViews, n + 1);
            System.Array.Resize(ref itemViews, n + 1);
            slots[n] = Cells[n];
            MakeCell(n);
            RefreshViews();
        }

        public int FreeSlot(CardKind k)
        {
            for (var i = 0; i < slots.Length; i++)
                if (!Occupied(i, k)) return i;
            return -1;
        }

        public bool Occupied(int i, CardKind k) => k switch
        {
            CardKind.Monster => monsters[i] != null,
            _ => treasures[i] != null,
        };

        public int MonsterCount()
        {
            var n = 0;
            foreach (var m in monsters) if (m && !m.Dead) n++;
            return n;
        }

        public PlacedTrap TrapNear(Vector3 local, float radius)
        {
            foreach (var t in traps)
                if (Vector2.Distance(t.pos, local) < radius) return t;
            return null;
        }

        public int TrapMax => type == RoomType.Entrance ? 3 : 2;

        public void AddTrap(TrapDef def, Vector3 local, int charges = 0)
        {
            var frames = SpriteLib.Clip("Trap", def.id);
            var view = frames != null
                ? SpriteLib.Shape(arena, frames[0], Color.white, local + new Vector3(0, -0.35f), new Vector2(1.4f, 1.4f), -3500)
                : SpriteLib.Shape(arena, SpriteLib.Triangle, def.color, local + new Vector3(0, 0.3f), new Vector2(0.7f, 0.55f), -3500);
            if (frames != null) view.gameObject.AddComponent<Flipbook>().frames = frames;
            traps.Add(new PlacedTrap { def = def, pos = local, view = view, charges = charges > 0 ? charges : def.charges });
        }

        public void RemoveTrap(PlacedTrap t)
        {
            traps.Remove(t);
            Object.Destroy(t.view.gameObject);
        }

        public int Count(object[] items)
        {
            var n = 0;
            foreach (var t in items) if (t != null) n++;
            return n;
        }

        public string MonsterSignature()
        {
            var s = "";
            for (var i = 0; i < monsters.Length; i++)
                if (monsters[i] && !monsters[i].Dead) s += $"{i}:{monsters[i].def.id};";
            return s;
        }

        public bool HasAdventurers()
        {
            foreach (var f in Fighter.All)
                if (f is Adventurer && f.room == this && !f.Dead) return true;
            return false;
        }

        public bool InBattle => MonsterCount() > 0 && HasAdventurers();

        // A chest being pried open shakes harder as the lid gives (progress 0..1; 0 puts it back still).
        public void Pry(int i, float progress)
        {
            if (i >= itemViews.Length) return;
            var shake = progress > 0 ? Mathf.Sin(Time.time * 45f) * 0.06f * (0.3f + progress) : 0f;
            itemViews[i].transform.localPosition = slots[i] + new Vector3(shake, 0.1f + Mathf.Abs(shake) * progress);
        }

        // Cells glow when the selected card fits them; traps and treasures show as coloured shapes.
        public void RefreshViews(Card selected = null)
        {
            for (var i = 0; i < slots.Length; i++)
            {
                var fits = selected != null && selected.kind != CardKind.Trap && Accepts(selected.kind) && !Occupied(i, selected.kind);
                cellViews[i].color = fits ? new Color(0.4f, 1f, 1f, 0.35f) : new Color(0.4f, 0.8f, 1f, 0.08f);
                itemViews[i].enabled = treasures[i] != null;
                itemViews[i].transform.GetChild(0).gameObject.SetActive(treasures[i] != null);
                itemViews[i].GetComponent<Flipbook>().frames = treasures[i] != null ? SpriteLib.Clip("Chest", treasures[i].id) : null;
            }
            foreach (var t in traps) t.view.color = t.view.GetComponent<Flipbook>() ? Color.white : t.def.color;
        }

        // A sprung trap jumps and throws out its own effect: spikes, a gas cloud, flames, a rune ring or a falling net.
        public static void Flash(PlacedTrap t)
        {
            t.view.gameObject.AddComponent<TrapFx>();
            var at = t.view.transform.localPosition + new Vector3(0, 0.35f);
            var parent = t.view.transform.parent;
            switch (t.def.id)
            {
                case "gas": TrapFx.Burst(parent, at, new Color(0.45f, 0.9f, 0.3f, 0.7f), 7, 0.6f, 0.5f, 2.2f); break;
                case "fire": TrapFx.Burst(parent, at, new Color(1f, 0.5f, 0.1f, 0.9f), 9, 0.3f, 2.2f, 0.6f); break;
                case "terror": TrapFx.Burst(parent, at, new Color(0.6f, 0.2f, 0.8f, 0.8f), 1, 0.4f, 0f, 4f, true); break;
                case "turn": TrapFx.Burst(parent, at, new Color(0.3f, 0.6f, 1f, 0.8f), 1, 0.4f, 0f, 4f, true); break;
                case "net": TrapFx.Burst(parent, at + new Vector3(0, 2.2f), new Color(0.75f, 0.6f, 0.35f, 0.9f), 1, 1.4f, -6f, 0.2f, false, SpriteLib.Clip("Trap", "net")?[0]); break;
                default: TrapFx.Burst(parent, at, new Color(1f, 1f, 1f, 0.9f), 5, 0.18f, 3.5f, 0.2f); break; // spikes: steel glints
            }
        }
    }

    public class PlacedTrap
    {
        public TrapDef def;
        public Vector3 pos;
        public SpriteRenderer view;
        public int charges;
        public float readyAt;                  // re-arming after it went off: whoever passes meanwhile walks over it
        public bool Ready => Time.time >= readyAt;
    }

    // The trap's own jump (squash and stretch, red flash), and the short-lived puffs it throws out.
    public class TrapFx : MonoBehaviour
    {
        float t;
        Vector3 baseScale;
        SpriteRenderer sr;
        Vector3 vel;
        float grow, life = 0.45f;
        bool puff, ring, skip;
        Color color;

        void Start()
        {
            sr = GetComponent<SpriteRenderer>();
            baseScale = transform.localScale;
            if (!puff)
                foreach (var other in GetComponents<TrapFx>())
                    if (other != this && !other.puff && !other.skip) { skip = true; Destroy(this); return; } // already jumping: let that jump finish from the true size
        }

        public static void Burst(Transform parent, Vector3 at, Color color, int count, float size, float rise, float grow, bool ring = false, Sprite sprite = null)
        {
            for (var i = 0; i < count; i++)
            {
                var off = count > 1 ? new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(-0.15f, 0.25f)) : Vector3.zero;
                var sr = SpriteLib.Shape(parent, sprite ? sprite : ring ? Ring : SpriteLib.Circle, color, at + off, Vector2.one * size, 2600);
                var fx = sr.gameObject.AddComponent<TrapFx>();
                fx.puff = true;
                fx.ring = ring;
                fx.color = color;
                fx.grow = grow;
                fx.life = sprite ? 0.6f : 0.7f + Random.value * 0.3f;
                fx.vel = new Vector3(Random.Range(-0.4f, 0.4f) * (count > 1 ? 1 : 0), rise * Random.Range(0.7f, 1.2f));
            }
        }

        static Sprite ringSprite;
        static Sprite Ring => ringSprite ? ringSprite : ringSprite = MakeRing();

        static Sprite MakeRing()
        {
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (var y = 0; y < 32; y++)
                for (var x = 0; x < 32; x++)
                {
                    var d = Mathf.Sqrt((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f));
                    tex.SetPixel(x, y, d > 13f && d < 15.5f ? Color.white : Color.clear);
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 32);
        }

        void Update()
        {
            if (skip) return;
            t += Time.deltaTime;
            if (puff)
            {
                transform.localPosition += vel * Time.deltaTime;
                if (vel.y < 0 && t > 0.3f) vel = Vector3.zero; // the net lands
                transform.localScale += Vector3.one * grow * Time.deltaTime;
                sr.color = new Color(color.r, color.g, color.b, color.a * (1f - t / life));
                if (ring) transform.localScale = new Vector3(transform.localScale.x, transform.localScale.x * 0.45f, 1); // flat on the floor
                if (t >= life) Destroy(gameObject);
                return;
            }
            var k = t / 0.35f;
            if (k >= 1f)
            {
                transform.localScale = baseScale;
                sr.color = Color.white;
                Destroy(this);
                return;
            }
            var s = Mathf.Sin(k * Mathf.PI);
            transform.localScale = new Vector3(baseScale.x * (1f - 0.15f * s), baseScale.y * (1f + 0.45f * s), 1);
            sr.color = Color.Lerp(Color.white, new Color(1f, 0.35f, 0.3f), s);
        }
    }

    // Loops a short strip; with timeScale 0 (pause) it freezes like everything else.
    // The player's manager in the office: paces along the back wall, flinches when a party breaks in.
    public class ManagerNpc : MonoBehaviour
    {
        public static ManagerNpc I;
        Anim anim;
        SpriteRenderer sr;
        float target = 0f, waitUntil;

        public static void Spawn(Transform arena)
        {
            var go = new GameObject("Manager");
            go.transform.SetParent(arena, false);
            go.transform.localPosition = new Vector3(0f, -1.2f); // behind the desk
            var body = new GameObject("Body");
            body.transform.SetParent(go.transform, false);
            body.transform.localScale = Vector3.one * 2f;
            var sr = body.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 1000 - Mathf.RoundToInt(-1.2f * 50);
            var anim = body.AddComponent<Anim>();
            anim.Init("Hero", false, 1f);
            SpriteLib.AddShadow(go.transform, new Vector3(0, 0.06f), 1.1f);
            I = go.AddComponent<ManagerNpc>();
            I.anim = anim;
            I.sr = sr;
        }

        public static void Flinch() { if (I) I.anim.Hurt(); }

        void Update()
        {
            var p = transform.localPosition;
            if (Time.time < waitUntil) { anim.Idle(); return; }
            if (Mathf.Abs(p.x - target) < 0.05f)
            {
                waitUntil = Time.time + Random.Range(1.5f, 4f);   // stands and thinks, then paces again
                target = Random.Range(-1f, 1f);
                return;
            }
            p.x = Mathf.MoveTowards(p.x, target, 0.9f * Time.deltaTime);
            sr.flipX = target < p.x;
            transform.localPosition = p;
            anim.Walk();
        }
    }

    public class Flipbook : MonoBehaviour
    {
        public Sprite[] frames;
        public float fps = 4f;
        SpriteRenderer sr;

        void Update()
        {
            if (frames == null || frames.Length == 0) return;
            if (!sr) sr = GetComponent<SpriteRenderer>();
            sr.sprite = frames[(int)(Time.time * fps) % frames.Length];
        }
    }
}
