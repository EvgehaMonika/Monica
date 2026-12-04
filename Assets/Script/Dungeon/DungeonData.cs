using System.Collections.Generic;
using UnityEngine;

namespace Dungeon
{
    // What a party came for: it picks its way through the dungeon by it.
    public enum Goal { Greed, Glory, Careful, Scout, Raid }

    public enum RoomType { Entrance, Monster, Treasure, Boss, Vault } // Boss: the guarded antechamber; Vault: the manager's office
    public enum CardKind { Monster, Trap, Treasure }
    public enum Attr { None, Fire, Stone, Troll }
    public enum Role { Tank, Melee, Archer, Mage, Healer, Rogue, Leader }

    public class MonsterDef
    {
        public string id, name, folder;
        public int cost;
        public float grow;                     // seconds in the incubator
        public float hp, armor, damage, speed, range, cooldown, scale = 2f;
        public bool ranged, boss, starter, hireOnly;
        public string ability;                 // split, petrify, clone
        public Color shot = Color.white;
        public float Power => hp * 0.1f + damage / cooldown * 2f + armor;
    }

    public class TrapDef
    {
        public string id, name;
        public int cost, charges = 3;          // charges: how many times it goes off before it breaks
        public float damage, fear, slow;       // slow: seconds at half speed, and ranged monsters hit them harder
        public float burn;                     // seconds on fire, 5 damage a second
        public bool turn, capture;             // turn: the victim runs back; capture: the net drags it to the prison
        public string desc;
        public Color color;
    }

    public class TreasureDef
    {
        public string id, name;
        public int cost;
        public float interest;
        public Color color;
    }

    public class AdvClass
    {
        public string name;
        public Role role;
        public string[] folders;               // sprite sets, weakest first: stronger parties get later ones
        public float hp, mana, speed, strength, defense, courage, range, cooldown;
        public bool ranged;
        public int minLevel = 1;
        public string[] gear;
        public Color shot = Color.white;
        public Color tint = Color.white;
        public int gearMin, gearMax;           // fixed price range of the gear; 0 = priced by level
        public bool rabble, rich, hero, trapBlind, cleanse, thief; // cleanse: sprung traps crumble; thief: fast, slips past traps
        public Attr weak;                      // monsters with this attribute hit them twice as hard
        public string arrival;                 // logged when one walks in
    }

    public class Card
    {
        public CardKind kind;
        public MonsterDef monster;
        public Attr attr;
        public TrapDef trap;
        public TreasureDef treasure;
        public float hpFrac = 1f;              // a monster taken back from a room keeps its wounds
        public int mlevel, xp;                 // a veteran monster keeps its stars in the hand
        public int charges;                    // a trap taken back keeps its wear; 0 means new

        public string Title => kind switch
        {
            CardKind.Monster => monster.name + DB.AttrSuffix(attr) + DB.Stars(mlevel),
            CardKind.Trap => charges > 0 && charges < trap.charges ? $"{trap.name} ({charges}/{trap.charges})" : trap.name,
            _ => treasure.name,
        };

        public string Details => kind switch
        {
            CardKind.Monster => $"HP {monster.hp * (attr == Attr.Troll ? 1.5f : 1f) * hpFrac * DB.LevelMul(mlevel):0}  Брн {monster.armor + (attr == Attr.Stone ? 5 : 0):0}\nУрон {monster.damage * (attr == Attr.Fire ? 1.5f : 1f) * DB.LevelMul(mlevel):0}{(monster.ranged ? " (дальн.)" : "")}",
            CardKind.Trap => $"Ловушка\nУрон {trap.damage:0}  Страх {trap.fear:0}",
            _ => $"Сокровище\nИнтерес +{treasure.interest:0.#}",
        };

        public Color Color => kind switch
        {
            CardKind.Monster => new Color(0.45f, 0.12f, 0.12f),
            CardKind.Trap => new Color(0.3f, 0.12f, 0.42f),
            _ => new Color(0.5f, 0.38f, 0.05f),
        };
    }

    public class Loot
    {
        public string name;
        public int value;
    }

    // What one adventurer saw in a room; escaped adventurers turn these into rumors.
    public class RoomSeen
    {
        public List<PlacedTrap> traps;
        public string monsterSig;
        public int monsterCount, treasureCount;
        public float monsterPower, treasureValue;

