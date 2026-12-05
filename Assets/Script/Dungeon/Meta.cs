using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dungeon
{
    // Everything that outlives one game: mode and difficulty, souls and research, achievements, best scores, save slot.
    public static class Meta
    {
        // ---------- mode and difficulty (chosen in the menu before a new game) ----------

        public static readonly string[] ModeNames = { "Классика", "Забег" };
        public static readonly string[] DifficultyNames = { "Лёгкая", "Обычная", "Тяжёлая" };

        public static int Mode { get => PlayerPrefs.GetInt("dg_mode", 0); set => PlayerPrefs.SetInt("dg_mode", value); }
        public static int Difficulty { get => PlayerPrefs.GetInt("dg_diff", 1); set => PlayerPrefs.SetInt("dg_diff", value); }
        public static int Slot { get => PlayerPrefs.GetInt("dg_slot", 0); set => PlayerPrefs.SetInt("dg_slot", value); }

        public static bool Run => Mode == 1;

        // Mode, difficulty and achievements show up in the menu only once a first game has ended.
        public static bool Played { get => PlayerPrefs.GetInt("dg_played", 0) == 1 || PlayerPrefs.GetString("dg_scores", "") != ""; set => PlayerPrefs.SetInt("dg_played", value ? 1 : 0); }
        public static string LastName { get => PlayerPrefs.GetString("dg_name", ""); set => PlayerPrefs.SetString("dg_name", value); }
        public static float EnemyMul => Difficulty switch { 0 => 0.8f, 2 => 1.3f, _ => 1f };
        public static int StartMoney => (Difficulty switch { 0 => 300, 2 => 150, _ => 200 }) + 50 * Level("gold");

        // ---------- souls and research ----------

        public static int Souls { get => PlayerPrefs.GetInt("dg_souls", 0); set => PlayerPrefs.SetInt("dg_souls", value); }

        public class Research
        {
            public string id, name, desc;
            public int cost, max;
        }

        public static readonly List<Research> Researches = new()
        {
            new() { id = "gold", name = "Казна", desc = "+50 монет в начале игры", cost = 10, max = 3 },
            new() { id = "traps", name = "Заточка", desc = "урон ловушек +15%", cost = 12, max = 3 },
            new() { id = "flesh", name = "Крепкая плоть", desc = "здоровье монстров +10%", cost = 12, max = 3 },
            new() { id = "grow", name = "Питательная слизь", desc = "инкубатор растит на 15% быстрее", cost = 10, max = 3 },
            new() { id = "prison", name = "Цепи", desc = "+1 место в темнице", cost = 15, max = 2 },
        };

        public static int Level(string id) => PlayerPrefs.GetInt("dg_r_" + id, 0);
        public static int Cost(Research r) => r.cost * (Level(r.id) + 1);

        public static bool Buy(Research r)
        {
            var lvl = Level(r.id);
            if (lvl >= r.max || Souls < Cost(r)) return false;
            Souls -= Cost(r);
            PlayerPrefs.SetInt("dg_r_" + r.id, lvl + 1);
            PlayerPrefs.Save();
            return true;
        }

        // ---------- achievements ----------

        public static readonly (string id, string name, string desc)[] Achievements =
        {
            ("blood", "Первая кровь", "принести в жертву первого авантюриста"),
            ("jailer", "Тюремщик", "заполнить темницу"),
            ("prince", "Королевская кровь", "поймать или убить принца"),
            ("rich", "Счастливый случай", "встретить богача"),
            ("hero", "Гроза героев", "убить героя"),
            ("boss_party", "Укротитель", "убить предводителя особого отряда"),
            ("level5", "Матёрый менеджер", "дойти до 5-го уровня"),
            ("level10", "Легенда подземелья", "дойти до 10-го уровня"),
            ("builder", "Архитектор", "пристроить комнату"),
            ("miser", "Скряга", "накопить 1000 монет"),
            ("veteran", "Ветеран", "вырастить монстра с тремя звёздами"),
            ("trapper", "Ловчий", "20 срабатываний ловушек за уровень"),
        };

        public static bool Has(string id) => PlayerPrefs.GetInt("dg_a_" + id, 0) == 1;

        // True the first time: the caller shows it.
        public static bool Unlock(string id)
        {
            if (Has(id)) return false;
            PlayerPrefs.SetInt("dg_a_" + id, 1);
            PlayerPrefs.Save();
            return true;
        }

        public static string AchievementName(string id) => Array.Find(Achievements, a => a.id == id).name;

        // ---------- best games ----------

        public static List<string> Scores
        {
            get
            {
                var s = PlayerPrefs.GetString("dg_scores", "");
                return s == "" ? new List<string>() : new List<string>(s.Split('|'));
            }
        }

        // Each entry is "score;level;mode;difficulty;name", best first, five kept.
        public static void AddScore(int score, int level, string name)
        {
            var list = Scores;
            list.Add($"{score};{level};{Mode};{Difficulty};{name.Replace(";", "").Replace("|", "")}");
            list.Sort((a, b) => int.Parse(b.Split(';')[0]).CompareTo(int.Parse(a.Split(';')[0])));
            if (list.Count > 5) list.RemoveRange(5, list.Count - 5);
            PlayerPrefs.SetString("dg_scores", string.Join("|", list));
            PlayerPrefs.Save();
        }

        public static string ScoreLine(string entry)
        {
            var p = entry.Split(';');
            return (p.Length > 4 ? $"{p[4]} — " : "") + $"{p[0]} очк. · ур. {p[1]} · {ModeNames[int.Parse(p[2])]} · {DifficultyNames[int.Parse(p[3])]}";
        }
    }
}
