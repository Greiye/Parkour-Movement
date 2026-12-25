using System;
using System.Collections.Generic;

namespace ParkourClasses;

// Something an enemy of a class knows how to do, as buttons. "X X Y" is three presses, each when the last allows it. "RT+X" holds RT and
// presses X, "LT*0.9 LT+RT" holds LT that long and presses RT without letting go, and "~0.4" waits.
public sealed record EnemyMove(string Buttons, float From, float To, float Weight = 1f, float Every = 0f)
{
    public bool Prop { get; init; }     // only with something near to go and pick up
}

// How a class likes to fight: how far off it stands between attacks, what it does, and how it defends itself.
public sealed record EnemyPlaybook(float Stand, EnemyMove[] Moves, string Guard = null, string Dodge = "RB")
{
    public bool KeepsAway => Stand > 4f;

    private static readonly Dictionary<string, EnemyPlaybook> Books = new()
    {
        ["Fighter"] = new(2.6f, [new("X X X", 0f, 1.6f, 3f), new("Y", 0f, 1.8f, 2f), new("X Y", 0f, 1.6f), new("B Y", 0f, 1.3f, 1f, 4f), new("RT+X", 0f, 1.8f, 1f, 6f), new("RT+Y", 2.6f, 4.5f, 2f, 5f), new("RT+B", 0f, 1.6f, 1f, 6f), new("LB", 0f, 5f, 0.4f, 15f)], "LT*0.7"),
        ["Duelist"] = new(2.7f, [new("LT*0.4 LT+X", 0f, 1.7f, 3f), new("X X", 0f, 1.7f, 2f), new("Y", 1.8f, 3.4f, 2f, 3f), new("B RT", 0f, 1.7f, 2f, 4f), new("LB X", 0f, 1.7f, 1f, 4f), new("RT", 0f, 2.4f, 1f, 3f)], "LT*0.7"),
        ["Boxer"] = new(2.2f, [new("X X Y", 0f, 1.4f, 3f), new("X Y B", 0f, 1.35f, 3f), new("X X", 0f, 1.45f, 2f), new("B", 0f, 1.35f), new("RT+Y", 0f, 1.4f, 1f, 4f)], "LT"),
        ["Monk"] = new(2.4f, [new("X Y X Y", 0f, 1.35f, 3f), new("X Y B", 0f, 1.4f, 2f), new("B", 1.2f, 1.8f, 2f), new("RT+Y", 0f, 1.4f, 1f, 4f)], "LT"),
        ["Karate"] = new(2.7f, [new("X Y", 0f, 1.9f, 3f), new("X Y B", 0f, 1.6f, 2f), new("B", 1.2f, 1.9f, 2f), new("RT*0.6 RT+Y", 0.8f, 1.6f, 1f, 5f), new("LB", 0f, 5f, 0.3f, 12f)], "LT"),
        ["Taekwondo"] = new(2.8f, [new("X X Y", 0f, 1.7f, 3f), new("Y", 0f, 1.9f, 2f), new("X B", 0f, 1.7f, 2f), new("RT*0.4 RT+Y", 1.2f, 2f, 1f, 4f)], "LT"),
        ["Capoeirista"] = new(2.6f, [new("X Y", 0f, 1.7f, 3f), new("X B Y", 0f, 1.7f, 2f, 3f), new("B X", 0f, 1.8f, 2f), new("Y", 0f, 2f, 1.5f), new("LB*0.12 LB+X Y", 1.5f, 2.8f, 2f, 4f), new("RT", 2f, 3.4f, 1.5f, 5f)], "LT*0.6"),
        ["Gymnast"] = new(2.8f, [new("X", 0f, 2f, 3f), new("Y", 1.2f, 2.6f, 2f), new("B*0.9", 0f, 1.7f, 2f, 3f), new("X Y RT", 0f, 2f, 1f, 5f), new("LT RT", 1.4f, 3.4f, 1f, 6f)]),
        ["Brawler"] = new(2.5f, [new("X X Y", 0f, 1.5f, 3f), new("Y", 0f, 1.6f, 2f), new("B", 0.6f, 1.9f, 2f, 4f), new("RT", 1.5f, 4.5f, 2f, 5f), new("LB", 0f, 9f, 3f, 3f) { Prop = true }], "LT*0.7"),
        ["Grappler"] = new(2.4f, [new("X X", 0f, 1.4f, 3f), new("X Y", 0f, 1.4f, 2f), new("Y", 1.2f, 2.6f, 2f, 3f)], "LT*0.8"),
        ["Jiu-Jitsu Fighter"] = new(2.4f, [new("X", 0f, 1.7f, 3f), new("LB", 0f, 1.6f, 2f, 3f), new("X LB", 0f, 1.6f, 2f)], "LT*0.8"),
        ["Shieldbearer"] = new(2.6f, [new("X X X", 0f, 1.5f, 3f), new("Y", 0f, 1.6f, 2f), new("B", 2f, 4.8f, 2f, 4f), new("RT", 3f, 14f, 3f, 3f), new("LB", 0f, 2.2f, 1f, 7f)], "LT*0.8"),
        ["Luchador"] = new(2.8f, [new("X X X", 0f, 1.5f, 3f), new("B", 1.2f, 2.6f, 2f, 2f), new("Y", 0f, 3f, 2f, 4f), new("RT", 2.5f, 4.5f, 3f, 2f), new("LT", 1.8f, 4f, 1f, 4f), new("X LB ~0.25 RT", 0f, 1.6f, 1f, 5f)]),
        ["Rogue"] = new(2.8f, [new("X Y X Y", 0f, 1.3f, 3f), new("Y X", 0f, 1.3f, 2f), new("B X Y", 0f, 1.2f, 1f, 5f)]),
        ["Ranger"] = new(10f, [new("LT*0.9 LT+RT", 4f, 22f, 4f), new("RT", 3f, 14f, 1f), new("X", 0f, 1.6f, 4f), new("Y", 0f, 1.6f, 4f, 3f)]),
        ["Gunslinger"] = new(8f, [new("RT ~0.15 RT ~0.15 RT", 3f, 20f, 4f), new("Y", 2f, 9f, 2f, 5f), new("B ~0.12 RT ~0.12 RT ~0.12 RT", 3f, 14f, 2f, 6f), new("X", 0f, 1.6f, 5f)]),
        ["Sorcerer"] = new(8f, [new("X X X", 3f, 20f, 2f), new("RT*0.95", 4f, 20f, 2f, 3f), new("Y X X", 4f, 16f, 1f, 9f), new("B", 0f, 2.6f, 5f, 3f)]),
        ["Wizard"] = new(9f, [new("X Y RT", 4f, 20f, 2f, 2f), new("B Y RT", 4f, 18f, 2f, 3f), new("X B B RT", 4f, 14f, 1f, 6f), new("LB Y RT", 4f, 16f, 1f, 5f), new("Y X RT", 0f, 3.5f, 4f, 2f)]),
        ["Cartomancer"] = new(6f, [new("RT", 2f, 16f, 3f), new("LT", 3f, 16f, 2f), new("B", 2f, 12f, 1f, 5f), new("X X", 0f, 1.7f, 5f)]),
        ["Bard"] = new(6f, [new("X ~0.3 X ~0.3 Y", 0f, 14f, 2f), new("Y ~0.3 B ~0.3 X", 0f, 14f, 2f), new("B ~0.3 B ~0.3 Y", 0f, 14f, 2f), new("LT", 0f, 10f, 1f, 6f), new("RT", 0f, 6f, 1f, 8f)]),
        ["Trapper"] = new(4.5f, [new("RT", 2.5f, 9f, 2f, 3f), new("Y", 0f, 6f, 1f, 5f), new("X X", 0f, 1.7f, 4f)]),
        ["Tinkerer"] = new(6f, [new("RT", 0f, 14f, 2f, 16f), new("Y", 0f, 14f, 2f, 16f), new("X", 0f, 1.6f, 3f), new("B", 3f, 14f, 0.5f, 9f)]),
        ["Stick Fighter"] = new(2.5f, [new("X Y X Y", 0f, 1.5f, 3f), new("X X Y", 0f, 1.5f, 2f), new("Y Y X", 0f, 1.5f, 2f), new("RT*0.7", 0f, 1.45f, 1f, 5f), new("B", 0f, 1.5f, 1f, 4f), new("LB", 0f, 1.7f, 0.5f, 8f)], "LT*0.7"),
        ["Generalist"] = new(2.8f, [new("X X", 0f, 1.7f, 3f), new("Y", 0f, 1.9f, 2f), new("X Y", 0f, 1.7f, 2f), new("B", 0f, 1.4f, 1f, 4f), new("LB", 2f, 8f, 0.5f, 8f), new("RT", 2f, 10f, 1f, 3f)]),
        ["Staff Fighter"] = new(3.4f, [new("X X X", 0f, 2.4f, 3f), new("Y", 0f, 2.3f, 2f), new("B Y", 0f, 2.2f, 2f, 3f), new("LB", 0f, 2f, 1f, 5f), new("RT ~0.45 Y", 3.5f, 7f, 2f, 5f), new("RT ~0.4 B", 3.5f, 7f, 1f, 6f)], "LT*0.7"),
    };

