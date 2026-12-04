using System.Collections.Generic;
using UnityEngine;

namespace Dungeon
{
    public class Party
    {
        public readonly List<Adventurer> members = new();
        public int level, tactics, size, dead, fled, trapHits, lootValue, captured;
        public bool hero;
        public Dictionary<int, RoomSeen> known;    // rumors heard before entering
        public Goal goal;
        public float gateAt;                         // when the next blow on Laplace's gate falls
        public readonly HashSet<PlacedTrap> knownTraps = new(); // one member steps on a trap or spots it: everyone knows

        public List<Adventurer> Advancing()
        {
            var list = new List<Adventurer>();
            foreach (var m in members)
                if (m && !m.Dead && !m.fleeing && !m.gone) list.Add(m);
            return list;
        }

        public bool LeaderAlive()
        {
            foreach (var m in members)
                if (m && !m.Dead && !m.gone && m.cls.role == Role.Leader) return true;
            return false;
        }

        public float Power()
        {
            var p = 0f;
            foreach (var m in Advancing()) p += m.maxHp * 0.1f + m.damage / m.cooldown * 2f + m.armor;
            return p;
        }

        // Everyone hits the same monster: the one that deals the most damage for the health it has left.
        public Monster FocusTarget(Room r)
        {
            Monster best = null;
            var bestScore = 0f;
            foreach (var f in Fighter.All)
                if (f is Monster m && m.room == r && !m.Dead)
                {
                    var score = m.damage / Mathf.Max(0.3f, m.cooldown) / Mathf.Max(1f, m.hp);
                    if (!best || score > bestScore) { best = m; bestScore = score; }
                }
            return best;
        }

        public int Index(Adventurer a) => members.IndexOf(a);
    }

    // Crosses each room from the left door to the right one, fighting the monsters there.
    // Low courage makes it flee back the way it came; tactics improve with the party's level.
    public class Adventurer : Fighter
    {
        [System.NonSerialized] public AdvClass cls;
        [System.NonSerialized] public Party party;
        public int level;
        public float mana, maxMana, courage, maxCourage, baseSpeed, slowUntil, burnUntil, nextBurn;
        public bool fleeing, gone, atExit, inTransit, prepared;
        public int transitFrom, transitTo;
        public float transitT, transitDur;
        public readonly List<int> path = new();
        public readonly List<TreasureDef> carried = new();
        public readonly Dictionary<int, RoomSeen> seen = new();
        [System.NonSerialized] public Loot gear;

        readonly HashSet<PlacedTrap> passedTraps = new();
        HashSet<PlacedTrap> knownTraps => party.knownTraps;
        public float lastTrapHit = -99f;
        readonly HashSet<int> passed = new();
        bool shocked;
        int openingSlot = -1;   // the chest being pried open, or -1
        float openUntil;
        const float OpenTime = 1.8f;

        public override bool IsMonster => false;
        public bool Slowed => Time.time < slowUntil;

        public void Setup(AdvClass c, int lvl, Party p)
        {
            cls = c;
            level = lvl;
            party = p;
            var mul = 1f + 0.2f * (lvl - 1);
            maxHp = hp = c.hp * mul * Meta.EnemyMul;
            maxMana = mana = c.mana * mul;
            damage = c.strength * mul * Meta.EnemyMul;
            armor = c.defense * (1f + 0.15f * (lvl - 1));
            speed = baseSpeed = c.speed;
            range = c.range;
            cooldown = c.cooldown;
            ranged = c.ranged;
            maxCourage = c.courage + 5f * (lvl - 1);
            courage = maxCourage;
            name = c.hero ? c.name : $"{c.name} {DB.Names[Random.Range(0, DB.Names.Length)]}";

            // Better gear the higher the level: it sells for more.
            if (c.gearMax > 0)
                gear = new Loot { name = c.gear[Random.Range(0, c.gear.Length)], value = Random.Range(c.gearMin, c.gearMax + 1) };
            else
            {
                var tier = Mathf.Min(c.gear.Length - 1, Random.Range(0, lvl));
                gear = new Loot { name = $"{c.gear[tier]} (ур. {lvl})", value = Mathf.RoundToInt((10 + lvl * 12) * Random.Range(0.7f, 1.3f)) };
            }

            foreach (var s in p.known.Values) p.knownTraps.UnionWith(s.traps); // a trap moved since is a new object: unknown again
            if (p.goal == Goal.Glory) maxCourage *= 1.3f;
            courage = maxCourage;

            var folder = c.folders[Mathf.Min(c.folders.Length - 1, (lvl - 1) / 2)];
            Build(folder, 2f, c.tint);
            if (maxMana > 0) AddBar(new Color(0.3f, 0.5f, 1f), () => mana / maxMana);
            AddBar(new Color(1f, 0.6f, 0.1f), () => courage / maxCourage);
        }

