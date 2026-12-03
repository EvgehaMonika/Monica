using UnityEngine;

// Adventurer: heads for the exit gate (tag "esc") and leaves the fight there.
// Tactics: swordsman guards the ranged allies, ranged stay behind the front line,
// everyone but the swordsman keeps monsters at a distance while the exit is still far,
// and an archer left alone runs back to the entrance (tag "enter").
public class AVAI : Unit
{
    public enum Kind { Sword, Magic, Bow, Spear }
    public Kind kind;

    const float BlastRadius = 1.5f;
    const float MaxMana = 10f, ManaCost = 4f, ManaRegen = 1f; // mage: 2 blasts in a row, then one per 4 s

    float speed, damage, range, cooldown, keepDistance, attackWidth;
    float mana = MaxMana;
    Color attackColor;
    Bounds exit, entrance;

    bool Fleeing => kind == Kind.Bow && Count<AVAI>() == 1;

    // Where it's heading: back to the entrance (lone archer), to the key monster while the exit is locked, or the exit.
    Vector3 GoalPoint => Fleeing ? entrance.ClosestPoint(transform.position)
        : MonsterAI.AliveKey() is { } key ? key.transform.position
        : exit.ClosestPoint(transform.position);

    public float ToExit => Vector2.Distance(GoalPoint, transform.position);
    public Vector3 ExitDir
    {
        get
        {
            var d = GoalPoint - transform.position;
            d.z = 0;
            return d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.zero;
        }
    }
    bool Ranged => kind is Kind.Bow or Kind.Magic;

    protected override void SetStats()
    {
        // keepDistance: how close a monster may come before this class backs off (only while far from the exit)
        (hp, speed, damage, range, cooldown, keepDistance) = kind switch
        {
            Kind.Sword => (14f, 1.5f, 2f, 1.5f, 0.7f, 0f),    // tank, backs off only when badly hurt
            Kind.Magic => (6f, 1.4f, 1.5f, 4f, 1.5f, 3f),     // blast hits every monster around the target, costs mana
            Kind.Bow => (5f, 2.2f, 0.6f, 5f, 0.8f, 3.5f),     // fast and far-reaching, but weak hits and fragile
            _ => (10f, 1.6f, 1.5f, 2.3f, 0.8f, 1.5f),         // Spear: holds monsters at spear length
        };
        (attackColor, attackWidth) = kind switch
        {
            Kind.Sword => (Color.white, 0.2f),
            Kind.Magic => (new Color(0.6f, 0.3f, 1f), 0.15f), // purple bolts to every monster in the blast
            Kind.Bow => (Color.yellow, 0.05f),
            _ => (new Color(0.6f, 0.4f, 0.2f), 0.1f),
        };

        // No gates in the scene: use the far wall as exit and the near wall as entrance.
        var leftWall = new Bounds(new Vector3(map.min.x, map.center.y), new Vector3(0.2f, map.size.y));
        var rightWall = new Bounds(new Vector3(map.max.x, map.center.y), new Vector3(0.2f, map.size.y));
        var startsRight = transform.position.x > map.center.x;
        exit = Arena.Gate("esc") ?? (startsRight ? leftWall : rightWall);
        entrance = Arena.Gate("enter") ?? (startsRight ? rightWall : leftWall);
    }

    protected override void AddBars()
    {
        base.AddBars();
        if (kind == Kind.Magic) AddBar(new Color(0.2f, 0.5f, 1f), () => mana / MaxMana);
    }

    void Update()
    {
        if (kind == Kind.Magic) mana = Mathf.Min(MaxMana, mana + ManaRegen * Time.deltaTime);
        Move(Direction(), speed * SlowFactor());

        var gate = Fleeing ? entrance : exit;
        var open = Fleeing || !MonsterAI.AliveKey();
        if (open && Vector2.Distance(gate.ClosestPoint(transform.position), transform.position) < half.x + 0.1f)
        {
            Debug.Log($"{name} escaped");
            Destroy(gameObject); // out of the fight: monsters stop seeing it
            return;
        }

        var target = PickTarget();
        if (target && (kind != Kind.Magic || mana >= ManaCost) && Ready(cooldown)) Attack(target);
    }

    Vector3 Direction()
    {
        var monster = Nearest<MonsterAI>(out var dist);
        if (!monster || ToExit < map.size.x * 0.3f) return ExitDir; // exit is close: just break through

        if (kind == Kind.Sword)
        {
            if (hp < maxHp * 0.5f && dist < 2f) return Away(monster);
            var threat = ThreatToRangedAlly();
            return threat ? (threat.transform.position - transform.position).normalized : ExitDir;
        }

        if (dist < keepDistance) return Away(monster);
        if (Ranged && FrontLine() is { } front && ToExit < front.ToExit + 1f) return Vector3.zero; // wait behind the front line
        return ExitDir;
    }

    Vector3 Away(Unit monster)
    {
        var dir = (transform.position - monster.transform.position).normalized + ExitDir * 0.5f;
        return dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.up; // monster dead ahead: sidestep
    }

    // A monster that got close to an archer or mage.
    static MonsterAI ThreatToRangedAlly()
    {
        foreach (var a in All)
            if (a is AVAI ally && ally.Ranged)
                foreach (var m in All)
                    if (m is MonsterAI monster && monster.hp > 0 && Vector2.Distance(monster.transform.position, ally.transform.position) < 2f)
                        return monster;
        return null;
    }

    // The melee ally furthest ahead.
    static AVAI FrontLine()
    {
        AVAI best = null;
        foreach (var u in All)
            if (u is AVAI a && !a.Ranged && (!best || a.ToExit < best.ToExit)) best = a;
        return best;
    }

    MonsterAI PickTarget()
    {
        MonsterAI best = null;
        var bestScore = float.MinValue;
        foreach (var u in All)
        {
            if (u is not MonsterAI m || m.hp <= 0 || DistanceTo(m) > range) continue;
            var score = kind switch
            {
                Kind.Bow => -m.hp,        // finish off the weakest
                Kind.Magic => Crowd(m),   // blast where monsters are packed
                _ => -DistanceTo(m),      // melee: whoever is closest
            } + (m.isKey ? 1000f : 0f);   // the key monster first, whenever it's in reach
            if (score > bestScore) { bestScore = score; best = m; }
        }
        return best;
    }

    static int Crowd(Unit center)
    {
        var n = 0;
        foreach (var u in All)
            if (u is MonsterAI && Vector2.Distance(u.transform.position, center.transform.position) <= BlastRadius) n++;
        return n;
    }

    // Each monster close by slows the adventurer by 25%, down to 30% of its speed.
    float SlowFactor()
    {
        var n = 0;
        foreach (var u in All)
            if (u is MonsterAI && DistanceTo(u) < 1.5f) n++;
        return Mathf.Max(0.3f, 1f - 0.25f * n);
    }

    void Attack(MonsterAI target)
    {
        if (kind != Kind.Magic) { Hit(target, damage, attackColor, attackWidth); return; }
        mana -= ManaCost;
        foreach (var u in All.ToArray()) // copy: a kill removes the unit from All mid-loop
            if (u is MonsterAI m && Vector2.Distance(m.transform.position, target.transform.position) <= BlastRadius)
                Hit(m, damage, attackColor, attackWidth);
    }
}
