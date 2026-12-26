using System;
using Godot;
using ParkourClasses;

// The stat dial: seven pedestals, one per stat (Agility on the motor, the other six on
// CharacterStats). Stepping a dial writes straight through, so every yard station re-grades live.
// Yard-only sandbox (locked decision 4): TestYard snapshots on entry and restores on exit, so the
// ruler never rewrites the character.
public partial class StatDial : Node3D
{
    public static readonly string[] Names =
        ["Agility", "Strength", "Endurance", "Wisdom", "Charisma", "Intellect", "Willpower"];

    private const float Spacing = 1.7f;
    private readonly Label3D[] _signs = new Label3D[Names.Length];
    private DemoPlayer _player;
    private int[] _snapshot;

    // Fired after any step or restore, so the other stations can repaint their signs.
    public event Action Changed;

    public Vector3 PedestalLocal(int index) => new((index - (Names.Length - 1) * 0.5f) * Spacing, 0f, 0f);
    public Vector3 PedestalGlobal(int index) => ToGlobal(PedestalLocal(index));

    public void Build(DemoPlayer player)
    {
        _player = player;
        YardSign.Sign(this, new Vector3(0f, 3.1f, 0f),
            "Stat dial\nAttack steps up, aim+attack steps down\nYard only: your real stats return when you leave", 40, YardSign.Paint);
        for (int i = 0; i < Names.Length; i++)
        {
            Vector3 at = PedestalLocal(i);
            YardSign.Pedestal(this, at, 1f);
            // A brass dial disc on the cap; it turns a notch per point so the value reads from the side too.
            YardSign.Cylinder(this, at + Vector3.Up * 1.16f, 0.26f, 0.1f, YardSign.Brass);
            YardSign.Box(this, at + new Vector3(0f, 1.24f, -0.16f), new Vector3(0.07f, 0.06f, 0.3f), YardSign.WoodDark);
            _signs[i] = YardSign.Sign(this, at + Vector3.Up * 1.95f, Names[i], 48);
            YardSign.StandMark(this, at + new Vector3(0f, 0f, -1.6f));
        }
        Refresh();
    }

    private CharacterStats Stats => _player?.Classes?.Self?.Stats;

    public int Value(int index)
    {
        if (index == 0) return _player?.Motor?.Agility?.Rating ?? CharacterStats.Normal;
        var stats = Stats;
        return stats == null ? CharacterStats.Normal : stats[(Stat)(index - 1)];
    }

    // Steps one dial by delta, clamped 1..20. Returns the new value.
    public int Step(int index, int delta)
    {
        int value = Mathf.Clamp(Value(index) + delta, CharacterStats.Min, CharacterStats.Max);
        Write(index, value);
        Refresh();
        Changed?.Invoke();
        return value;
    }

    private void Write(int index, int value)
    {
        if (index == 0)
        {
            if (_player?.Motor?.Agility != null) _player.Motor.Agility.Rating = value;
        }
        else if (Stats != null) Stats[(Stat)(index - 1)] = value;
    }

    // Remembers the real stats the first time the player steps into the yard.
    public void Snapshot()
    {
        if (_snapshot != null) return;
        _snapshot = new int[Names.Length];
        for (int i = 0; i < Names.Length; i++) _snapshot[i] = Value(i);
    }

    // Puts the real stats back. Called when the player leaves the yard.
    public void Restore()
    {
        if (_snapshot == null) return;
        for (int i = 0; i < Names.Length; i++) Write(i, _snapshot[i]);
        _snapshot = null;
        Refresh();
        Changed?.Invoke();
    }

    public bool HasSnapshot => _snapshot != null;

    public void Refresh()
    {
        for (int i = 0; i < Names.Length; i++)
            if (_signs[i] != null) _signs[i].Text = $"{Names[i]}\n{Value(i)}";
    }
}