        public void EnterRoom(Room r, bool fromLeft)
        {
            room = r;
            transform.SetParent(r.arena, false);
            transform.localPosition = new Vector3(fromLeft ? Room.Walk.xMin : Room.Walk.xMax, Random.Range(Room.Walk.yMin + 0.3f, Room.Walk.yMax - 0.3f));
            inTransit = false;
            atExit = false;
            passed.Clear();
            passedTraps.Clear();
            gameObject.SetActive(true);
            seen[r.index] = RoomSeen.Of(r);
            if (fleeing) return;

            path.Add(r.index);
            // Rumors said exactly these monsters stand exactly here: the party has a plan for them.
            prepared = party.known.TryGetValue(r.index, out var rumor) && rumor.monsterCount > 0 && rumor.monsterSig == r.MonsterSignature();
            if (seen[r.index].monsterPower > party.Power() * 1.2f) Scare(10);
            if (r.effect == "torture") { Scare(15); FloatText.Spawn(this, "стоны...", new Color(0.8f, 0.5f, 1f), 0.4f); }
        }

        public void Scare(float amount)
        {
            if (party.LeaderAlive() && cls.role != Role.Leader) amount *= 0.5f;
            if (party.goal == Goal.Careful) amount *= 1.2f;
            courage = Mathf.Max(0, courage - amount);
        }

        public void Encourage(float amount) => courage = Mathf.Min(maxCourage, courage + amount);

        public override void TakeHit(float amount, bool ignoreArmor = false)
        {
            base.TakeHit(amount, ignoreArmor);
            if (!Dead && !shocked && hp < maxHp * 0.3f) { shocked = true; Scare(15); }
        }

        void Update()
        {
            if (Dead || inTransit) return;
            if (maxMana > 0) mana = Mathf.Min(maxMana, mana + (cls.role == Role.Healer ? 4f : 3f) * Time.deltaTime);
            speed = (Slowed ? baseSpeed * 0.4f : baseSpeed) * (room.effect == "damp" ? 0.7f : 1f) * (OnTrap() ? 0.5f : 1f);
            if (Time.time < burnUntil && Time.time >= nextBurn)
            {
                nextBurn = Time.time + 1f;
                TakeHit(5f, true);
                if (Dead) return;
            }
            if (Stunned) { anim.Idle(); return; }
            CheckCells();
            if (!fleeing && courage <= (party.goal == Goal.Scout ? 30 : 15))
            {
                passedTraps.Clear(); // running back the way it came, it can step on the same traps again
                DungeonGame.I.StartFleeing(this);
            }

            if (fleeing)
            {
                Step(new Vector3(Room.Walk.xMin, Pos.y), speed * 1.15f);
                if (Pos.x <= Room.Walk.xMin + 0.3f) DungeonGame.I.LeaveBackward(this);
                return;
            }

            var enemy = Nearest<Monster>();
            if (openingSlot >= 0)
            {
                var i = openingSlot;
                if (enemy || i >= room.slots.Length || room.treasures[i] == null) { openingSlot = -1; room.Pry(i, 0); }
                else
                {
                    Step(Pos, 0);
                    Face(room.slots[i].x - Pos.x);
                    room.Pry(i, 1f - (openUntil - Time.time) / OpenTime);
                    if (Time.time >= openUntil) Grab(i);
                    return;
                }
            }
            if (!enemy)
            {
                // Between fights the healer patches the party up on the move.
                if (cls.role == Role.Healer && mana >= 20 && Ready && WoundedAlly() is { } hurt)
                {
                    mana -= 20;
                    Cooldown();
                    anim.Attack();
                    Projectile.Fire(this, hurt, 15f + damage * 2f, cls.shot, 0, true);
                }
                // Greed first: walk to the next chest ahead, then on to the exit. Raiders don't stop for chests.
                var lure = party.goal == Goal.Raid ? null : TreasureAhead();
                var exitX = room.type == RoomType.Boss ? LaplaceGate.At.x + 0.6f : Room.Walk.xMax; // in the antechamber they walk up to the gate
                Step(lure ?? new Vector3(exitX, Pos.y), speed);
                atExit = lure == null && Pos.x >= exitX - 0.6f;
                return;
            }
            atExit = false;
            Fight(enemy);
        }

