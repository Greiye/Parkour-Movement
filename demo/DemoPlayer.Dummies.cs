using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// The practice enemies, there with a class or without: a few plain ones, and one for each weapon and habit in a labelled row across from them.
public partial class DemoPlayer
{
    public static readonly Vector3 Arena = new(68f, 0.1f, 8f);
    public const string PlainFew = "A plain few", EveryWeapon = "Every weapon";

    public static readonly Dictionary<DummyMode, string> DummyNames = new()
    {
        [DummyMode.Idle] = "Stands there", [DummyMode.Guard] = "Guards", [DummyMode.Attack] = "Punches", [DummyMode.Roam] = "Walks about", [DummyMode.Knife] = "Knife",
        [DummyMode.Sword] = "Sword", [DummyMode.SwordAttack] = "Sword, only cuts", [DummyMode.SwordGuard] = "Sword, only guards", [DummyMode.Hammer] = "Hammer",
        [DummyMode.Staff] = "Staff", [DummyMode.Sticks] = "Sticks", [DummyMode.Shield] = "Shield", [DummyMode.Pistol] = "Pistol",
    };
    private static readonly DummyMode[] Few = [DummyMode.Idle, DummyMode.Guard, DummyMode.Attack, DummyMode.Knife, DummyMode.Roam];
    private static readonly DummyMode[] Row = [DummyMode.SwordGuard, DummyMode.SwordAttack, DummyMode.Sword, DummyMode.Hammer, DummyMode.Staff, DummyMode.Sticks, DummyMode.Shield, DummyMode.Pistol];

    [Export] public bool Enemies
    {
        get => _enemies;
        set { _enemies = value; if (IsInsideTree()) SpawnEnemies(); }
    }
    private bool _enemies = true;
    public IReadOnlyList<CombatDummy> Dummies => _dummies;

    // Which of them: PlainFew, EveryWeapon as well, or one by its name
    public string LineUp { get => _lineUp; set { if (_lineUp == value) return; _lineUp = value; SendAway(); SpawnEnemies(); } }
    private string _lineUp = PlainFew;

    // How eager they are to attack, 0..1. At 0 they never do
    public float DummyDrive { get => _drive; set { _drive = value; foreach (var dummy in _dummies) Drive(dummy); } }
    private float _drive = 0.5f;

    public bool DummiesParry { get => _parry; set { _parry = value; foreach (var dummy in _dummies) Drive(dummy); } }
    private bool _parry;

    private void SendAway()
    {
        foreach (var dummy in _dummies) if (IsInstanceValid(dummy)) dummy.QueueFree();
        _dummies.Clear();
    }

    private void SpawnEnemies()
    {
        if (!_enemies) { SendAway(); return; }
        if (_dummies.Count > 0) return;
        if (DummyNames.FirstOrDefault(n => n.Value == _lineUp) is { Value: not null } one) { AddDummy(one.Key, Arena + new Vector3(0f, -0.05f, -8f), Mathf.Pi); return; }
        for (int i = 0; i < Few.Length; i++) AddDummy(Few[i], Few[i] == DummyMode.Roam ? new Vector3(68f, 0.05f, -9f) : Arena + new Vector3(-6f + 4f * i, -0.05f, -8f), Mathf.Pi);
        if (_lineUp == EveryWeapon) for (int i = 0; i < Row.Length; i++) AddDummy(Row[i], Arena + new Vector3((i - (Row.Length - 1) * 0.5f) * 3.4f, -0.05f, 7.5f), 0f, true);
    }

    private CombatDummy AddDummy(DummyMode mode, Vector3 at, float yaw, bool named = false)
    {
        string kind = mode switch { DummyMode.Staff => "Staff Fighter", DummyMode.Sticks => "Stick Fighter", DummyMode.Shield => "Shieldbearer", DummyMode.Pistol => "Gunslinger", _ => null };
        CombatDummy dummy;
        if (kind == null)
        {
            dummy = new CombatDummy { Mode = mode, Position = at, Rotation = new Vector3(0f, yaw, 0f) };
            GetParent().AddChild(dummy);
            Hear(dummy.Striker, dummy.Combatant);
            HearFoe(dummy);
        }
        else
        {
            // A class's own fighter, who stays at its post and only minds whoever comes to it
            var post = new EnemySquad(new EnemyTuning { Chase = false, Sight = mode == DummyMode.Pistol ? 7f : 3.3f }) { Spares = OffLimits };
            var foe = MakeFoe(kind, at, post, yaw);
            foe.Classes.KeepsWeaponOut = true;
            dummy = foe;
            dummy.Mode = mode;
        }
        _dummies.Add(dummy);
        Drive(dummy);
        if (named) dummy.AddChild(new Label3D { Text = DummyNames[mode], Position = Vector3.Up * 2.35f, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, PixelSize = 0.004f, FontSize = 56, OutlineSize = 16 });
        return dummy;
    }

    private void Drive(CombatDummy dummy)
    {
        dummy.Fights = _drive > 0f;
        dummy.AttackEvery = Mathf.Lerp(3.2f, 0.8f, _drive);
        if (dummy.Drill is { } drill) (drill.Attacks, drill.Every) = (_drive > 0f && dummy.Mode != DummyMode.SwordGuard, Mathf.Lerp(2.8f, 0.8f, _drive));
        if (dummy.Sword != null) dummy.Sword.Parries = _parry;
        if (dummy is ClassEnemy foe) (foe.Squad.Tuning.Attack, foe.Squad.Tuning.Aggression) = (_drive > 0f, _drive);
    }
}