        public static RoomSeen Of(Room r)
        {
            var s = new RoomSeen { traps = new List<PlacedTrap>(r.traps), monsterSig = r.MonsterSignature() };
            foreach (var m in r.monsters)
                if (m && !m.Dead) { s.monsterCount++; s.monsterPower += m.def.Power; }
            foreach (var t in r.treasures)
                if (t != null) { s.treasureCount++; s.treasureValue += t.interest; }
            return s;
        }

        public int TrapCount => traps.Count;
    }

    public static class DB
    {
        public static readonly List<MonsterDef> Monsters = new()
        {
            new() { id = "slime", name = "Зелёная слизь", folder = "Green_Slime", ability = "split", cost = 15, grow = 6, hp = 30, armor = 0, damage = 4, speed = 1.2f, range = 1.1f, cooldown = 1f, scale = 1.6f, starter = true, shot = Color.green },
            new() { id = "skel_w", name = "Скелет-воин", folder = "Skeleton_Warrior", cost = 30, grow = 10, hp = 60, armor = 3, damage = 8, speed = 1.4f, range = 1.3f, cooldown = 1.1f, starter = true },
            new() { id = "skel_a", name = "Скелет-лучник", folder = "Skeleton_Archer", cost = 35, grow = 10, hp = 40, armor = 1, damage = 7, speed = 1.3f, range = 6f, cooldown = 1.6f, ranged = true, starter = true, shot = new Color(0.9f, 0.9f, 0.8f) },
            new() { id = "red_slime", name = "Огненная слизь", folder = "Red_Slime", ability = "split", cost = 40, grow = 12, hp = 55, armor = 1, damage = 10, speed = 1.3f, range = 1.1f, cooldown = 1f, scale = 1.7f, shot = new Color(1f, 0.4f, 0.1f) },
            new() { id = "skel_s", name = "Скелет-копейщик", folder = "Skeleton_Spearman", cost = 50, grow = 14, hp = 80, armor = 5, damage = 10, speed = 1.4f, range = 1.9f, cooldown = 1.1f },
            new() { id = "gorgon", name = "Горгона", folder = "Gorgon_1", ability = "petrify", cost = 90, grow = 20, hp = 140, armor = 4, damage = 16, speed = 1.5f, range = 1.6f, cooldown = 1.2f },
            new() { id = "kitsune", name = "Кицунэ", folder = "Kitsune", ability = "clone", cost = 110, grow = 22, hp = 90, armor = 2, damage = 18, speed = 1.8f, range = 5f, cooldown = 1.4f, ranged = true, shot = new Color(1f, 0.3f, 0.8f) },
            new() { id = "karasu", name = "Карасу-тэнгу", folder = "Karasu_tengu", cost = 120, grow = 24, hp = 150, armor = 6, damage = 20, speed = 2.2f, range = 1.5f, cooldown = 1f },
            new() { id = "yamabushi", name = "Ямабуси-тэнгу", folder = "Yamabushi_tengu", cost = 140, grow = 26, hp = 190, armor = 8, damage = 22, speed = 1.6f, range = 1.6f, cooldown = 1.1f },
            new() { id = "minotaur", name = "Минотавр (мини-босс)", folder = "Minotaur_1", cost = 400, hp = 450, armor = 10, damage = 35, speed = 1.3f, range = 1.9f, cooldown = 1.5f, scale = 2.6f, boss = true, hireOnly = true },
            new() { id = "minotaur_king", name = "Король минотавров (босс)", folder = "Minotaur_3", cost = 900, hp = 1100, armor = 16, damage = 60, speed = 1.2f, range = 2.1f, cooldown = 1.8f, scale = 3f, boss = true, hireOnly = true },
        };

        public static readonly List<TrapDef> Traps = new()
        {
            new() { id = "spikes", name = "Шипы", cost = 20, charges = 5, damage = 18, fear = 4, color = new Color(0.75f, 0.75f, 0.8f), desc = "простые и дешёвые" },
            new() { id = "spikes2", name = "Шипы II", cost = 55, charges = 4, damage = 38, fear = 8, color = new Color(0.9f, 0.35f, 0.3f), desc = "вдвое больнее" },
            new() { id = "gas", name = "Ядовитый газ", cost = 35, damage = 12, fear = 15, slow = 5, color = new Color(0.4f, 0.9f, 0.3f), desc = "замедляет на 5 с; лучники бьют сильнее" },
            new() { id = "fire", name = "Огненная руна", cost = 50, damage = 25, fear = 8, burn = 4, color = new Color(1f, 0.45f, 0.1f), desc = "поджигает: ещё 4 с урона" },
            new() { id = "terror", name = "Руна ужаса", cost = 40, damage = 0, fear = 45, color = new Color(0.6f, 0.2f, 0.9f), desc = "только страх, зато какой" },
            new() { id = "turn", name = "Руна разворота", cost = 70, charges = 2, damage = 0, fear = 10, turn = true, color = new Color(0.3f, 0.7f, 1f), desc = "жертва сразу бежит назад (не герой)" },
            new() { id = "net", name = "Ловчая сеть", cost = 60, charges = 2, damage = 4, fear = 5, capture = true, color = new Color(0.66f, 0.48f, 0.26f), desc = "ловит раненого (HP < 60%) или оборванца в темницу" },
        };