        // Traps go off and treasures are grabbed as the adventurer walks over their cell.
        void CheckCells()
        {
            foreach (var t in room.traps)
            {
                if (passedTraps.Contains(t) || Mathf.Abs(Pos.x - t.pos.x) > 0.4f || Mathf.Abs(Pos.y - t.pos.y) > 1f) continue;
                if (!t.Ready) continue; // still re-arming after the last one
                passedTraps.Add(t);
                var trap = t.def;
                var careful = party.goal == Goal.Careful && party.tactics >= 2 ? 0.15f : 0f; // known traps: half the time they step around
                var avoid = cls.trapBlind ? 0f : cls.thief ? 0.85f : (knownTraps.Contains(t) ? 0.5f + careful : 0.05f + careful) + (cls.role == Role.Rogue ? 0.3f : 0f);
                var known = knownTraps.Contains(t);
                knownTraps.Add(t);
                if (Random.value < avoid)
                {
                    // a rogue who knows where it is takes it apart for the next ones
                    if (known && (cls.role == Role.Rogue || cls.thief) && Random.value < 0.5f)
                    {
                        DungeonGame.I.Log($"<color=#ffb347>{name} обезвредил ловушку «{trap.name}»</color>");
                        FloatText.Spawn(this, "обезврежено", new Color(1f, 0.7f, 0.3f), 0.5f);
                        room.RemoveTrap(t);
                        break; // the list just changed
                    }
                    DungeonGame.I.Log($"{name} обошёл ловушку «{trap.name}»");
                    continue;
                }
                DungeonGame.I.TrapFlash(room, t);
                lastTrapHit = Time.time;
                t.readyAt = Time.time + 2.5f / (1f + 0.25f * DungeonGame.I.ChestPower); // gold in the vault oils the springs
                if (--t.charges <= 0)
                {
                    DungeonGame.I.Log($"Ловушка «{trap.name}» в «{room.name}» сломалась");
                    room.RemoveTrap(t);
                }
                DungeonGame.I.Log($"{name} попал в ловушку «{trap.name}»");
                party.trapHits++;
                slowUntil = Mathf.Max(slowUntil, Time.time + Mathf.Max(1.5f, trap.slow));
                FloatText.Spawn(this, "замедлен", new Color(0.5f, 1f, 0.4f), 0.5f);
                Scare(8 + trap.fear);
                if (trap.damage > 0) TakeHit(trap.damage * (1f + 0.1f * (DungeonGame.I.level - 1)) * (1f + 0.15f * Meta.Level("traps")), true);
                if (cls.cleanse && t.charges > 0)
                {
                    DungeonGame.I.Log($"<color=#fff0a0>Святой свет {name}: ловушка «{trap.name}» рассыпалась</color>");
                    room.RemoveTrap(t);
                    if (Dead) return;
                    break; // the list just changed
                }
                if (Dead) return;
                if (t.charges <= 0) break; // broken and gone: the list just changed
                if (trap.burn > 0) { burnUntil = Time.time + trap.burn; nextBurn = Time.time + 1f; }
                if (trap.capture && !cls.hero && (cls.rabble || hp < maxHp * 0.6f) && DungeonGame.I.Capture(this)) return;
                if (trap.turn && !cls.hero && !fleeing)
                {
                    passedTraps.Clear();
                    DungeonGame.I.StartFleeing(this);
                }
            }
            if (Time.time < burnUntil) lastTrapHit = Time.time; // burning to death still counts as the trap's kill
            for (var i = 0; i < room.slots.Length; i++)
            {
                if (passed.Contains(i) || openingSlot >= 0 || Mathf.Abs(Pos.x - room.slots[i].x) > 0.4f || Mathf.Abs(Pos.y - room.slots[i].y) > 0.6f) continue;
                if (room.type == RoomType.Treasure && !fleeing && room.treasures[i] != null)
                {
                    openingSlot = i; // stops and pries the lid open before taking it
                    openUntil = Time.time + OpenTime;
                    FloatText.Spawn(this, "вскрывает...", new Color(1f, 0.85f, 0.4f), 0.4f);
                }
            }
        }

