using Godot;
using ParkourClasses;

// The simplest fighter there is, for the staged fights: walks up, throws blows with a pause between them and ends whoever has lost their
// balance. Stops about two blows in three. The dull one throws the same blow every time. The clever one does what its opponent is said to be weak to. They are alike otherwise.
public sealed class FightBot
{
    private const float Walk = 2.4f, Sprint = 6.5f, Pause = 0.25f, Stops = 0.65f;
    private static readonly Strike
        Jab = new(1.7f, 1.4f, 9f, 0.12f, 0.2f) { Poise = 8f, Knockback = 0.5f, Clip = "body_straight_left", Left = true, On = [BodyZone.Torso] },
        Cross = new(1.7f, 1.4f, 13f, 0.16f, 0.26f) { Poise = 14f, Knockback = 0.5f, Clip = "body_straight_right", On = [BodyZone.Torso] },
        Hook = new(1.7f, 1.8f, 13f, 0.18f, 0.3f) { Poise = 14f, Knockback = 0.5f, Clip = "body_hook", Left = true, On = [BodyZone.Torso] },
        LowKick = new(1.8f, 1.6f, 11f, 0.16f, 0.26f) { Poise = 12f, Knockback = 0.5f, Clip = "low_kick", On = [BodyZone.LeftLeg] },
        FrontKick = new(1.9f, 1.4f, 8f, 0.18f, 0.28f) { Poise = 14f, Knockback = 1f, Clip = "front_kick", On = [BodyZone.Torso] };

    private CombatDummy _body;
    private ClassEnemy _foe;
    private string _type;
    private bool _clever;
    private float _rest, _slant, _took;
    private bool _coming;
    private int _next;

    public Combatant Self => _body.Combatant;
    public bool Won => GodotObject.IsInstanceValid(_foe) && !_foe.Combatant.IsAlive && Self.IsAlive;
    public bool Over => !Self.IsAlive || !_foe.Combatant.IsAlive;
    public string Tale => $"{Self.Health:0} to {_foe.Combatant.Health:0} in {_took:0} s";

    public string Now => $"{Tale}, {((_foe.GlobalPosition - _body.GlobalPosition) with { Y = 0f }).Length():0.0} m, me: stun {Self.Stunned:0.0} floor {Self.Floored:0.0} stagger {Self.Staggered:0.0} poise {Self.Poise:0} busy {_body.Striker.IsBusy}, it: {_foe.Brain.Doing} guard {_foe.Combatant.Guarding} stun {_foe.Combatant.Stunned:0.0} poise {_foe.Combatant.Poise:0} exposed {_foe.Combatant.Exposed:0.0}";

    public static FightBot Bring(DemoPlayer player, Vector3 at, ClassEnemy foe, string type, bool clever)
    {
        var bot = new FightBot { _foe = foe, _type = type, _clever = clever, _body = new CombatDummy { Position = at } };
        player.GetParent().AddChild(bot._body);
        bot.Self.Team = player.Classes.Self.Team;
        foe.Brain.Notice(bot.Self);
        return bot;
    }

    public void Tick(float dt)
    {
        if (Over) return;
        _took += dt;
        var foe = _foe.Combatant;
        Vector3 to = (_foe.GlobalPosition - _body.GlobalPosition) with { Y = 0f };
        if (Self.Stunned > 0f || Self.Floored > 0f || Self.Staggered > 0f || Self.HeldBy != null) { Self.Guarding = false; return; }
        var striker = _body.Striker;
        if (!striker.IsBusy || !striker.HasLanded) _body.Rotation = new Vector3(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
        if (striker.IsBusy) return;
        _rest -= dt;
        bool coming = foe.BlowIn > 0f && to.Length() < 3f;
        if (coming && !_coming) Self.Guarding = GD.Randf() < Stops;
        if (!coming) Self.Guarding = false;
        _coming = coming;
        if (Self.Guarding) return;
        if (foe.Staggered > 0f && to.Length() < 2.4f) { foe.PassOut(new HitInfo { Source = Self, Direction = to.Normalized() }); return; }
        float far = to.Length() - foe.Radius - Self.Radius;
        if (far > 0.75f)
        {
            // Never straight at an archer, if it knows better
            bool runs = _clever && _type == "Archer";
            Vector3 way = to.Normalized();
            if (runs && far > 2f) way = way.Rotated(Vector3.Up, 0.7f * Mathf.Sign(Mathf.Sin((_slant += dt) * 5f)));
            _body.GlobalPosition += way * (runs ? Sprint : Walk) * dt;
        }
        else if (_rest <= 0f) { striker.Begin(Choose(foe)); _rest = Pause; }
    }

    private Strike Choose(Combatant foe)
    {
        if (!_clever) return Jab;
        _next++;
        switch (_type)
        {
            case "Shieldbearer": return foe.Exposed > 0f ? Cross : FrontKick;
            case "Heavy": return LowKick;
            case "Swordsman":
                if (_next % 3 == 0) foe.Fool(0.7f);
                return (_next % 4) switch { 0 => Jab, 1 => LowKick, 2 => Cross, _ => Hook };
            default: return (_next % 3) switch { 0 => Jab, 1 => Cross, _ => Hook };
        }
    }
}
