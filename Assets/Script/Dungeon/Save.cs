using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Dungeon
{
    // Player preferences: master volume, music volume, game speed.
    public static class GameSettings
    {
        public static float Volume
        {
            get => PlayerPrefs.GetFloat("dg_volume", 1f);
            set { PlayerPrefs.SetFloat("dg_volume", value); Apply(); }
        }

        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat("dg_music", 0.5f);
            set { PlayerPrefs.SetFloat("dg_music", value); Apply(); }
        }

        public static int Speed
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("dg_speed", 1), 1, 3);
            set { PlayerPrefs.SetInt("dg_speed", value); Apply(); }
        }

        public static bool TutorialDone
        {
            get => PlayerPrefs.GetInt("dg_tutorial", 0) == 1;
            set => PlayerPrefs.SetInt("dg_tutorial", value ? 1 : 0);
        }

        public static void Apply()
        {
            AudioListener.volume = Volume;
            Sfx.Music(MusicVolume);
            if (DungeonGame.I) DungeonGame.I.ApplyTimeScale();
        }

        // 100% → 75% → … → 0% → 100%
        public static float Next(float v) => v <= 0.01f ? 1f : Mathf.Round((v - 0.25f) * 4f) / 4f;
    }

    // The dungeon between sessions: money, progress, hand, what stands in every room. Parties in flight are not kept.
    public static class SaveSystem
    {
        [Serializable] class CardSave { public int kind, attr, mlevel, xp, charges; public string id; public float hpFrac = 1f; }
        [Serializable] class MonsterSave { public int cell, attr, mlevel, xp; public string id; public float hpFrac; }
        [Serializable] class TrapSave { public string id; public float x, y; public int charges; }
        [Serializable] class RoomSave { public bool locked, hasNext; public int slots; public string effect; public List<int> next = new(); public List<MonsterSave> monsters = new(); public List<string> treasures = new(); public List<TrapSave> traps = new(); }
        [Serializable] class LootSave { public string name; public int value; }
        [Serializable] class PrisonerSave { public string name; public int level, worth = 1; public LootSave gear; }
        [Serializable] class IncubatorSave { public string id; public int attr; public float t; }

        [Serializable]
        class SaveData
        {
            public int money, kills, level, lives, wrath, mode, difficulty, totalKills, wrathPower;
            public float monsterAura, deadline;
            public string managerName;
            public float popularity;
            public int[] resources = new int[3];
            public List<string> unlocked = new();
            public List<CardSave> hand = new();
            public List<LootSave> loot = new();
            public List<PrisonerSave> prisoners = new();
            public List<IncubatorSave> incubator = new();
            public List<RoomSave> rooms = new();
        }

        // Slot 1 keeps the old file name, so a save made before slots existed is still found.
        static string FilePath => Path.Combine(Application.persistentDataPath, Meta.Slot == 0 ? "dungeon_save.json" : $"dungeon_save{Meta.Slot + 1}.json");
        public static bool Exists => File.Exists(FilePath);
        public static void Delete() { if (Exists) File.Delete(FilePath); }

        public static void Save(DungeonGame g)
        {
            var d = new SaveData { money = g.money, kills = g.kills, level = g.level, lives = g.lives, wrath = g.wrath, popularity = g.popularity,
                mode = Meta.Mode, difficulty = Meta.Difficulty, totalKills = g.totalKills, wrathPower = g.wrathPower, monsterAura = g.monsterAura, deadline = g.deadline, managerName = g.managerName };
            for (var i = 0; i < 3; i++) d.resources[i] = g.resources[(Attr)(i + 1)];
            d.unlocked.AddRange(g.unlocked);
            foreach (var c in g.hand)
                d.hand.Add(new CardSave
                {
                    kind = (int)c.kind, attr = (int)c.attr, mlevel = c.mlevel, xp = c.xp, hpFrac = c.hpFrac, charges = c.charges,
                    id = c.kind == CardKind.Monster ? c.monster.id : c.kind == CardKind.Trap ? c.trap.id : c.treasure.id,
                });
            foreach (var l in g.loot) d.loot.Add(new LootSave { name = l.name, value = l.value });
            foreach (var p in g.prisoners) d.prisoners.Add(new PrisonerSave { name = p.name, level = p.level, worth = p.worth, gear = new LootSave { name = p.gear.name, value = p.gear.value } });
            foreach (var s in g.incubator) d.incubator.Add(new IncubatorSave { id = s.def?.id ?? "", attr = (int)s.attr, t = s.t });
            foreach (var r in g.rooms)
            {
                var rs = new RoomSave { locked = r.locked, slots = r.slots.Length, effect = r.effect, hasNext = true, next = new List<int>(r.next) };
                for (var i = 0; i < r.slots.Length; i++)
                {
                    var m = r.monsters[i];
                    if (m && !m.Dead) rs.monsters.Add(new MonsterSave { cell = i, id = m.def.id, attr = (int)m.attr, hpFrac = m.hp / m.maxHp, mlevel = m.mlevel, xp = m.xp });
                    rs.treasures.Add(r.treasures[i]?.id ?? "");
                }
                foreach (var t in r.traps) rs.traps.Add(new TrapSave { id = t.def.id, x = t.pos.x, y = t.pos.y, charges = t.charges });
                d.rooms.Add(rs);
            }
            File.WriteAllText(FilePath, JsonUtility.ToJson(d));
        }

        // Call right after the game has built its fresh state (rooms, starting hand): it is replaced by the save.
        public static bool Load(DungeonGame g)
        {
            if (!Exists) return false;
            SaveData d;
            try { d = JsonUtility.FromJson<SaveData>(File.ReadAllText(FilePath)); }
            catch (Exception e) { Debug.LogWarning($"Save unreadable, starting fresh: {e.Message}"); return false; }
            if (d == null || d.rooms.Count != g.rooms.Count) return false;

            g.money = d.money; g.kills = d.kills; g.level = d.level; g.lives = d.lives; g.wrath = d.wrath; g.popularity = d.popularity;
            Meta.Mode = d.mode; Meta.Difficulty = d.difficulty;
            if (!string.IsNullOrEmpty(d.managerName)) g.managerName = d.managerName;
            g.totalKills = d.totalKills; g.wrathPower = d.wrathPower; g.monsterAura = d.monsterAura;
            g.deadline = d.deadline > 0 ? d.deadline : g.DeadlineFor(d.level);
            for (var i = 0; i < 3; i++) g.resources[(Attr)(i + 1)] = d.resources[i];
            g.unlocked.Clear();
            g.unlocked.UnionWith(d.unlocked);
            g.hand.Clear();
            foreach (var c in d.hand)
            {
                var card = new Card { kind = (CardKind)c.kind, attr = (Attr)c.attr, mlevel = c.mlevel, xp = c.xp, hpFrac = c.hpFrac, charges = c.charges };
                if (card.kind == CardKind.Monster) card.monster = DB.Monster(c.id);
                else if (card.kind == CardKind.Trap) card.trap = DB.Traps.Find(t => t.id == c.id);
                else card.treasure = DB.Treasures.Find(t => t.id == c.id);
                if (card.monster != null || card.trap != null || card.treasure != null) g.hand.Add(card);
            }
            g.loot.Clear();
            foreach (var l in d.loot) g.loot.Add(new Loot { name = l.name, value = l.value });
            g.prisoners.Clear();
            foreach (var p in d.prisoners) g.prisoners.Add(new Prisoner { name = p.name, level = p.level, worth = Mathf.Max(1, p.worth), gear = new Loot { name = p.gear.name, value = p.gear.value } });
            for (var i = 0; i < g.incubator.Length && i < d.incubator.Count; i++)
            {
                var s = d.incubator[i];
                g.incubator[i].def = s.id == "" ? null : DB.Monster(s.id);
                g.incubator[i].attr = (Attr)s.attr;
                g.incubator[i].t = s.t;
            }
            var hasEffects = d.rooms.Exists(x => !string.IsNullOrEmpty(x.effect));
            for (var i = 0; i < g.rooms.Count; i++)
            {
                var r = g.rooms[i];
                var rs = d.rooms[i];
                if (r.locked && !rs.locked) g.BuildRoom(r, true);
                if (hasEffects) r.effect = string.IsNullOrEmpty(rs.effect) ? null : rs.effect; // an old save has none: keep the classic layout
                while (r.slots.Length < rs.slots && r.CanExpand) r.AddSlot();
                foreach (var m in rs.monsters)
                {
                    var def = DB.Monster(m.id);
                    if (def == null || m.cell >= r.slots.Length) continue;
                    var mon = new GameObject("Monster").AddComponent<Monster>();
                    mon.Setup(r, m.cell, def, (Attr)m.attr, m.hpFrac, m.mlevel, m.xp);
                    r.monsters[m.cell] = mon;
                }
                for (var j = 0; j < rs.treasures.Count && j < r.slots.Length; j++)
                    r.treasures[j] = DB.Treasures.Find(t => t.id == rs.treasures[j]);
                foreach (var t in rs.traps)
                {
                    var def = DB.Traps.Find(x => x.id == t.id);
                    if (def != null) r.AddTrap(def, new Vector3(t.x, t.y), t.charges);
                }
                r.RefreshViews();
            }
            g.ApplyWorldChanges(false);
            for (var i = 0; i < g.rooms.Count; i++)   // the corridors as they were dug that night
                if (d.rooms[i].hasNext) g.rooms[i].next = d.rooms[i].next.ToArray();
            g.ui.RebuildTunnels();
            g.RollNextParty();
            g.Log($"Игра загружена: уровень {g.level}, жертв {g.kills}/{g.Goal}");
            g.Notify();
            return true;
        }
    }
}
