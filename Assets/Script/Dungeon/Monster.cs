using UnityEngine;

namespace Dungeon
{
    // Waits on its cell; when adventurers are in its room it attacks the nearest one, then goes back.
    public class Monster : Fighter
    {
        [System.NonSerialized] public MonsterDef def;
        public Attr attr;
        public int slot, mlevel, xp;
        Vector3 home;

        public override bool IsMonster => true;

        public void Setup(Room r, int cell, MonsterDef d, Attr a, float hpFrac, int lvl = 0, int exp = 0)
        {
            mlevel = lvl;
            xp = exp;
            room = r;
            slot = cell;
            def = d;
            attr = a;
            name = d.name + DB.AttrSuffix(a) + DB.Stars(lvl);
            maxHp = d.hp * (a == Attr.Troll ? 1.5f : 1f) * DB.LevelMul(lvl);
            hp = maxHp * hpFrac;
            armor = d.armor + (a == Attr.Stone ? 5f : 0f);
            damage = d.damage * (a == Attr.Fire ? 1.5f : 1f) * DB.LevelMul(lvl);
            speed = d.speed;
            range = d.range;
            cooldown = d.cooldown;
            ranged = d.ranged;
            transform.SetParent(r.arena, false);
            home = r.slots[cell];
            transform.localPosition = home;
            var tint = a switch
            {
                Attr.Fire => new Color(1f, 0.75f, 0.6f),
                Attr.Stone => new Color(0.75f, 0.78f, 0.9f),
                Attr.Troll => new Color(0.75f, 1f, 0.75f),
                _ => Color.white,
            };
            Build(d.folder, d.scale, tint);
            body.flipX = true; // face the door the adventurers come through
        }

        void Update()
        {
            if (Dead) return;
            var target = Nearest<Adventurer>();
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

        // Combos: an attribute against the class weak to it, ranged shots against the slowed (gas).
        float Bonus(Adventurer a)
        {
            var b = 1f;
            if (attr != Attr.None && attr == a.cls.weak) { b *= 2f; FloatText.Spawn(a, "СЛАБОСТЬ!", new Color(1f, 0.6f, 0.1f), 0.5f); }
            if (ranged && a.Slowed) b *= 1.5f;
            return b;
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
            DungeonGame.I.Log($"<color=#ffe14a>«{name}» набрался опыта и стал сильнее!</color>");
        }

        protected override void OnDeath()
        {
            if (room.monsters[slot] == this) room.monsters[slot] = null;
            DungeonGame.I.OnMonsterKilled(this);
        }
    }
}
