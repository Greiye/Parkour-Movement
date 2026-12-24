using Godot;
using ParkourClasses;

// Someone with a class who fights on the player's side: an enemy's body and mind, with a leader to follow. A green ring at the
// feet and a green arrow overhead tell them from enemies, whatever they wear.
public partial class ClassAlly : ClassEnemy
{
    public static readonly Color Green = new(0.35f, 1f, 0.45f);
    public DemoPlayer Player { get; init; }

    private const float Lost = 24f, Waits = 3f;     // metres, and seconds without getting any nearer, before it appears beside the player
    private AllyTuning Orders => (AllyTuning)Squad.Tuning;
    private Node3D _sign;
    private StandardMaterial3D _paint;
    private float _cutOff, _nearest, _bob;
    private bool _follows = true, _solid = true;

    protected override Color MarkColor => Green;
    protected override bool GetsUp => base.GetsUp || !Orders.CanFall;
    protected override string Thought => (Orders.ShowName && Combatant.IsAlive ? $"{Kind} {Mathf.Ceil(Combatant.Health):0}\n" : "") + base.Thought;

    public override void _Ready()
    {
        (Combatant.Team, Combatant.Leader) = (Squad.Leader.Team, Squad.Leader);
        base._Ready();
        Player.Weapons.Ignore(GetRid(), true);      // the player's shots and knives go past
        _paint = CombatFx.Glow(Green);
        AddChild(_sign = new Node3D());
        _sign.AddChild(CombatFx.Shape(new TorusMesh { InnerRadius = 0.46f, OuterRadius = 0.54f }, _paint, Vector3.Up * 0.03f));
        _sign.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.13f, BottomRadius = 0f, Height = 0.2f, RadialSegments = 4, Rings = 1 }, _paint, Vector3.Up * 2.5f));
        CombatFx.Ring(GetParent(), GlobalPosition + Vector3.Up * 0.05f, 1.2f, Green);
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        if (IsInstanceValid(Player.Weapons)) Player.Weapons.Ignore(GetRid(), false);
    }

    // Nothing the player shoots or throws hurts them
    protected override float Take(float damage, Vector3 point, Vector3 direction, bool cuts, Vector3? along = null) => 0f;

    protected override void Tune()
    {
        base.Tune();
        DownTime = Orders.DownTime;
        if (!Orders.CanFall) { if (!Combatant.IsAlive) _down = 0.01f; else Combatant.Health = Combatant.MaxHealth; }
        // Told to hold: here, not where they came from
        if (_follows && !Orders.Follow) Brain.Hold(GlobalPosition, Combatant.Facing);
        _follows = Orders.Follow;
        if (_solid == Orders.MakeWay) Solid(!Orders.MakeWay);
    }

    private void Solid(bool on)
    {
        _solid = on;
        if (on) { RemoveCollisionExceptionWith(Player); Player.RemoveCollisionExceptionWith(this); }
        else { AddCollisionExceptionWith(Player); Player.AddCollisionExceptionWith(this); }
    }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        float dt = (float)delta;
        KeepUp(dt);
        _sign.Visible = Orders.ShowMark && Combatant.IsAlive;
        _sign.GetChild<Node3D>(1).Position = Vector3.Up * (2.5f + 0.04f * Mathf.Sin((_bob += dt) * 3f));
    }

    // They don't climb, so whoever can't get to the player on foot turns up beside them
    private void KeepUp(float dt)
    {
        Vector3 off = Player.GlobalPosition - GlobalPosition;
        float far = off.Length();
        bool apart = Brain.Foe == null && (far > Orders.Distance + 3f || Mathf.Abs(off.Y) > 1.5f);
        (_cutOff, _nearest) = apart && far > _nearest - 0.5f ? (_cutOff + dt, _nearest) : (0f, apart ? far : 0f);
        if (!Orders.Follow || !Orders.KeepUp || !Combatant.IsAlive || Combatant.HeldBy != null || Combatant.Carried) return;
        if ((far > Lost || _cutOff > Waits) && Player.IsOnFloor() && Player.Motor.FreeToAct && Spot(Player, Squad.Brains.IndexOf(Brain)) is { } place) Appear(place);
    }

    private void Appear(Vector3 place)
    {
        (GlobalPosition, Velocity, _cutOff, _home) = (place, Vector3.Zero, 0f, place);
        Motor.CancelAll();
        ResetPhysicsInterpolation();
        CombatFx.Ring(GetParent(), place + Vector3.Up * 0.05f, 1.2f, Green);
    }

    // Free floor beside the player, level with them: behind first, then further and further round
    public static Vector3? Spot(DemoPlayer player, int index)
    {
        var self = player.Classes.Self;
        Vector3 here = player.GlobalPosition, back = -self.Facing;
        for (int i = 0; i < 12; i++)
        {
            int n = index + i;
            Vector3 way = back.Rotated(Vector3.Up, Mathf.DegToRad(40f) * ((n + 1) / 2) * (n % 2 == 0 ? 1f : -1f)) * (1.6f + 0.15f * (n % 3));
            if (Area.Ray(self, here + Vector3.Up, here + Vector3.Up + way * 1.3f, out _, out _, out _)) continue;
            if (Area.Ray(self, here + way + Vector3.Up, here + way + Vector3.Down * 0.6f, out var floor, out var normal, out _) && normal.Y > 0.7f) return floor + Vector3.Up * 0.02f;
        }
        return null;
    }
}
