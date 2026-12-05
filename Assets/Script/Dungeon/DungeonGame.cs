using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace Dungeon
{
    public class IncubatorSlot
    {
        public MonsterDef def;
        public Attr attr;
        public float t;
        public float Progress => def == null ? 0 : Mathf.Clamp01(t / def.grow);
    }

    public class Prisoner
    {
        public string name;
        public Loot gear;
        public int level, worth = 1;
    }

    public class Lot
    {
        public string title;
        public int price;
        public bool sold, needsHand;
        public Action buy;
    }

    // The dungeon manager's game: money, cards, rooms, incoming parties, rumors, levels.
    // Put it on one GameObject in an otherwise empty scene; it builds the arenas and the UI itself.
    public class DungeonGame : MonoBehaviour
    {
        public static DungeonGame I;
        public const int HandMax = 12;

        public int money = 200, kills, level = 1, lives = 3, lastSalary, wrath = 1;
        public float popularity = 5f, spawnTimer = 30f;
        public bool paused, inAuction, gameOver, inMenu, tutorialHold;
        float saveTimer = 60f;
        public int selected = -1;
        public Attr incubAttr;

        public readonly List<Room> rooms = new();
        public readonly List<Card> hand = new();
        public readonly List<Loot> loot = new();
        public readonly Dictionary<Attr, int> resources = new() { { Attr.Fire, 0 }, { Attr.Stone, 0 }, { Attr.Troll, 0 } };
        public readonly HashSet<string> unlocked = new();
        public readonly Dictionary<int, RoomSeen> rumors = new();
        public readonly List<Party> parties = new();
        public readonly List<Adventurer> adventurers = new();
        public readonly IncubatorSlot[] incubator = { new(), new(), new() };
        public readonly List<Lot> lots = new();
        public readonly List<Prisoner> prisoners = new();
        // This level's records, shown at the auction.
        public readonly Dictionary<string, int> trapStats = new(), roomStats = new();
        public string managerName = "Менеджер";
        public int stolenThisLevel, totalKills, wrathPower;
        public float monsterAura;                              // boss perk: extra damage for every monster
        public float deadline;                                 // Laplace's patience for this level, seconds
        public float darkCd, summonCd, caveCd;                 // control point cooldowns
        public float DeadlineFor(int lvl) => 240f + 30f * lvl;
        // Chests standing anywhere in the dungeon feed Laplace's magic: traps, monsters and the control point (up to 6).
        public int ChestCount { get { var n = 0; foreach (var r in rooms) n += r.Count(r.treasures); return n; } }
        public int ChestPower => Mathf.Min(6, ChestCount);
        public float CdMul => Mathf.Max(0.5f, 1f - 0.08f * ChestPower);
        public float gateWardUntil;                            // after a blow the gate's magic holds for 30 s
        public bool GateWarded => Time.time < gateWardUntil;
        public int gateHits;                                   // blows on the gate today
        // A soul that died greedy, holding a chest or among the treasure, weighs double on Laplace's scales.
        public static int SoulWorth(Adventurer a) => Worth(a.cls, a.level) * (a.carried.Count > 0 || a.room != null && a.room.type == RoomType.Treasure ? 2 : 1);
        public static int PrisonMax => 3 + Meta.Level("prison");
        bool bossPartyPending;
        public readonly List<(string title, string desc, Action apply)> rewards = new(); // pick one after a level
        public readonly List<string> log = new();

        public readonly List<(AdvClass cls, int lvl, string name)> nextParty = new(); // shown on the blueprint ahead of time
        readonly List<(AdvClass cls, int lvl, string name)> returning = new();        // escaped ones coming back for revenge
        bool heroPending;
        float eventTimer = 80f, fairUntil;

        public event Action Changed;
        public DungeonUI ui { get; private set; }

        public Room Viewing => ui ? ui.Viewing : null;
        public int SellMul => Time.time < fairUntil ? 2 : 1;

        // Laplace counts what a sacrifice is worth, not heads: beggars barely count, so the dungeon needs fame to draw real prey.
        public int Goal => 4 + level * 4;
        public static int Worth(AdvClass c, int lvl) => c.hero ? 10 : c.rabble ? 1 : c.rich ? 3 : 1 + lvl + (c.role == Role.Leader ? 2 : 0);

        public static string GoalName(Dungeon.Goal g) => g switch
        {
            Dungeon.Goal.Greed => "за сокровищами", Dungeon.Goal.Glory => "за славой: ищут бой", Dungeon.Goal.Careful => "осторожные: обходят опасное",
            Dungeon.Goal.Scout => "разведчики: идут в неизведанное", _ => "налётчики: прямиком к менеджеру",
        };

        Dungeon.Goal nextGoal;

        // ---------- Laplace's order: one extra task each level ----------
        public string orderKind;
        public int orderNeed, orderHave;
        public bool orderDone;
        public string OrderText => orderKind switch
        {
            "traps" => $"убить ловушками {orderNeed} авантюристов",
            "prison" => $"поймать в темницу {orderNeed}",
            "worthy" => $"принести жертву ценностью {orderNeed}+ за раз",
            _ => "ни одного удара по вратам за день",
        };
        public int OrderReward => 80 + 40 * level;
        public string OrderShort => orderDone ? "<color=#2a7a2a>выполнен</color>" : orderKind == "failed" ? "<color=#a02020>провален</color>"
            : orderKind switch
            {
                "traps" => $"убить ловушками {orderHave}/{orderNeed}",
                "prison" => $"в темницу {orderHave}/{orderNeed}",
                "worthy" => $"жертва ценой {orderNeed}+",
                _ => "врата целы",
            } + $" · +{OrderReward}";

        void RollOrder()
        {
            var kinds = new List<string> { "traps", "clean", "worthy" };
            if (level >= 2) kinds.Add("prison");
            orderKind = kinds[Random.Range(0, kinds.Count)];
            orderNeed = orderKind switch { "traps" => 2 + level / 2, "prison" => 1 + level / 4, "worthy" => 2 + PartyLevel, _ => 0 };
            orderHave = 0;
            orderDone = false;
        }

        void OrderProgress(string kind, int amount = 1)
        {
            if (orderDone || orderKind != kind) return;
            orderHave = kind == "worthy" ? Mathf.Max(orderHave, amount) : orderHave + amount;
            if (orderHave >= orderNeed) CompleteOrder();
        }

        void CompleteOrder()
        {
            orderDone = true;
            money += OrderReward;
            Meta.Souls += 2;
            popularity += 3;
            Event($"Заказ Лапласа выполнен: +{OrderReward} мон., +2 души, слава +3");
        }
        public Card Selected => selected >= 0 && selected < hand.Count ? hand[selected] : null;
        public bool HandFull => hand.Count >= HandMax;
        public bool FreeIncubator => Array.Exists(incubator, s => s.def == null);

        // Treasures lying in the dungeon keep adventurers interested: more of them come, and more often.
        public float Interest
        {
            get
            {
                var s = 1f;
                foreach (var r in rooms)
                    foreach (var t in r.treasures)
                        if (t != null) s += t.interest;
                return s;
            }
        }

        // ---------- popularity: who comes, how many, how often ----------

        public const float RichChance = 0.00005f; // 0.005% per adventurer
        public const float PrinceChance = 0.005f;  // 0.5% per adventurer

        // Nobody worth killing walks into an empty dungeon: without chests only rare beggars come.
        public float SpawnInterval => ChestCount == 0 ? 70f : Mathf.Clamp(45f - popularity * 0.5f - (Interest - 1f) * 2f, 12f, 50f);
        public int PartyLevel => popularity < 15 || ChestCount == 0 ? 1 : Mathf.Clamp(1 + (int)((popularity - 15f) / 15f), 1, 8);
        public int PartySizeMin => Mathf.Clamp(2 + (int)(popularity / 10f), 2, 10);
        public int PartySizeMax => Mathf.Min(10, PartySizeMin + 1);
        public float RabbleShare => ChestCount == 0 ? 1f : Mathf.Clamp01((25f - popularity) / 15f); // only rabble below 10, none from 25
        int MaxParties => popularity >= 50 ? 3 : 2;

        public string Fame => popularity < 10 ? "никому не известно" : popularity < 25 ? "местная байка" : popularity < 45 ? "известное"
            : popularity < 70 ? "знаменитое" : "легендарное";

        public string Visitors => popularity < 10 ? "бродяги и нищие" : popularity < 25 ? "новички вперемешку с оборванцами"
            : popularity < 45 ? "искатели приключений" : popularity < 70 ? "опытные ветераны" : "герои в зачарованной броне";

        void Awake()
        {
            I = this;
            Time.timeScale = 1;
        }

        void Start()
        {
            money = Meta.StartMoney; // set here: the scene keeps an old serialized value of the field
            lives = Meta.Run ? 2 : 3;
            deadline = DeadlineFor(1);
            BuildRooms();
            RollOrder();
            RollNextParty();
            foreach (var m in DB.Monsters)
                if (m.starter) unlocked.Add(m.id);
            hand.Add(MonsterCard(DB.Monster("slime")));
            hand.Add(MonsterCard(DB.Monster("slime")));
            hand.Add(MonsterCard(DB.Monster("skel_w")));
            hand.Add(MonsterCard(DB.Monster("skel_a")));
            hand.Add(new Card { kind = CardKind.Trap, trap = DB.Traps[0] });
            hand.Add(new Card { kind = CardKind.Trap, trap = DB.Traps[0] });
            hand.Add(new Card { kind = CardKind.Treasure, treasure = DB.Treasures[0] });
            ui = gameObject.AddComponent<DungeonUI>();
            ui.Init(this);
            Log("Лаплас ждёт жертв. Зайдите в комнаты и расставьте карты — первый отряд скоро придёт.");
            Notify();
        }

        void BuildRooms()
        {
            // name, type, blueprint position, rooms below it. The layout is fixed: the manager can't change it.
            var defs = new (string name, RoomType type, Vector2 pos, int[] next)[]
            {
                // tiers II and III are all monsters: whatever way a party takes, its first two rooms are a fight
                ("Вход", RoomType.Entrance, new Vector2(0.50f, 0.86f), new[] { 1, 2, 3 }),
                ("Зал стражи", RoomType.Monster, new Vector2(0.18f, 0.68f), new[] { 4 }),
                ("Караульня", RoomType.Monster, new Vector2(0.50f, 0.68f), new[] { 4, 5 }),
                ("Сторожка", RoomType.Monster, new Vector2(0.82f, 0.68f), new[] { 5 }),
                ("Казармы", RoomType.Monster, new Vector2(0.32f, 0.49f), new[] { 6, 7 }),
                ("Логово", RoomType.Monster, new Vector2(0.70f, 0.49f), new[] { 7, 8 }),
                // tier IV: the bait, chests between the torture chamber and the shaft
                ("Пыточная", RoomType.Monster, new Vector2(0.17f, 0.30f), new[] { 9 }),
                ("Склеп", RoomType.Treasure, new Vector2(0.39f, 0.30f), new[] { 9 }),
                ("Малый тайник", RoomType.Treasure, new Vector2(0.83f, 0.30f), new[] { 9 }),
                // tier V: the throne hall, the antechamber's last guard, then the manager's office with the main treasure
                ("Тронный зал", RoomType.Monster, new Vector2(0.40f, 0.11f), new[] { 10 }),
                ("Приёмная", RoomType.Boss, new Vector2(0.62f, 0.11f), new[] { 11 }),
                ("Кабинет менеджера", RoomType.Vault, new Vector2(0.84f, 0.11f), new int[0]),
                ("Глубокая пещера", RoomType.Monster, new Vector2(0.50f, 0.49f), new[] { 7 }),
                ("Старая шахта", RoomType.Monster, new Vector2(0.61f, 0.30f), new[] { 9 }),
                // entrances that open on their own as the dungeon gets known (see WorldChanges)
                ("Пролом", RoomType.Entrance, new Vector2(0.84f, 0.86f), new[] { 3 }),
                ("Старый колодец", RoomType.Entrance, new Vector2(0.16f, 0.86f), new[] { 1 }),
            };
            // The last two are built later by the manager: (room, rooms leading into it, price).
            var extra = new (int room, int[] from, int cost)[] { (12, new[] { 2 }, 300), (13, new[] { 5 }, 450) };
            for (var i = 0; i < defs.Length; i++)
            {
                var r = new Room { index = i, name = defs[i].name, type = defs[i].type, pos = defs[i].pos, next = defs[i].next };
                r.Build(i % 4 + 1);
                r.RefreshViews();
                rooms.Add(r);
            }
            foreach (var (room, from, cost) in extra)
            {
                rooms[room].locked = true;
                rooms[room].linkFrom = from;
                rooms[room].buildCost = cost;
            }
            foreach (var w in WorldChanges)
                if (w.room >= 0) { rooms[w.room].locked = rooms[w.room].hidden = true; rooms[w.room].linkFrom = new int[0]; }
            // Room properties: fixed in the classic game, shuffled over the rooms in a run.
            var effects = new[] { "damp", "crypt", "torture", "mine" };
            int[] homes = { 12, 7, 6, 13 };
            if (Meta.Run)
            {
                var candidates = new List<int> { 1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 13 };
                for (var i = 0; i < homes.Length; i++)
                {
                    var k = Random.Range(0, candidates.Count);
                    homes[i] = candidates[k];
                    candidates.RemoveAt(k);
                }
            }
            for (var i = 0; i < effects.Length; i++) rooms[homes[i]].effect = effects[i];
        }

        // What opens by itself, and at which level: new ways in, and old passages caving through.
        static readonly (int level, int room, int from, int to, string news)[] WorldChanges =
        {
            (3, 14, -1, -1, "Обвал пробил новую дыру в стене: «Пролом» ведёт прямо в Сторожку."),
            (5, -1, 1, 2, "Монстры прокопали ход: из Зала стражи можно пройти в Караульню."),
            (6, 15, -1, -1, "Горожане нашли «Старый колодец»: он ведёт в Зал стражи."),
            (8, -1, 6, 7, "Стена между Пыточной и Склепом рухнула: новый проход."),
        };

        // Opens everything due by the current level. announce: tell the player (false when loading a save).
        // Every night the dungeon shifts: corridors between tiers II-III and III-IV are dug anew and the room
        // properties move. Links only join neighbours on the blueprint, and every room keeps a way in and out.
        void ShuffleLabyrinth()
        {
            int[] tier2 = { 1, 2, 3 }, tier3 = { 4, 12, 5 }, tier4 = { 6, 7, 13, 8 };
            Relink(tier2, tier3);
            Relink(tier3, tier4);
            var candidates = new List<int>();
            foreach (var i in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 13 })
            {
                rooms[i].effect = null;          // a room not dug yet gets its property on a later night
                if (!rooms[i].locked) candidates.Add(i);
            }
            foreach (var e in new[] { "damp", "crypt", "torture", "mine" })
            {
                if (candidates.Count == 0) break;
                var k = Random.Range(0, candidates.Count);
                rooms[candidates[k]].effect = e;
                candidates.RemoveAt(k);
            }
            ui.RebuildTunnels();
            Event("Ночью подземелье перестроилось: новые ходы, свойства комнат сменились");
        }

        void Relink(int[] fromAll, int[] toAll)
        {
            var from = new List<Room>();
            var to = new List<Room>();
            foreach (var i in fromAll) if (!rooms[i].locked) from.Add(rooms[i]);
            foreach (var i in toAll) if (!rooms[i].locked) to.Add(rooms[i]);
            from.Sort((a, b) => a.pos.x.CompareTo(b.pos.x));
            to.Sort((a, b) => a.pos.x.CompareTo(b.pos.x));
            var links = new Dictionary<Room, List<int>>();
            foreach (var f in from) links[f] = new List<int>();
            Room Near(Room r, List<Room> among, bool second)
            {
                var sorted = new List<Room>(among);
                sorted.Sort((a, b) => Mathf.Abs(a.pos.x - r.pos.x).CompareTo(Mathf.Abs(b.pos.x - r.pos.x)));
                return sorted[second && sorted.Count > 1 ? 1 : 0];
            }
            foreach (var f in from)
            {
                links[f].Add(Near(f, to, Random.value < 0.3f).index);                       // usually the nearest, sometimes the next one
                if (Random.value < 0.45f) { var n = Near(f, to, true).index; if (!links[f].Contains(n)) links[f].Add(n); }
            }
            foreach (var t in to)                                                            // nobody is cut off
            {
                var reached = false;
                foreach (var l in links.Values) reached |= l.Contains(t.index);
                if (!reached) links[Near(t, from, false)].Add(t.index);
            }
            foreach (var (f, l) in links)
            {
                var keep = new List<int>();
                foreach (var n in f.next) if (Array.IndexOf(toAll, n) < 0) keep.Add(n);    // links to other tiers stay
                keep.AddRange(l);
                f.next = keep.ToArray();
            }
        }

        public void ApplyWorldChanges(bool announce)
        {
            foreach (var w in WorldChanges)
            {
                if (level < w.level) continue;
                if (w.room >= 0)
                {
                    var r = rooms[w.room];
                    if (!r.hidden) continue;
                    r.hidden = false;
                    BuildRoom(r, true);
                }
                else
                {
                    if (Array.IndexOf(rooms[w.from].next, w.to) >= 0) continue;
                    rooms[w.from].next = new List<int>(rooms[w.from].next) { w.to }.ToArray();
                    ui.RebuildTunnels();
                }
                if (announce) Event(w.news);
            }
        }

        // Rabble walks in the main door; a party with a plan picks the way in it knows least trouble about.
        Room ChooseEntrance(Party p)
        {
            Room best = rooms[0];
            var bestScore = float.MinValue;
            foreach (var r in rooms)
            {
                if (r.type != RoomType.Entrance || r.locked) continue;
                var score = Random.value * (p.tactics >= 2 ? 0.6f : 2f);
                if (p.known.TryGetValue(r.index, out var s)) score -= s.TrapCount * (p.goal == Dungeon.Goal.Careful ? 0.8f : 0.4f);
                if (p.goal == Dungeon.Goal.Scout && !p.known.ContainsKey(r.index)) score += 0.8f;
                if (score > bestScore) { bestScore = score; best = r; }
            }
            return best;
        }

        public void Notify() => Changed?.Invoke();

        public void Log(string msg)
        {
            log.Add(msg);
            if (log.Count > 6) log.RemoveAt(0);
        }

        Card MonsterCard(MonsterDef d, Attr a = Attr.None) => new() { kind = CardKind.Monster, monster = d, attr = a };

        void Update()
        {
            if (gameOver || inAuction) return;
            var dt = Time.deltaTime;
            if (dt <= 0) return;

            if (!tutorialHold)
            {
                spawnTimer -= dt;
                deadline -= dt;
                if (deadline <= 0) { DeadlineMissed(); if (gameOver) return; }
            }
            darkCd -= dt; summonCd -= dt; caveCd -= dt;
            saveTimer -= dt;
            if (saveTimer <= 0) { saveTimer = 60f; SaveSystem.Save(this); }
            if (spawnTimer <= 0)
            {
                spawnTimer = SpawnInterval;
                if (parties.Count < MaxParties) SpawnParty();
            }

            eventTimer -= dt;
            if (eventTimer <= 0) { eventTimer = Random.Range(70f, 110f); RandomEvent(); }

            if (money >= 1000) Achieve("miser");
            // fame fades in proportion to itself; only treasure on show (and survivors' tales) keep it up
            popularity = Mathf.Max(0, popularity + ((Interest - 1f) * 0.05f - 0.02f - popularity * 0.003f) * dt);

            foreach (var slot in incubator)
            {
                if (slot.def == null) continue;
                slot.t += dt * (1f + 0.15f * Meta.Level("grow"));
                if (slot.t < slot.def.grow || HandFull) continue;
                hand.Add(MonsterCard(slot.def, slot.attr));
                Log($"Инкубатор: вырос «{slot.def.name}» — карта в руке");
                slot.def = null;
                Notify();
            }

            adventurers.RemoveAll(a => !a || a.Dead || a.gone);
            foreach (var a in adventurers.ToArray())
            {
                if (!a.inTransit) continue;
                a.transitT += dt;
                if (a.transitT >= a.transitDur) a.EnterRoom(rooms[a.transitTo], !a.fleeing);
            }

            foreach (var p in parties.ToArray())
            {
                if (p.members.TrueForAll(m => !m || m.Dead || m.gone)) { parties.Remove(p); Summary(p, null); continue; }
                var adv = p.Advancing();
                if (adv.Count == 0) continue;
                var r = adv[0].room;
                if (adv.Exists(a => a.inTransit || !a.atExit || a.room != r)) continue;
                var next = ChooseNext(p, r);
                if (rooms[next].type == RoomType.Vault) { AssaultGate(p, adv); continue; } // the gate to the office: they hack at it
                if (rooms[next].Blocked) continue; // the only way on is buried: they wait and dig
                var slowest = float.MaxValue;
                foreach (var a in adv) slowest = Mathf.Min(slowest, a.speed);
                foreach (var a in adv) StartTransit(a, r.index, next, 6f / slowest);
            }
        }

        // Who comes next is decided one party ahead, so the player can prepare; the rich and the prince stay a surprise.
        public void RollNextParty()
        {
            nextParty.Clear();
            nextGoal = popularity < 10 ? (Random.value < 0.6f ? Dungeon.Goal.Greed : Dungeon.Goal.Careful) : (Dungeon.Goal)Random.Range(0, 5);
            var lvl = PartyLevel;
            var size = Random.Range(PartySizeMin, PartySizeMax + 1);
            if (heroPending)
            {
                heroPending = false;
                nextParty.Add((DB.Heroes[(level / 3 - 1) % DB.Heroes.Count], lvl, null));
            }
            if (bossPartyPending)
            {
                bossPartyPending = false;
                nextParty.Add((DB.BossLeaders[(level / 5 - 1) % DB.BossLeaders.Count], lvl + 1, null));
                size = Mathf.Max(size, 4);
            }
            if (returning.Count > 0 && Random.value < 0.5f)
            {
                var r = Random.Range(0, returning.Count);
                nextParty.Add(returning[r]);
                returning.RemoveAt(r);
            }
            var pool = DB.Classes.FindAll(c => c.role != Role.Leader);
            while (nextParty.Count < size)
            {
                var i = nextParty.Count;
                var c = Random.value < RabbleShare ? DB.Rabble[Random.Range(0, DB.Rabble.Count)]
                    : i == 0 && size >= 3 ? DB.Classes.Find(x => x.role == Role.Tank)
                    : i == 1 && lvl >= 3 && size >= 5 ? DB.Classes.Find(x => x.role == Role.Leader)
                    : pool[Random.Range(0, pool.Count)];
                nextParty.Add((c, lvl, null));
            }
        }

        public string NextPartyText()
        {
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            var weak = new HashSet<string>();
            foreach (var (c, lvl, n) in nextParty)
            {
                var key = n != null ? $"<color=#ff9a4a>{n} — мститель, ур. {lvl}</color>" : c.hero ? $"<color=#e090ff><b>ГЕРОЙ {c.name}</b></color>" : c.name;
                if (!counts.ContainsKey(key)) { counts[key] = 0; order.Add(key); }
                counts[key]++;
                if (c.weak != Attr.None) weak.Add(DB.AttrName(c.weak));
            }
            var list = new List<string>();
            foreach (var k in order) list.Add(counts[k] > 1 ? $"{k} ×{counts[k]}" : k);
            var lvlText = nextParty.Count > 0 ? nextParty[nextParty.Count - 1].lvl : 1;
            var worth = 0;
            foreach (var (c, lvl, _) in nextParty) worth += Worth(c, lvl);
            return $"{nextParty.Count} чел., ур. {lvlText}: " + string.Join(", ", list) + $"\n<color=#5a3a10>цель: {GoalName(nextGoal)} · ценность ≈{worth}</color>" +
                   (weak.Count > 0 ? $"\n<color=#2a4a90>уязвимы к: {string.Join(", ", weak)}</color>" : "");
        }

        void SpawnParty()
        {
            if (nextParty.Count == 0) RollNextParty();
            var plvl = nextParty[nextParty.Count - 1].lvl;
            var p = new Party { level = plvl, tactics = Mathf.Min(4, plvl), known = new Dictionary<int, RoomSeen>(rumors), size = nextParty.Count, goal = nextGoal };
            var gate = ChooseEntrance(p);
            var rabble = 0;
            foreach (var (planned, lvl, savedName) in nextParty)
            {
                var c = planned;
                var roll = Random.value;
                if (!c.hero && savedName == null) c = roll < RichChance ? DB.Rich : roll < RichChance + PrinceChance ? DB.Prince : c;
                if (c == DB.Rich) Achieve("rich");
                if (c.rabble) rabble++;
                if (c.hero) p.hero = true;
                var a = new GameObject("Adventurer").AddComponent<Adventurer>();
                a.Setup(c, lvl, p);
                p.members.Add(a);
                adventurers.Add(a);
                a.EnterRoom(gate, true);
                if (savedName != null)
                {
                    a.name = savedName;
                    a.maxCourage += 20; // angry: harder to scare away this time
                    a.courage = a.maxCourage;
                    Log($"<color=#ff9a4a>{a.name} вернулся отомстить (ур. {lvl})!</color>");
                }
                if (c.arrival != null)
                {
                    var msg = string.Format(c.arrival, a.name);
                    Log($"<color=#ffd84a>{msg}</color>");
                    ui.Speak(c.folders[0], a.name, Line(c));
                    Sfx.Chime();
                }
            }
            if (rabble == p.size) p.tactics = 1; // a mob of beggars has no plan
            if (p.hero) p.tactics = 4;
            parties.Add(p);
            var rumorsText = p.known.Count > 0 ? $", знают слухи о {p.known.Count} комн." : "";
            var via = gate.index == 0 ? "" : $" через «{gate.name}»";
            Log(rabble == p.size ? $"Пришли оборванцы{via}: {p.size} чел. с палками и ржавыми ножами{rumorsText}"
                : $"Пришёл отряд{via}: {p.size} чел., уровень {p.level}, {GoalName(p.goal)}" + (rabble > 0 ? $", из них оборванцев {rabble}" : "") + rumorsText);
            RollNextParty();
            Notify();
        }

        // What a newcomer says on the way in: shown with its portrait.
        static string Line(AdvClass c) =>
            c.cleanse ? "Свет очистит эти норы. Ни одна ловушка не устоит!"
            : c.thief ? "Сундуки, сундучки... Ваши монстры меня даже не заметят."
            : c == DB.Prince ? "Кажется, я свернул не туда... Эй, есть тут кто-нибудь?"
            : c.rich ? "Я заплачу любому, кто проведёт меня к сокровищам!"
            : c.hero ? "Менеджер подземелья! Твоё время вышло — я иду за тобой!"
            : "Ну и местечко...";

        public void Achieve(string id)
        {
            if (!Meta.Unlock(id)) return;
            Log($"<color=#ffd84a>Достижение: «{Meta.AchievementName(id)}»!</color>");
            ui.Toast($"Достижение открыто: «{Meta.AchievementName(id)}»");
            Sfx.Fanfare();
        }

        void Summary(Party p, string end)
        {
            var s = $"Итог отряда из {p.size}: погибло {p.dead}, сбежало {p.fled}" +
                    (p.lootValue > 0 ? $", добыча на {p.lootValue} мон." : "") +
                    (p.trapHits > 0 ? $", ловушки сработали {p.trapHits} раз" : "") +
                    (p.captured > 0 ? $", в темнице {p.captured}" : "") +
                    (end != null ? $" — {end}" : "");
            Log($"<color=#9cf>{s}</color>");
            ui.Toast(s);
        }

        void RandomEvent()
        {
            switch (Random.Range(0, 4))
            {
                case 0:
                    fairUntil = Time.time + 60f;
                    Event("Ярмарка в городе! 60 секунд торговец платит за добычу вдвое.");
                    break;
                case 1:
                    popularity += 8;
                    Event("Бард спел балладу о вашем подземелье: популярность +8.");
                    break;
                case 2:
                    var have = new List<Attr>();
                    foreach (var (k, v) in resources) if (v > 0) have.Add(k);
                    if (have.Count > 0)
                    {
                        var a = have[Random.Range(0, have.Count)];
                        resources[a]--;
                        Event($"Крысы прогрызли склад: пропал ресурс «{DB.AttrName(a)}».");
                    }
                    else
                    {
                        var lost = money / 10;
                        money -= lost;
                        Event($"Крысы прогрызли казну: −{lost} мон.");
                    }
                    break;
                default:
                    var bonus = 50 + 25 * level;
                    money += bonus;
                    Event($"Лаплас в хорошем настроении: премия +{bonus} мон.");
                    break;
            }
        }

        void Event(string msg)
        {
            Log($"<color=#ffd84a>Событие: {msg}</color>");
            ui.Toast(msg);
            Sfx.Chime();
            Notify();
        }

        // Unknown rooms are a coin toss; rumored treasure pulls, rumored traps and strong monsters push away.
        int ChooseNext(Party p, Room r)
        {
            var power = Mathf.Max(1f, p.Power());
            var best = r.next[0];
            var bestScore = float.MinValue;
            foreach (var n in r.next)
            {
                var room = rooms[n];
                var score = Random.value * 1.2f;
                if (room.Blocked) score -= 100f;
                var greed = p.goal == Dungeon.Goal.Greed ? 1f : p.goal == Dungeon.Goal.Raid ? 0f : 0.3f;
                score += room.Count(room.treasures) * greed; // they hear the chests clink
                if (p.known.TryGetValue(n, out var s))
                {
                    var danger = s.monsterPower / power;
                    score += s.treasureValue * 0.5f * greed;
                    score += p.goal switch
                    {
                        Dungeon.Goal.Glory => Mathf.Min(danger, 1.2f) - s.TrapCount * 0.2f,     // a good fight, not a slaughter
                        Dungeon.Goal.Careful => -s.TrapCount * 0.8f - danger * 2f,
                        Dungeon.Goal.Raid => -s.TrapCount * 0.5f - danger * 0.6f,
                        Dungeon.Goal.Scout => -0.6f,                                            // already mapped: look elsewhere
                        _ => -s.TrapCount * 0.4f - danger,
                    };
                }
                else if (p.goal == Dungeon.Goal.Scout) score += 0.8f;
                roomStats.TryGetValue(room.name, out var died); // word of today's dead travels fast
                score -= died * (p.goal == Dungeon.Goal.Careful ? 0.35f : 0.12f);
                if (score > bestScore) { bestScore = score; best = n; }
            }
            return best;
        }

        void StartTransit(Adventurer a, int from, int to, float duration)
        {
            a.inTransit = true;
            a.transitFrom = from;
            a.transitTo = to;
            a.transitT = 0;
            a.transitDur = duration;
            a.gameObject.SetActive(false);
        }

        public void StartFleeing(Adventurer a)
        {
            a.fleeing = true;
            Log($"{a.name} в ужасе бежит из подземелья!");
            FloatText.Spawn(a, "А-А-А!", new Color(1f, 0.9f, 0.3f), 0.5f);
            if (Viewing == a.room) Sfx.Scream();
            Notify();
        }

        // A fleeing adventurer reached the left door: back to the previous room, or out if this is the entrance.
        public void LeaveBackward(Adventurer a)
        {
            var cur = a.room.index;
            if (a.room.type == RoomType.Entrance) { Escape(a, "сбежал"); return; }
            var i = a.path.LastIndexOf(cur);
            var prev = i > 0 ? a.path[i - 1] : a.path.Count > 0 ? a.path[0] : 0;
            if (i >= 0) a.path.RemoveRange(i, a.path.Count - i);
            StartTransit(a, cur, prev, 6f / a.speed);
        }

        void Escape(Adventurer a, string how)
        {
            a.gone = true;
            foreach (var (roomIndex, s) in a.seen) rumors[roomIndex] = s;
            var stolen = 0f;
            foreach (var t in a.carried) stolen += t.interest;
            popularity += 1.5f + a.seen.Count * 0.3f + stolen * 2f;
            a.party.fled++;
            if (!a.cls.rich && !a.cls.hero && returning.Count < 6 && Random.value < 0.5f) returning.Add((a.cls, a.level + 1, a.name));
            Log($"{a.name} {how} и разносит слухи о {a.seen.Count} комн." + (a.carried.Count > 0 ? $" Унёс сокровищ: {a.carried.Count}" : ""));
            Destroy(a.gameObject);
            Notify();
        }

        // The party stands before Laplace's gate and hacks at it. Laplace doesn't kill them, he only guards the gate:
        // every blow that lands breaks a seal (a life), then the magic holds for 30 s. Kill them before the next blow.
        void AssaultGate(Party p, List<Adventurer> adv)
        {
            if (p.gateAt == 0)
            {
                p.gateAt = Time.time + 3f;
                Event($"Отряд у врат Лапласа! Убейте их, пока они не сломали печать");
                return;
            }
            if (Time.time < p.gateAt) return;
            p.gateAt = Time.time + 1.4f;
            foreach (var a in adv) a.StrikeGate();
            if (GateWarded) { LaplaceGate.Spark(); return; }
            lives--;
            gateHits++;
            gateWardUntil = Time.time + 30f;
            LaplaceGate.Hit();
            ManagerNpc.Flinch();
            Sfx.Trap();
            ui.Shake(0.8f);
            if (orderKind == "clean" && !orderDone) { orderKind = "failed"; Log("<color=#ff6060>Заказ Лапласа провален: отряд добрался до врат</color>"); }
            if (lives <= 0) { Log("<color=#ff6060>Последняя печать врат сломана. Лаплас расторгает договор.</color>"); GameOver(); return; }
            Event($"{adv[0].name} ударил по вратам! Сломана печать, осталось {lives}. Магия держит врата 30 с");
            ui.Speak("Laplace", "Лаплас", lives == 1 ? $"Последняя печать, {managerName}. Не разочаруй меня." : "Врата держатся. Пока. Убей их.");
        }

        void GameOver()
        {
            gameOver = true;
            Meta.AddScore(Score, level, managerName);
            Meta.Played = true;
            SaveSystem.Delete();
            Time.timeScale = 0;
            ui.ShowGameOver();
        }

        public int Score => totalKills * 10 + (level - 1) * 100;

        public void OnAdventurerKilled(Adventurer a)
        {
            var worth = SoulWorth(a);
            kills += worth;
            var greedy = worth > Worth(a.cls, a.level);
            if (worth > 1) FloatText.Spawn(a, greedy ? $"+{worth} силы · жадная душа" : $"+{worth} силы", greedy ? new Color(1f, 0.8f, 0.2f) : new Color(0.85f, 0.4f, 1f), 1.1f);
            if (Time.time - a.lastTrapHit < 0.6f) OrderProgress("traps");
            OrderProgress("worthy", worth);
            totalKills++;
            Meta.Souls += a.cls.hero ? 5 : 1;
            Achieve("blood");
            if (a.cls == DB.Prince) Achieve("prince");
            if (a.cls.hero) Achieve("hero");
            if (a.cls.cleanse || a.cls.thief) Achieve("boss_party");
            if (a.room.effect == "mine") { money += 10; FloatText.Spawn(a, "+10 из жилы", new Color(1f, 0.85f, 0.3f), 0.8f); }
            if (a.room.effect == "crypt")
            {
                var bones = new GameObject("Risen").AddComponent<Monster>();
                bones.Setup(a.room, -1, DB.Monster("skel_w"), Attr.None, 0.6f, 0, 0, a.transform.localPosition);
                bones.summoned = true;
                Log($"<color=#b0ffb0>{a.name} восстал скелетом в «{a.room.name}»!</color>");
            }
            loot.Add(a.gear);
            a.party.dead++;
            a.party.lootValue += a.gear.value;
            roomStats.TryGetValue(a.room.name, out var rk);
            roomStats[a.room.name] = rk + 1;
            ui.FlashRoom(a.room);
            if (Viewing == a.room) Sfx.Death();
            foreach (var m in a.room.monsters)
                if (m && !m.Dead) m.GainXp();
            if (a.cls.hero)
            {
                popularity += 5;
                ui.Toast($"Герой {a.name} пал в вашем подземелье! Слава растёт.");
                Sfx.Fanfare();
            }
            foreach (var t in a.carried)
                if (!HandFull) hand.Add(new Card { kind = CardKind.Treasure, treasure = t });
                else loot.Add(new Loot { name = t.name, value = t.cost });
            a.carried.Clear();
            if (a.cls.role is Role.Mage or Role.Healer && Random.value < 0.2f)
            {
                var res = (Attr)Random.Range(1, 4);
                resources[res]++;
                Log($"С мага выпал ресурс: {DB.AttrName(res)}!");
            }
            foreach (var o in adventurers)
                if (o && o != a && !o.Dead && !o.inTransit && o.room == a.room) o.Scare(12);
            Log($"{a.name} принесён в жертву Лапласу ({kills}/{Goal})");
            if (kills >= Goal) LevelComplete();
            Notify();
        }

        // Once a level the boss strikes a room himself: damage and terror for every adventurer in it.
        public void BossWrath(Room r)
        {
            if (wrath <= 0 || !r.HasAdventurers()) return;
            wrath--;
            foreach (var a in adventurers.ToArray())
                if (a && !a.Dead && !a.inTransit && a.room == r)
                {
                    FloatText.Spawn(a, "ГНЕВ ЛАПЛАСА", new Color(1f, 0.2f, 0.2f), 0.9f);
                    a.Scare(25);
                    // a blow that hurts everyone but kills only the weak: never more than 40% of anyone's health
                    a.TakeHit(Mathf.Min((10f + 3f * level) * (1f + 0.3f * wrathPower), a.maxHp * 0.4f), true);
                }
            Sfx.Trap();
            ui.Shake(0.6f);
            Log($"<color=#ff5050>Лаплас обрушил гнев на «{r.name}»!</color>");
            Notify();
        }

        void DeadlineMissed()
        {
            lives--;
            ManagerNpc.Flinch();
            ui.Shake(0.5f);
            Sfx.Trap();
            LaplaceGate.Hit();
            if (lives <= 0) { Log("<color=#ff6060>Лаплас потерял терпение. Менеджер уволен.</color>"); GameOver(); return; }
            deadline = 180f;
            Event($"Срок вышел! Лаплас ломает печать врат. Осталось: {lives}. Новый срок — 3 минуты");
        }

        // ---------- control point: works from the manager's office, stronger with more gold in the vault ----------

        public bool CanDark(Room r) => darkCd <= 0 && r.HasAdventurers();
        public bool CanSummon(Room r) => summonCd <= 0 && ChestPower >= 1 && r.HasAdventurers();
        public bool CanCave(Room r) => caveCd <= 0 && ChestPower >= 2 && r.type is RoomType.Monster or RoomType.Treasure or RoomType.Boss && !r.locked;

        public void Darkness(Room r)
        {
            if (!CanDark(r)) return;
            darkCd = 45f * CdMul;
            foreach (var a in adventurers.ToArray())
                if (a && !a.Dead && !a.inTransit && a.room == r)
                {
                    FloatText.Spawn(a, "ТЬМА", new Color(0.6f, 0.4f, 1f), 0.9f);
                    a.Scare(25 + 10 * ChestPower);
                }
            TrapFx.Burst(r.arena, Vector3.zero, new Color(0.1f, 0f, 0.2f, 0.8f), 24, 0.5f, 4f, 0.6f);
            ui.Shake(0.3f);
            Log($"<color=#b080ff>Тьма накрыла «{r.name}»</color>");
            Notify();
        }

        public void SummonGuard(Room r)
        {
            if (!CanSummon(r)) return;
            summonCd = 50f * CdMul;
            var n = 1 + ChestPower / 2;
            for (var k = 0; k < n; k++)
            {
                var at = new Vector3(Random.Range(-4f, 4f), Random.Range(-2f, 1f), 0);
                var m = new GameObject("Summoned").AddComponent<Monster>();
                m.Setup(r, -1, DB.Monster(level >= 5 ? "skel_a" : "skel_w"), Attr.None, 1f, Mathf.Min(3, level / 3), 0, at);
                m.summoned = true; // fights while there is someone to fight, then crumbles
                TrapFx.Burst(r.arena, at, new Color(0.7f, 0.9f, 1f, 0.8f), 10, 0.25f, 2.5f, 0.3f);
            }
            Log($"<color=#9cf>Из казны поднялись стражи ({n}) в «{r.name}»</color>");
            Notify();
        }

        public void CaveIn(Room r)
        {
            if (!CanCave(r)) return;
            caveCd = 60f * CdMul;
            r.blockedUntil = Time.time + 15f + 5f * ChestPower;
            foreach (var a in adventurers.ToArray())
                if (a && !a.Dead && !a.inTransit && a.room == r) a.TakeHit(8 + 3 * level, true);
            TrapFx.Burst(r.arena, new Vector3(0, 2f), new Color(0.45f, 0.38f, 0.3f, 0.9f), 30, 0.4f, 5f, 0.5f);
            Sfx.Trap();
            ui.Shake(0.7f);
            Log($"<color=#d0a070>Обвал завалил вход в «{r.name}» на {r.blockedUntil - Time.time:0} с</color>");
            Notify();
        }

        // ---------- prison ----------

        public bool Capture(Adventurer a)
        {
            if (prisoners.Count >= PrisonMax) return false;
            prisoners.Add(new Prisoner { name = a.name, gear = a.gear, level = a.level, worth = SoulWorth(a) });
            OrderProgress("prison");
            if (a.cls == DB.Prince) Achieve("prince");
            if (prisoners.Count >= PrisonMax) Achieve("jailer");
            foreach (var t in a.carried)
                if (!HandFull) hand.Add(new Card { kind = CardKind.Treasure, treasure = t });
            a.carried.Clear();
            a.party.captured++;
            a.gone = true;
            Log($"<color=#e0b070>{a.name} пойман сетью и брошен в темницу!</color>");
            Destroy(a.gameObject);
            Notify();
            return true;
        }

        public int Ransom(Prisoner p) => p.gear.value * 2 + 15 * p.level;

        public void ReleaseForRansom(Prisoner p)
        {
            money += Ransom(p);
            popularity += 1; // he tells the town about the dungeon
            prisoners.Remove(p);
            Sfx.Coin();
            Log($"За {p.name} заплатили выкуп: +{Ransom(p)} мон.");
            Notify();
        }

        public void SacrificePrisoner(Prisoner p)
        {
            prisoners.Remove(p);
            kills += p.worth;
            loot.Add(p.gear);
            foreach (var r in rooms)
                foreach (var m in r.monsters)
                    if (m && !m.Dead) m.GainXp();
            Sfx.Death();
            Log($"{p.name} принесён в жертву Лапласу из темницы ({kills}/{Goal}); монстры набрались опыта");
            if (kills >= Goal) LevelComplete();
            Notify();
        }

        public void OnMonsterKilled(Monster m)
        {
            foreach (var o in adventurers)
                if (o && !o.Dead && !o.inTransit && o.room == m.room) o.Encourage(4);
            Log($"Монстр «{m.name}» погиб в комнате «{m.room.name}»");
            Notify();
        }

        public void TrapFlash(Room r, PlacedTrap t)
        {
            trapStats.TryGetValue(t.def.name, out var n);
            trapStats[t.def.name] = n + 1;
            Room.Flash(t);
            var sprung = 0;
            foreach (var n2 in trapStats.Values) sprung += n2;
            if (sprung >= 20) Achieve("trapper");
            if (Viewing == r) Sfx.TrapOf(t.def.id);
            if (Viewing == r) ui.Shake(0.25f);
            StartCoroutine(Unflash(r));
        }

        IEnumerator Unflash(Room r)
        {
            yield return new WaitForSeconds(0.3f);
            r.RefreshViews(Selected);
        }

        // ---------- cards ----------

        public void Select(int i)
        {
            selected = selected == i ? -1 : i;
            Notify();
        }

        public void ClickRoom(Room r, Vector3 local)
        {
            local.z = 0; // a mouse point comes at the camera's depth, where nothing is drawn
            var card = Selected;
            if (card?.kind == CardKind.Trap) { PlaceTrap(r, local, card); return; }
            if (card == null && r.TrapNear(local, 0.7f) is { } near) { PickUpTrap(r, near); return; }

            var cell = -1;
            var best = 1.4f;
            for (var i = 0; i < r.slots.Length; i++)
            {
                var d = Vector2.Distance(local, r.slots[i] + new Vector3(0, 0.5f));
                if (d < best) { best = d; cell = i; }
            }
            if (cell < 0) return;

            if (card == null) { PickUp(r, cell); return; }
            if (!r.Accepts(card.kind))
            {
                Log($"«{card.Title}» сюда не поставить: {(card.kind == CardKind.Monster ? "монстров — в комнаты монстров" : "сокровища — в сокровищницы")}");
                return;
            }
            if (r.Occupied(cell, card.kind)) { Log("Ячейка занята"); return; }

            switch (card.kind)
            {
                case CardKind.Monster:
                    var m = new GameObject("Monster").AddComponent<Monster>();
                    m.Setup(r, cell, card.monster, card.attr, card.hpFrac, card.mlevel, card.xp);
                    r.monsters[cell] = m;
                    break;
                default:
                    r.treasures[cell] = card.treasure;
                    break;
            }
            hand.RemoveAt(selected);
            selected = -1;
            Log($"«{card.Title}» поставлен в «{r.name}»");
            Notify();
        }

        void PickUp(Room r, int cell)
        {
            var m = r.monsters[cell];
            if (!m && r.treasures[cell] == null) return;
            if (HandFull) { Log("Рука полна"); return; }
            if (r.HasAdventurers()) { Log("Нельзя забирать, пока в комнате авантюристы"); return; }

            if (m)
            {
                hand.Add(new Card { kind = CardKind.Monster, monster = m.def, attr = m.attr, hpFrac = m.hp / m.maxHp, mlevel = m.mlevel, xp = m.xp });
                r.monsters[cell] = null;
                m.room = null;
                Destroy(m.gameObject);
            }
            else
            {
                hand.Add(new Card { kind = CardKind.Treasure, treasure = r.treasures[cell] });
                r.treasures[cell] = null;
            }
            Log($"Забрано в руку из «{r.name}»");
            Notify();
        }

        // A trap goes on any free spot of any room's floor.
        void PlaceTrap(Room r, Vector3 local, Card card)
        {
            if (!Room.Walk.Contains(local)) { Log("Ловушку ставят на пол комнаты"); return; }
            if (r.TrapNear(local, 0.9f) != null) { Log("Слишком близко к другой ловушке"); return; }
            if (r.traps.Count >= r.TrapMax) { Log($"В «{r.name}» уже {r.TrapMax} ловушки: больше не поместится"); return; }
            r.AddTrap(card.trap, local, card.charges);
            hand.RemoveAt(selected);
            selected = -1;
            Log($"«{card.Title}» поставлена в «{r.name}»");
            Notify();
        }

        void PickUpTrap(Room r, PlacedTrap t)
        {
            if (HandFull) { Log("Рука полна"); return; }
            if (r.HasAdventurers()) { Log("Нельзя забирать, пока в комнате авантюристы"); return; }
            hand.Add(new Card { kind = CardKind.Trap, trap = t.def, charges = t.charges });
            r.RemoveTrap(t);
            Log($"Ловушка «{t.def.name}» забрана в руку");
            Notify();
        }

        // ---------- trader, incubator, auction ----------

        public void Sell(int i)
        {
            money += loot[i].value * SellMul;
            loot.RemoveAt(i);
            Sfx.Coin();
            Notify();
        }

        public void SellAll()
        {
            foreach (var l in loot) money += l.value * SellMul;
            loot.Clear();
            Sfx.Coin();
            Notify();
        }

        // A new monster room dug next to the existing ones: another corridor the adventurers may take.
        public void BuildRoom(Room r, bool free = false)
        {
            if (!r.locked) return;
            if (!free && money < r.buildCost) { Log($"На «{r.name}» нужно {r.buildCost} мон."); return; }
            if (!free) money -= r.buildCost;
            r.locked = false;
            foreach (var f in r.linkFrom)
            {
                var n = new List<int>(rooms[f].next) { r.index };
                rooms[f].next = n.ToArray();
            }
            if (!free) { Log($"Пристроена новая комната «{r.name}»!"); Achieve("builder"); }
            ui.RebuildTunnels();
            Notify();
        }

        // One more cell for monsters or chests; each costs more than the last.
        public void Expand(Room r)
        {
            if (!r.CanExpand || money < r.ExpandCost) return;
            money -= r.ExpandCost;
            r.AddSlot();
            Log($"Комната «{r.name}» расширена: ячеек {r.slots.Length}");
            Notify();
        }

        public void Buy(Card card, int cost)
        {
            if (money < cost || HandFull) return;
            money -= cost;
            hand.Add(card);
            Notify();
        }

        public void Incubate(MonsterDef d)
        {
            var slot = Array.Find(incubator, s => s.def == null);
            if (slot == null || money < d.cost) return;
            money -= d.cost;
            slot.def = d;
            slot.t = 0;
            slot.attr = Attr.None;
            if (incubAttr != Attr.None && resources[incubAttr] > 0)
            {
                resources[incubAttr]--;
                slot.attr = incubAttr;
                if (resources[incubAttr] == 0) incubAttr = Attr.None;
            }
            Notify();
        }

        void LevelComplete()
        {
            inAuction = true;
            lastSalary = 150 + 100 * level + Mathf.RoundToInt(popularity * 2f); // a famous dungeon pays better
            if (orderKind == "clean" && !orderDone) CompleteOrder();
            money += lastSalary;
            foreach (var a in adventurers)
                if (a) Destroy(a.gameObject);
            adventurers.Clear();
            parties.Clear();
            RollLots();
            RollRewards();
            Time.timeScale = 0;
            Log($"Уровень {level} пройден! Зарплата от Лапласа: {lastSalary}");
            Sfx.Fanfare();
            ui.ShowNightfall();
        }

        // The boss offers one gift of three: money, cards, lives or a lasting boss power.
        void RollRewards()
        {
            rewards.Clear();
            var pool = new List<(string, string, Action)>
            {
                ("Казна Лапласа", "+200 монет", () => money += 200),
                ("Запас ловушек", "две карты «Огненная руна»", () => { for (var i = 0; i < 2; i++) if (!HandFull) hand.Add(new Card { kind = CardKind.Trap, trap = DB.Traps.Find(x => x.id == "fire") }); }),
                ("Вторая жизнь", "+1 жизнь", () => lives++),
                ("Ярость Лапласа", "гнев Лапласа бьёт на 30% сильнее (навсегда)", () => wrathPower++),
                ("Аура страха", "все монстры наносят +10% урона (навсегда)", () => monsterAura += 0.1f),
                ("Лишний заряд", "+1 заряд гнева на следующий день", () => wrath += 1),
                ("Редкие ресурсы", "по одному каждого ресурса", () => { resources[Attr.Fire]++; resources[Attr.Stone]++; resources[Attr.Troll]++; }),
                ("Слава", "+10 популярности: больше гостей и добычи", () => popularity += 10),
            };
            for (var i = 0; i < 3; i++)
            {
                var k = Random.Range(0, pool.Count);
                rewards.Add(pool[k]);
                pool.RemoveAt(k);
            }
        }

        public void TakeReward(int i)
        {
            if (i < 0 || i >= rewards.Count) return;
            rewards[i].apply();
            Log($"Дар Лапласа: «{rewards[i].title}»");
            Sfx.Chime();
            rewards.Clear();
            Notify();
        }

        void RollLots()
        {
            lots.Clear();
            static int Price(float p) => Mathf.RoundToInt(p * Random.Range(0.8f, 1.3f));
            foreach (var res in new[] { Attr.Fire, Attr.Stone, Attr.Troll })
                lots.Add(new Lot { title = $"Ресурс: {DB.AttrName(res)} ({DB.AttrEffect(res)})", price = Price(50), buy = () => resources[res]++ });
            var locked = DB.Monsters.FindAll(m => !m.hireOnly && !unlocked.Contains(m.id));
            for (var i = 0; i < 3 && locked.Count > 0; i++)
            {
                var m = locked[Random.Range(0, locked.Count)];
                locked.Remove(m);
                lots.Add(new Lot { title = $"Рецепт: {m.name} (HP {m.hp}, броня {m.armor}, урон {m.damage})", price = Price(m.cost * 3), buy = () => unlocked.Add(m.id) });
            }
            foreach (var m in DB.Monsters.FindAll(x => x.hireOnly))
                lots.Add(new Lot { title = $"Нанять: {m.name} (HP {m.hp}, урон {m.damage})", price = Price(m.cost), needsHand = true, buy = () => hand.Add(MonsterCard(m)) });
        }

        public void BuyLot(Lot lot)
        {
            if (lot.sold || money < lot.price || (lot.needsHand && HandFull)) return;
            money -= lot.price;
            lot.sold = true;
            lot.buy();
            Notify();
        }

        public void NextLevel()
        {
            level++;
            kills = 0;
            wrath = 1;
            deadline = DeadlineFor(level);
            gateHits = 0;
            gateWardUntil = 0;
            trapStats.Clear();
            roomStats.Clear();
            stolenThisLevel = 0;
            inAuction = false;
            spawnTimer = 25f;
            if (level % 3 == 0) heroPending = true;
            if (level % 5 == 0) bossPartyPending = true;
            if (heroPending || bossPartyPending) RollNextParty();
            if (level >= 5) Achieve("level5");
            if (level >= 10) Achieve("level10");
            ApplyTimeScale();
            RollOrder();
            ShuffleLabyrinth();
            ApplyWorldChanges(true);
            Log($"Уровень {level}: нужно {Goal} силы жертв. Заказ Лапласа: {OrderText}");
            SaveSystem.Save(this);
            Notify();
        }

        public void TogglePause()
        {
            paused = !paused;
            ApplyTimeScale();
        }

        public void SetMenu(bool on)
        {
            inMenu = on;
            ApplyTimeScale();
        }

        public void ApplyTimeScale() => Time.timeScale = paused || inAuction || gameOver || inMenu ? 0 : GameSettings.Speed;

        public void Restart()
        {
            DungeonUI.SkipMenu = true; // "start over" goes straight into the game
            Time.timeScale = 1;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
    }
}