        public static readonly List<TreasureDef> Treasures = new()
        {
            new() { id = "copper", name = "Сундук с медью", cost = 25, interest = 1f, color = new Color(0.8f, 0.5f, 0.2f) },
            new() { id = "goblet", name = "Серебряный кубок", cost = 60, interest = 2.5f, color = new Color(0.85f, 0.88f, 0.95f) },
            new() { id = "idol", name = "Золотой идол", cost = 120, interest = 5f, color = new Color(1f, 0.85f, 0.1f) },
        };

        public static readonly List<AdvClass> Classes = new()
        {
            new() { name = "Рыцарь", weak = Attr.Fire, role = Role.Tank, folders = new[] { "Knight_1", "Knight_2", "Knight_3" }, hp = 110, speed = 1.6f, strength = 9, defense = 6, courage = 70, range = 1.3f, cooldown = 1.1f, gear = new[] { "Ржавый меч", "Стальной меч", "Рыцарский доспех", "Зачарованный щит" } },
            new() { name = "Самурай", weak = Attr.Stone, role = Role.Melee, folders = new[] { "Samurai" }, hp = 80, speed = 2f, strength = 13, defense = 3, courage = 60, range = 1.3f, cooldown = 0.9f, gear = new[] { "Катана", "Лакированный доспех", "Меч мастера" } },
            new() { name = "Лучник", weak = Attr.Troll, role = Role.Archer, folders = new[] { "Samurai_Archer" }, hp = 55, speed = 1.9f, strength = 8, defense = 1, courage = 45, range = 6.5f, cooldown = 1.3f, ranged = true, gear = new[] { "Короткий лук", "Длинный лук", "Эльфийский колчан" }, shot = Color.yellow },
            new() { name = "Маг", weak = Attr.Stone, role = Role.Mage, folders = new[] { "Fire Wizard", "Lightning Mage" }, hp = 45, mana = 60, speed = 1.7f, strength = 15, defense = 1, courage = 50, range = 5.5f, cooldown = 1.6f, ranged = true, gear = new[] { "Посох ученика", "Огненный посох", "Гримуар молний" }, shot = new Color(1f, 0.5f, 0.1f) },
            new() { name = "Целитель", weak = Attr.Fire, role = Role.Healer, folders = new[] { "Wanderer Magican" }, hp = 50, mana = 80, speed = 1.7f, strength = 5, defense = 1, courage = 50, range = 5f, cooldown = 1.5f, ranged = true, gear = new[] { "Священный символ", "Посох жизни" }, shot = new Color(0.4f, 0.6f, 1f) },
            new() { name = "Ниндзя", weak = Attr.Troll, role = Role.Rogue, folders = new[] { "Ninja_Peasant", "Kunoichi", "Ninja_Monk" }, hp = 60, speed = 2.6f, strength = 10, defense = 2, courage = 55, range = 1.2f, cooldown = 0.7f, gear = new[] { "Кинжал", "Набор отмычек", "Теневой плащ" } },
            new() { name = "Командир", role = Role.Leader, folders = new[] { "Samurai_Commander" }, hp = 120, speed = 1.8f, strength = 12, defense = 7, courage = 90, range = 1.4f, cooldown = 1f, minLevel = 3, gear = new[] { "Боевое знамя", "Доспех командира" } },
        };

