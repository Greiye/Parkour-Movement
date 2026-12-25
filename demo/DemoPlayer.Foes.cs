using System;
using System.Collections.Generic;
using Godot;
using ParkourClasses;

// The enemies that fight back: how many, of which class, and the switches for how they behave. Nothing is kept after quitting.
public partial class DemoPlayer
{
    public static readonly Vector3 FoeArena = new(50f, 0.1f, 43f);
    public const string AnyClass = "Mixed";
    public static readonly string[] Mix = ["Fighter", "Monk", "Ranger", "Boxer", "Sorcerer", "Rogue", "Taekwondo", "Wizard", "Capoeirista"];

    public EnemyTuning FoeTuning { get; } = new();
    public IReadOnlyList<ClassEnemy> Foes => _foes;
    private readonly List<ClassEnemy> _foes = new();
    private bool _foesOn;
    private int _foeCount = 4;
    private string _foeKind = AnyClass;

    public bool FoesOn { get => _foesOn; set { if (_foesOn == value) return; _foesOn = value; SpawnFoes(); } }
    public int FoeCount { get => _foeCount; set { if (_foeCount == value) return; _foeCount = value; SpawnFoes(); } }
    public string FoeKind { get => _foeKind; set { if (_foeKind == value) return; _foeKind = value; SpawnFoes(); } }

    // Afresh, in a row across from where the player starts
    public void SpawnFoes()
    {
        foreach (var foe in _foes) if (IsInstanceValid(foe)) { foe.Classes.Props?.PutDown(); foe.QueueFree(); }
        _foes.Clear();
        if (!_foesOn) return;
        var squad = new EnemySquad(FoeTuning) { Spares = OffLimits };
        for (int i = 0; i < _foeCount; i++)
            AddFoe(_foeKind == AnyClass ? Mix[i % Mix.Length] : _foeKind, FoeArena + new Vector3((i - (_foeCount - 1) * 0.5f) * 2.4f, -0.05f, -12f), squad);
    }

    public ClassEnemy AddFoe(string kind, Vector3 at, EnemySquad squad, float yaw = Mathf.Pi)
    {
        var foe = MakeFoe(kind, at, squad, yaw);
        _foes.Add(foe);
        return foe;
    }

    // One that whoever asked looks after: the switches above leave it alone
    public ClassEnemy MakeFoe(string kind, Vector3 at, EnemySquad squad, float yaw, float size = 1f, bool leader = false)
    {
        var foe = new ClassEnemy { Kind = kind, Squad = squad, Leader = leader, Pants = ClassEnemy.RedPants, Size = size, Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        TakeIn(foe);
        return foe;
    }

    // Into the scene, and heard
    private void TakeIn(ClassEnemy foe)
    {
        GetParent().AddChild(foe);
        Hear(foe.Striker, foe.Combatant);
        HearFoe(foe);
        HearSword(foe.Classes.Sword);
        foe.Classes.Heard += (name, where, volume, pitch) => HitSounds.Play(name, where, volume, pitch);
    }
}