        public void StrikeGate()
        {
            Face(1f);
            anim.Attack();
        }

        void Grab(int i)
        {
            openingSlot = -1;
            passed.Add(i);
            var treasure = room.treasures[i];
            room.Pry(i, 0);
            TrapFx.Burst(room.arena, room.slots[i] + new Vector3(0, 0.6f), new Color(1f, 0.85f, 0.3f, 0.9f), 8, 0.18f, 2.5f, 0.2f);
            Sfx.Coin();
            carried.Add(treasure);
            room.treasures[i] = null;
            room.RefreshViews();
            Encourage(10);
            DungeonGame.I.Log($"{name} забрал «{treasure.name}»!");
            DungeonGame.I.Notify();
        }

        bool OnTrap()
        {
            foreach (var t in room.traps)
                if (Mathf.Abs(Pos.x - t.pos.x) < 0.6f && Mathf.Abs(Pos.y - t.pos.y) < 1f) return true;
            return false;
        }

        void Fight(Monster nearest)
        {
            var t = party.tactics;
            var target = t >= 3 ? party.FocusTarget(room) ?? nearest : nearest;
            if (cls.role == Role.Tank && t >= 3) target = ThreatToBackline() ?? target;
            var dmg = damage * (prepared ? 1.25f : 1f);

            // Wounded fighters fall back behind the line (veteran parties only).
            if (t >= 4 && cls.role != Role.Tank && hp < maxHp * 0.3f && Dist(nearest) < 3f)
            {
                Step(Pos + new Vector3(-2f, 0), speed);
                return;
            }

            if (cls.role == Role.Healer && mana >= 20 && Ready && WoundedAlly() is { } ally)
            {
                mana -= 20;
                Cooldown();
                Face(ally.Pos.x - Pos.x);
                anim.Attack();
                Projectile.Fire(this, ally, 15f + damage * 2f, cls.shot, 0, true);
                return;
            }

            if (ranged)
            {
                // Ranged keep their distance from monsters once the party knows how to fight.
                if (t >= 2 && Dist(nearest) < 2.5f) Step(Pos + (Pos - nearest.Pos).normalized * 2f, speed);
                else if (Dist(target) > range) Step(target.Pos, speed);
                else { Step(Pos, 0); Face(target.Pos.x - Pos.x); }

                if (Dist(target) > range || !Ready) return;
                if (cls.role == Role.Mage)
                {
                    if (mana < 15) return;
                    mana -= 15;
                    Strike(target, dmg, cls.shot, 1.5f);
                }
                else Strike(target, cls.role == Role.Healer ? dmg * 0.8f : dmg, cls.shot);
                return;
            }

            if (Dist(target) > range * 0.85f)
            {
                var side = t >= 2 && cls.role != Role.Tank ? (party.Index(this) % 2 == 0 ? -1f : 1f) : Pos.x <= target.Pos.x ? -1f : 1f; // flank from both sides
                Step(target.Pos + new Vector3(side * range * 0.6f, 0), speed);
            }
            else { Step(Pos, 0); Face(target.Pos.x - Pos.x); }
            if (Dist(target) <= range && Ready) Strike(target, dmg, Color.white);
        }

        Vector3? TreasureAhead()
        {
            if (room.type != RoomType.Treasure) return null;
            Vector3? best = null;
            for (var i = 0; i < room.slots.Length; i++)
                if (room.treasures[i] != null && room.slots[i].x > Pos.x - 0.3f && (best == null || room.slots[i].x < best.Value.x))
                    best = room.slots[i];
            return best;
        }

        Adventurer WoundedAlly()
        {
            Adventurer best = null;
            foreach (var f in All)
                if (f is Adventurer a && a.room == room && !a.Dead && a.hp < a.maxHp * 0.7f && Dist(a) <= range && (!best || a.hp / a.maxHp < best.hp / best.maxHp))
                    best = a;
            return best;
        }

        // The monster that got closest to an archer, mage or healer of the party.
        Monster ThreatToBackline()
        {
            Monster best = null;
            var bestDist = 2.5f;
            foreach (var f in All)
                if (f is Adventurer a && a.room == room && a.ranged && !a.Dead)
                    foreach (var g in All)
                        if (g is Monster m && m.room == room && !m.Dead && a.Dist(m) < bestDist) { bestDist = a.Dist(m); best = m; }
            return best;
        }

        protected override void OnDeath() => DungeonGame.I.OnAdventurerKilled(this);
    }
}
