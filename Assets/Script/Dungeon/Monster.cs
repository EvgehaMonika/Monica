using UnityEngine;

namespace Dungeon
{
    // Waits on its cell; when adventurers are in its room it attacks the nearest one, then goes back.
    public class Monster : Fighter
    {
        [System.NonSerialized] public MonsterDef def;
        public Attr attr;
        public int slot, mlevel, xp;
        public bool summoned;                  // a slime half or an illusion: no cell, gone after the fight
        Vector3 home;
        float abilityAt, expireAt;

        public override bool IsMonster => true;

        public void Setup(Room r, int cell, MonsterDef d, Attr a, float hpFrac, int lvl = 0, int exp = 0, Vector3? at = null, float scaleMul = 1f)
        {
            mlevel = lvl;
            xp = exp;
            room = r;
            slot = cell;
            def = d;
            attr = a;
            name = d.name + DB.AttrSuffix(a) + DB.Stars(lvl);
            maxHp = d.hp * (a == Attr.Troll ? 1.5f : 1f) * DB.LevelMul(lvl) * (1f + 0.1f * Meta.Level("flesh"));
            hp = maxHp * hpFrac;
            armor = d.armor + (a == Attr.Stone ? 5f : 0f);
            damage = d.damage * (a == Attr.Fire ? 1.5f : 1f) * DB.LevelMul(lvl);
            speed = d.speed;
            range = d.range;
            cooldown = d.cooldown;
            ranged = d.ranged;
            transform.SetParent(r.arena, false);
            home = at ?? r.slots[cell];
            transform.localPosition = home;
            var tint = a switch
            {
                Attr.Fire => new Color(1f, 0.75f, 0.6f),
                Attr.Stone => new Color(0.75f, 0.78f, 0.9f),
                Attr.Troll => new Color(0.75f, 1f, 0.75f),
                _ => Color.white,
            };
            Build(d.folder, d.scale * scaleMul, tint);
            body.flipX = true; // face the door the adventurers come through
        }

        void Update()
        {
            if (Dead) return;
            if (expireAt > 0 && Time.time > expireAt) { Destroy(gameObject); return; }
            var target = Nearest<Adventurer>();
            if (!target && summoned) { Destroy(gameObject); return; } // halves and illusions only live for the fight
            if (target) UseAbility(target);
            if (!target)
            {
                Step(home, speed);
                if ((Pos - home).sqrMagnitude < 0.01f) body.flipX = true;
                return;
            }

            var dist = Dist(target);
            if (dist > range * 0.85f)
            {
                // Melee stands beside the target, not on it.
                var side = Pos.x >= target.Pos.x ? 1f : -1f;
                Step(target.Pos + new Vector3(side * range * 0.6f, 0), speed);
            }
            else
            {
                Step(Pos, 0);
                Face(target.Pos.x - Pos.x);
            }

            if (dist > range || !Ready) return;
            if (!def.boss) { Strike(target, damage * Bonus(target), def.shot); return; }

            // Bosses cleave every adventurer in reach.
            Cooldown();
            Face(target.Pos.x - Pos.x);
            anim.Attack();
            foreach (var f in All.ToArray())
                if (f is Adventurer a && a.room == room && !a.Dead && Dist(a) <= range) a.TakeHit(damage * Bonus(a));
        }

        Monster Summon(Vector3 at, float hpShare, float scaleMul)
        {
            var m = new GameObject("Summoned").AddComponent<Monster>();
            m.Setup(room, -1, def, attr, 1f, mlevel, 0, at, scaleMul);
            m.summoned = true;
            m.maxHp *= hpShare;
            m.hp = m.maxHp;
            m.damage *= 0.6f;
            return m;
        }

        void UseAbility(Adventurer target)
        {
            if (summoned || Time.time < abilityAt) return;
            switch (def.ability)
            {
                case "petrify" when Dist(target) < 5f && !target.cls.hero:
                    abilityAt = Time.time + 7f;
                    target.Stun(2.5f);
                    break;
                case "clone":
                    abilityAt = float.MaxValue; // once per placement
                    var c = Summon(Room.Clamp(Pos + new Vector3(-1f, 0.6f)), 0.4f, 1f);
                    c.expireAt = Time.time + 12f;
                    c.tint = new Color(1f, 0.7f, 1f, 0.6f);
                    FloatText.Spawn(this, "иллюзия!", new Color(1f, 0.5f, 0.9f), 0.5f);
                    break;
            }
        }

        // Combos: an attribute against the class weak to it, ranged shots against the slowed (gas).
        float Bonus(Adventurer a)
        {
            var b = 1f;
            if (attr != Attr.None && attr == a.cls.weak) { b *= 2f; FloatText.Spawn(a, "СЛАБОСТЬ!", new Color(1f, 0.6f, 0.1f), 0.5f); }
            if (ranged && a.Slowed) b *= 1.5f;
            // Synergies: a pack of the same kind fights better together, and a boss beast leads the others.
            var pack = 0;
            var led = false;
            foreach (var m in room.monsters)
            {
                if (!m || m == this || m.Dead) continue;
                if (m.def == def) pack++;
                if (m.def.boss && !def.boss) led = true;
            }
            b *= 1f + 0.1f * Mathf.Min(3, pack);
            if (led) b *= 1.2f;
            return b * (1f + DungeonGame.I.monsterAura + 0.05f * DungeonGame.I.ChestPower);
        }

        // Every kill in its room teaches it: 3, 6, 9 kills give the next star (up to three).
        public void GainXp()
        {
            if (Dead || mlevel >= 3 || ++xp < 3 * (mlevel + 1)) return;
            xp = 0;
            mlevel++;
            var mul = DB.LevelMul(mlevel) / DB.LevelMul(mlevel - 1);
            maxHp *= mul;
            hp = maxHp;
            damage *= mul;
            name = def.name + DB.AttrSuffix(attr) + DB.Stars(mlevel);
            FloatText.Spawn(this, "★ УРОВЕНЬ!", Color.yellow, 0.6f);
            if (mlevel == 3) DungeonGame.I.Achieve("veteran");
            DungeonGame.I.Log($"<color=#ffe14a>«{name}» набрался опыта и стал сильнее!</color>");
        }

        protected override void OnDeath()
        {
            if (summoned) return;
            if (room.monsters[slot] == this) room.monsters[slot] = null;
            if (def.ability == "split")
            {
                Summon(Room.Clamp(Pos + new Vector3(-0.6f, 0.3f)), 0.35f, 0.65f);
                Summon(Room.Clamp(Pos + new Vector3(0.6f, -0.3f)), 0.35f, 0.65f);
                FloatText.Spawn(this, "делится!", new Color(0.5f, 1f, 0.5f), 0.5f);
            }
            DungeonGame.I.OnMonsterKilled(this);
        }
    }
}
