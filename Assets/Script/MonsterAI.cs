using UnityEngine;

// Hunts the adventurer closest to escaping. One monster guards the exit gate,
// the rest cut the target off from its goal or, when they outnumber the adventurers, surround it.
public class MonsterAI : Unit
{
    public enum Kind { Slime, Demon, Cultist, Boss }
    public Kind kind;
    public bool isKey; // while a key monster lives, adventurers can't leave through the exit

    public static MonsterAI AliveKey()
    {
        foreach (var u in All)
            if (u is MonsterAI m && m.isKey && m.hp > 0) return m;
        return null;
    }

    protected override void AddBars()
    {
        if (isKey) AddBar(new Color(1f, 0.85f, 0f), () => hp / maxHp); // gold bar marks the key holder
        else base.AddBars();
    }

    float speed, damage, range, cooldown, hopPhase, attackWidth;
    Color attackColor;
    Bounds? exitGate;

    bool Cleave => kind is Kind.Demon or Kind.Boss; // hits every adventurer in range at once

    protected override void SetStats()
    {
        (hp, speed, damage, range, cooldown) = kind switch
        {
            Kind.Slime => (2f, 2.5f, 0.5f, 1.3f, 1f),  // speed only while hopping, so slow on average
            Kind.Demon => (12f, 0.7f, 2f, 3f, 1.5f),   // fire breath: long reach
            Kind.Boss => (80f, 1f, 12f, 1.8f, 2.5f),   // miniboss: slow, crushing cleave, lots of health
            _ => (1.5f, 3.2f, 1f, 1.3f, 0.6f),         // Cultist: fast knife, little health
        };
        (attackColor, attackWidth) = kind switch
        {
            Kind.Slime => (Color.green, 0.1f),
            Kind.Demon => (new Color(1f, 0.4f, 0f), 0.5f), // wide orange fire
            Kind.Boss => (new Color(0.5f, 0f, 0f), 0.7f),  // thick dark red smash
            _ => (Color.gray, 0.05f),
        };
        hopPhase = Random.value; // so slimes don't hop in sync
        exitGate = Arena.Gate("esc");
    }

    void Update()
    {
        var target = ClosestToEscape();
        var goal = Goal(target);
        var toGoal = goal.HasValue ? goal.Value - transform.position : Vector3.zero;
        var dir = toGoal.sqrMagnitude > 0.01f ? toGoal.normalized : Vector3.zero;
        if (kind == Kind.Slime && (Time.time + hopPhase) % 1f > 0.3f) dir = Vector3.zero; // hop 0.3 s, rest 0.7 s
        var boost = target && target.ToExit < map.size.x * 0.3f ? 1.5f : 1f; // it's about to escape: all-out
        Move(dir, speed * boost);

        if (!target || DistanceTo(target) > range || !Ready(cooldown)) return;
        if (!Cleave) { Hit(target, damage, attackColor, attackWidth); return; }
        foreach (var u in All.ToArray()) // copy: a kill removes the unit from All mid-loop
            if (u is AVAI av && DistanceTo(av) <= range) Hit(av, damage, attackColor, attackWidth);
    }

    Vector3? Goal(AVAI target)
    {
        var guard = Guard();
        if (guard == this)
        {
            // Stand in the gate's mouth, leaning toward the threat.
            var post = exitGate.Value.ClosestPoint(map.center);
            return target ? post + (target.transform.position - post).normalized * 1.5f : post;
        }
        if (!target) return null;

        var t = target.transform.position;
        var ring = range * 0.8f;
        var slot = PackSlot(guard, out var pack);
        if (pack > Count<AVAI>())
        {
            // Outnumbering: spread around the target, the first slot right in front of it.
            var a = Mathf.Atan2(target.ExitDir.y, target.ExitDir.x) + 2f * Mathf.PI * slot / pack;
            return t + new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * ring;
        }

        var toTarget = t - transform.position;
        if (Vector3.Dot(-toTarget, target.ExitDir) < 0) return t + target.ExitDir * 1.2f; // behind it: cut it off
        return t - toTarget.normalized * ring; // in front: close in to attack range
    }

    // The monster nearest the exit gate guards it, as long as there is someone else to hunt.
    MonsterAI Guard()
    {
        if (exitGate is not { } gate) return null;
        MonsterAI best = null;
        var bestDist = float.MaxValue;
        foreach (var u in All)
        {
            if (u is not MonsterAI m || m.hp <= 0) continue;
            var d = Vector2.Distance(gate.ClosestPoint(m.transform.position), m.transform.position);
            if (d < bestDist) { bestDist = d; best = m; }
        }
        return Count<MonsterAI>() >= 2 ? best : null;
    }

    // This monster's place among the hunters (everyone but the guard).
    int PackSlot(MonsterAI guard, out int pack)
    {
        var slot = 0;
        pack = 0;
        foreach (var u in All)
        {
            if (u is not MonsterAI m || m.hp <= 0 || m == guard) continue;
            if (m == this) slot = pack;
            pack++;
        }
        return slot;
    }

    static AVAI ClosestToEscape()
    {
        AVAI best = null;
        foreach (var u in All)
            if (u is AVAI av && av.hp > 0 && (!best || av.ToExit < best.ToExit)) best = av;
        return best;
    }
}