        // Who comes while nobody has heard of the dungeon: weak, cowardly, carrying junk.
        public static readonly List<AdvClass> Rabble = new()
        {
            new() { name = "Бродяга", role = Role.Melee, folders = new[] { "Ninja_Peasant" }, hp = 35, speed = 1.7f, strength = 4, defense = 0, courage = 30, range = 1.2f, cooldown = 1.1f, rabble = true, gear = new[] { "Палка", "Ржавый нож" }, gearMin = 2, gearMax = 6, tint = new Color(0.78f, 0.72f, 0.62f) },
            new() { name = "Нищий", role = Role.Melee, folders = new[] { "Ninja_Monk" }, hp = 30, speed = 1.5f, strength = 3, defense = 0, courage = 25, range = 1.2f, cooldown = 1.2f, rabble = true, gear = new[] { "Дырявый мешок", "Деревянная ложка", "Рваные обмотки" }, gearMin = 1, gearMax = 4, tint = new Color(0.62f, 0.56f, 0.5f) },
            new() { name = "Лошок-новичок", role = Role.Tank, folders = new[] { "Knight_1" }, hp = 50, speed = 1.5f, strength = 5, defense = 1, courage = 40, range = 1.3f, cooldown = 1.2f, rabble = true, gear = new[] { "Тупой меч", "Помятый шлем", "Картонный щит" }, gearMin = 4, gearMax = 10, tint = new Color(0.82f, 0.8f, 0.72f) },
            new() { name = "Деревенский стрелок", role = Role.Archer, folders = new[] { "Samurai_Archer" }, hp = 30, speed = 1.7f, strength = 3, defense = 0, courage = 30, range = 5.5f, cooldown = 1.5f, ranged = true, rabble = true, gear = new[] { "Самодельный лук", "Кривые стрелы" }, gearMin = 3, gearMax = 7, tint = new Color(0.75f, 0.7f, 0.6f), shot = new Color(0.8f, 0.7f, 0.5f) },
        };

        // Extremely rare guest: weak and timid, but his gold sells for a fortune.
        public static readonly AdvClass Rich = new()
        {
            name = "Богач", role = Role.Melee, folders = new[] { "Samurai_Commander" }, hp = 70, speed = 1.4f, strength = 4, defense = 2, courage = 20, range = 1.3f, cooldown = 1.3f,
            rich = true, gear = new[] { "Огромный мешок золота" }, gearMin = 800, gearMax = 2000, tint = new Color(1f, 0.85f, 0.3f),
            arrival = "Невероятно! В подземелье зашёл {0} с огромным мешком золота!",
        };

        // Rare (0.5%): worth a royal ransom in loot.
        public static readonly AdvClass Prince = new()
        {
            name = "Заблудший принц", role = Role.Melee, folders = new[] { "Samurai" }, hp = 60, speed = 1.6f, strength = 6, defense = 3, courage = 35, range = 1.3f, cooldown = 1.1f,
            rich = true, gear = new[] { "Королевская печать", "Корона наследника" }, gearMin = 250, gearMax = 500, tint = new Color(0.8f, 0.75f, 1f),
            arrival = "{0} забрёл в подземелье! Его вещи стоят целое состояние.",
        };

        // A named hero leads the party every third level; each has one weakness to exploit.
        public static readonly List<AdvClass> Heroes = new()
        {
            new() { name = "Сэр Бальдр Неустрашимый", role = Role.Tank, folders = new[] { "Knight_3" }, hp = 420, speed = 1.6f, strength = 22, defense = 10, courage = 250, range = 1.4f, cooldown = 1f,
                hero = true, weak = Attr.Fire, trapBlind = true, gear = new[] { "Меч героя" }, gearMin = 250, gearMax = 400, tint = new Color(1f, 0.95f, 0.8f),
                arrival = "ГЕРОЙ {0} идёт за головой менеджера! Слабость: огонь, не замечает ловушек." },
            new() { name = "Архимаг Зорон", role = Role.Mage, folders = new[] { "Lightning Mage" }, hp = 230, mana = 200, speed = 1.7f, strength = 30, defense = 3, courage = 250, range = 6f, cooldown = 1.4f, ranged = true,
                hero = true, weak = Attr.Stone, gear = new[] { "Посох архимага" }, gearMin = 300, gearMax = 450, tint = new Color(0.85f, 0.9f, 1f), shot = new Color(0.5f, 0.7f, 1f),
                arrival = "ГЕРОЙ {0} идёт за головой менеджера! Слабость: камень." },
            new() { name = "Тень Кагэ", role = Role.Rogue, folders = new[] { "Kunoichi" }, hp = 260, speed = 3f, strength = 20, defense = 4, courage = 250, range = 1.2f, cooldown = 0.6f,
                hero = true, weak = Attr.Troll, gear = new[] { "Клинок тени" }, gearMin = 250, gearMax = 400, tint = new Color(0.8f, 0.8f, 0.95f),
                arrival = "ГЕРОЙ {0} идёт за головой менеджера! Слабость: кровь тролля." },
        };

