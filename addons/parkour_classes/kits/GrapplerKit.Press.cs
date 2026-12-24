using Godot;

namespace ParkourClasses;

// The guard button with someone in hand leans on them: against a wall, over a drop, as a shield from behind. Lift with it shakes them.
public partial class GrapplerKit
{
    private float _gut, _gutIn;         // until the next punch to the body, and until this one lands

    private void Lean(bool high)
    {
        bool torso = !high && Hold.Part == BodyPart.Torso, on = torso && Held("grap_guard_pin");
        (Hold.Pinning, Hold.Shielding) = (on && !Hold.Behind, on && Hold.Behind);
        Hold.Shaking = Hold.Pinning && Held("grap_lift");
    }

    private void Leant(float dt, bool settled)
    {
        _gut = Mathf.Max(0f, _gut - dt);
        if (_gutIn > 0f && (_gutIn -= dt) <= 0f) { Hold.Jolt(0.5f); Hold.Victim.Unbalance(12f, 0f); Blow(9f); return; }
        if (!settled) return;
        if (Hold.Pressed == Against.Edge) { if (Pressed("grap_throw")) Hold.Release(); return; }
        if (Pressed("grap_slam")) { Slam(20f, 0.8f); return; }
        if (_gut > 0f || !Pressed("grap_throw") || !Self.Spend(5f)) return;
        (_gut, _gutIn, Hold.FreeHand) = (0.45f, 0.17f, 0.4f);
        Performed?.Invoke("gut_punch", 0.42f);
    }

    private void Crack(Combatant foe) { if (foe.Armed) TakeWeapon(foe); }

    // The labels while the guard button is down, or null for the usual ones
    private string LeaningLabel(PadSlot slot) => (Hold.Pressed, slot) switch
    {
        (_, PadSlot.LT) => Hold.Behind ? "Human shield (hold)" : (Hold.Pressed != Against.None ? Hold.Pressed : Hold.Near) switch { Against.Wall => "Pin to the wall (hold)", Against.Edge => "Hang over the edge (hold)", _ => "Pin (hold)" },
        (_, PadSlot.RT) when Hold.Pinning => "Shake them (hold)",
        (Against.Edge, PadSlot.X or PadSlot.B) => "Let go",
        (Against.Edge, _) => "",
        (Against.Wall, PadSlot.X) => "Punch the body",
        (Against.Wall, PadSlot.RB or PadSlot.LB) => "",
        _ => null,
    };
}
