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
        public bool locked;        // not built yet: shown dim on the blueprint, adventurers can't reach it
        public int[] linkFrom;     // rooms that get a corridor to this one once it is built
        public int buildCost;
        public Transform arena;
        public Vector3[] slots;    // cells where cards can be placed
        public Monster[] monsters;
        public readonly System.Collections.Generic.List<PlacedTrap> traps = new(); // anywhere on the floor
        public TreasureDef[] treasures;
        SpriteRenderer[] cellViews, itemViews;

        // Cells a room can have; it starts with the first few and buys the rest (Expand).
        static readonly Vector3[] MonsterCells =
        {
            new(1.5f, -1.6f), new(4.2f, -1.6f), new(6.9f, -1.6f),
            new(1.5f, -3.9f), new(4.2f, -3.9f), new(6.9f, -3.9f),
            new(-1.2f, -1.6f), new(-1.2f, -3.9f), new(-3.9f, -2.75f),
        };
        static readonly Vector3[] TreasureCells = { new(-4.5f, -3f), new(0f, -3f), new(4.5f, -3f), new(-2.25f, -1.6f), new(2.25f, -1.6f) };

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
            _ => "логово менеджера",
        };

        public void Build(int bg)
        {
            arena = new GameObject($"Arena {index} {name}").transform;
            arena.position = new Vector3(100f * (index + 1), 0);
            var back = new GameObject("Background").AddComponent<SpriteRenderer>();
            back.transform.SetParent(arena, false);
            back.sprite = SpriteLib.Background(bg);
            back.sortingOrder = -5000;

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

        public void AddTrap(TrapDef def, Vector3 local)
        {
            var frames = SpriteLib.Clip("Trap", def.id);
            var view = frames != null
                ? SpriteLib.Shape(arena, frames[0], Color.white, local + new Vector3(0, -0.35f), new Vector2(1.4f, 1.4f), -3500)
                : SpriteLib.Shape(arena, SpriteLib.Triangle, def.color, local + new Vector3(0, 0.3f), new Vector2(0.7f, 0.55f), -3500);
            if (frames != null) view.gameObject.AddComponent<Flipbook>().frames = frames;
            traps.Add(new PlacedTrap { def = def, pos = local, view = view });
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

        // Cells glow when the selected card fits them; traps and treasures show as coloured shapes.
        public void RefreshViews(Card selected = null)
        {
            for (var i = 0; i < slots.Length; i++)
            {
                var fits = selected != null && selected.kind != CardKind.Trap && Accepts(selected.kind) && !Occupied(i, selected.kind);
                cellViews[i].color = fits ? new Color(0.4f, 1f, 1f, 0.35f) : new Color(0.4f, 0.8f, 1f, 0.08f);
                itemViews[i].enabled = treasures[i] != null;
                itemViews[i].GetComponent<Flipbook>().frames = treasures[i] != null ? SpriteLib.Clip("Chest", treasures[i].id) : null;
            }
            foreach (var t in traps) t.view.color = t.view.GetComponent<Flipbook>() ? Color.white : t.def.color;
        }

        public static void Flash(PlacedTrap t) => t.view.color = Color.red;
    }

    public class PlacedTrap
    {
        public TrapDef def;
        public Vector3 pos;
        public SpriteRenderer view;
    }

    // Loops a short strip; with timeScale 0 (pause) it freezes like everything else.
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