    public static EnemyPlaybook For(string kind) => Books.GetValueOrDefault(kind) ?? Books["Generalist"];
}

// Plays such a line of buttons on a pad.
public sealed class PadScript
{
    private const float Tap = 0.07f, Patience = 1.4f;

    private readonly VirtualPad _pad;
    private readonly Func<bool> _canAct;
    private string[] _steps = [];
    private int _at;
    private float _time, _waited;
    private bool _down;

    public bool Playing => _at < _steps.Length;

    public PadScript(VirtualPad pad, Func<bool> canAct) => (_pad, _canAct) = (pad, canAct);

    public void Play(string buttons) { Stop(); _steps = buttons.Split(' '); }

    public void Stop() { _pad.UpAll(); (_steps, _at, _time, _waited, _down) = ([], 0, 0f, 0f, false); }

    public void Tick(float dt)
    {
        if (!Playing) return;
        string step = _steps[_at];
        if (step[0] == '~') { if ((_time += dt) >= Number(step[1..])) Next(); return; }

        var parts = step.Split('*');
        var slots = Array.ConvertAll(parts[0].Split('+'), Enum.Parse<PadSlot>);
        if (!_down)
        {
            // What stays held from the last step may be what is keeping the class busy, so only a fresh start waits
            bool held = slots.Length > 1 && _pad.IsHeld(slots[0]);
            if (!held && !_canAct()) { if ((_waited += dt) > Patience) Stop(); return; }
            foreach (var slot in slots) _pad.Down(slot);
            (_down, _time, _waited) = (true, 0f, 0f);
            return;
        }
        if ((_time += dt) < (parts.Length > 1 ? Number(parts[1]) : Tap)) return;
        foreach (var slot in slots) if (!Goes(slot)) _pad.Up(slot);
        Next();
    }

    private void Next() { (_at, _time, _down) = (_at + 1, 0f, false); if (!Playing) _pad.UpAll(); }

    // Whether the next step goes on holding it: a button held longer than a tap, named again first
    private bool Goes(PadSlot slot) => _steps[_at].Contains('*') && _at + 1 < _steps.Length && _steps[_at + 1].StartsWith(slot + "+");

    private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