        // Every fifth level a special party is led by one of these.
        public static readonly List<AdvClass> BossLeaders = new()
        {
            new() { name = "Паладин Ульрих Светлый", role = Role.Tank, folders = new[] { "Knight_2" }, hp = 560, speed = 1.4f, strength = 24, defense = 12, courage = 300, range = 1.4f, cooldown = 1.1f,
                hero = true, cleanse = true, weak = Attr.Stone, gear = new[] { "Святой щит" }, gearMin = 350, gearMax = 500, tint = new Color(1f, 1f, 0.8f),
                arrival = "ОСОБЫЙ ОТРЯД! {0} несёт святой свет: ловушки под его ногами рассыпаются в прах." },
            new() { name = "Лис, король воров", role = Role.Rogue, folders = new[] { "Ninja_Peasant" }, hp = 240, speed = 3.2f, strength = 16, defense = 4, courage = 300, range = 1.2f, cooldown = 0.6f,
                hero = true, thief = true, weak = Attr.Fire, gear = new[] { "Отмычки короля воров" }, gearMin = 300, gearMax = 450, tint = new Color(1f, 0.85f, 0.7f),
                arrival = "ОСОБЫЙ ОТРЯД! {0} пришёл за сокровищами: быстрый и почти не попадает в ловушки." },
        };

        public static float LevelMul(int mlevel) => 1f + 0.25f * mlevel;
        public static string Stars(int mlevel) => mlevel > 0 ? " " + new string('★', mlevel) : "";

        // Which classes a monster of this attribute hits twice as hard.
        public static string AbilityText(string ability) => ability switch
        {
            "split" => "при смерти делится на две малые",
            "petrify" => "взглядом обращает врага в камень",
            "clone" => "в бою создаёт иллюзию-двойника",
            _ => "",
        };

        public static string StrongVs(Attr a)
        {
            if (a == Attr.None) return "";
            var names = new List<string>();
            foreach (var c in Classes) if (c.weak == a) names.Add(c.name);
            return "сильнее против: " + string.Join(", ", names);
        }


        public static readonly string[] Names = { "Ганс", "Лира", "Борис", "Эльза", "Торин", "Мира", "Олаф", "Вера", "Рольф", "Ника", "Ульрих", "Астрид", "Игорь", "Сая", "Кэндзи", "Юки", "Фрея", "Густав", "Мэй", "Дарий",
            "Альрик", "Бруно", "Вальтер", "Гретта", "Дагмар", "Ефим", "Жозеф", "Злата", "Ивар", "Кира", "Леопольд", "Марта", "Нильс", "Октавия", "Пётр", "Рагнар",
            "Сигрид", "Тибальт", "Ульма", "Фабиан", "Хельга", "Цезарь", "Эдмунд", "Ядвига", "Арвид", "Беата", "Венцель", "Гудрун", "Дитрих", "Ирма", "Каспар", "Лотта",
            "Матиас", "Нора", "Орм", "Пелагея", "Руперт", "Сельма", "Тарквин", "Улла", "Фриц", "Хьярти", "Эйнар", "Ярослава", "Аким", "Богдана", "Всеслав", "Горислава",
            "Добрыня", "Евпраксия", "Ждан", "Забава", "Изяслав", "Любава", "Мирон", "Неждана", "Остромир", "Радмила", "Светозар", "Тихомир", "Хотен", "Чеслава",
            "Акира", "Хана", "Рэн", "Сора", "Такэси", "Аюми", "Дзиро", "Нацуми", "Бьорн", "Ингрид", "Квентин", "Изольда", "Персиваль", "Гвиневра", "Ланселот", "Моргана",
            "Ивона", "Казимир", "Эвелина", "Себастьян", "Агата", "Корнелий", "Розалинда", "Варфоломей", "Мелисента", "Аврелий", "Клотильда", "Бартоломью", "Офелия", "Гедеон" };

        public static MonsterDef Monster(string id) => Monsters.Find(m => m.id == id);

        public static string AttrName(Attr a) => a switch
        {
            Attr.Fire => "Огненная эссенция",
            Attr.Stone => "Каменная кожа",
            Attr.Troll => "Кровь тролля",
            _ => "без атрибута",
        };

        public static string AttrEffect(Attr a) => a switch
        {
            Attr.Fire => "урон x1.5",
            Attr.Stone => "броня +5",
            Attr.Troll => "HP x1.5",
            _ => "",
        };

        public static string AttrSuffix(Attr a) => a switch
        {
            Attr.Fire => " (огонь)",
            Attr.Stone => " (камень)",
            Attr.Troll => " (тролль)",
            _ => "",
        };
    }
}
