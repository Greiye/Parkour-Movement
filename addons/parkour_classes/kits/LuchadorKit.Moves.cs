using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Each move stands alone: its strike, its cooldown under its own name, its state, what it is called and when it can be done.
// They share only LuchaRules, BodyFlight and the two helpers at the end.
public partial class LuchadorKit
{
    private const string Fists = WeaponFamiliarity.Unarmed;

    // --- Chop. Three in a row, and the last one rings

    private static readonly Strike
        Open = new(1.4f, 1.4f, 7f, 0.08f, 0.17f) { Poise = 6f, Weapon = Fists },
        Big = new(1.5f, 1.8f, 14f, 0.16f, 0.3f) { Poise = 22f, Stun = 0.4f, Knockback = 3f, Weapon = Fists };
    private int _chops;
    private float _chopLeft;

    private void ChopTick(float dt) { if (_chopLeft > 0f && (_chopLeft -= InTempo(dt)) <= 0f) _chops = 0; }

    private bool Chop()
    {
        if (!Pressed("lucha_chop") || !Self.Spend(_chops == 2 ? 9f : 4f)) return false;
        var strike = _chops == 2 ? Big : Open with { Left = _chops == 1 };
        Striker.Begin(strike with { Damage = strike.Damage * Rules.Damage });
        (_chops, _chopLeft) = ((_chops + 1) % 3, 0.9f);
        return true;
    }

    // --- Hurricanrana. Up on their shoulders, and over backward with their head between the knees

    private static readonly Strike
        Jump = new(1.7f, 1.6f, 0f, 0.2f, 0.5f) { Knockback = 0f, Unblockable = true, Whole = true, Moving = true, Clip = "rana_leap" },
        Whip = new(0f, 0f, 0f, 0f, 1f) { Moving = true, Whole = true, Clip = "hurricanrana" };
    private Hold _legs;

    private bool Rana()
    {
        if (!Ready("rana") || !Pressed("lucha_rana") || !Self.Spend(16f)) return false;
        Cool("rana", 1.2f);
        float range = 3.4f * Rules.Reach, time = Jump.WindUp;
        var foe = Ahead(range, 60f);
        if (foe != null && Self.Body.GlobalPosition.DistanceTo(foe.Body.GlobalPosition) > 1.2f) time = Mathf.Max(time, FlyAt(foe, 9f, range));
        else if (foe == null) Host.Motor.Launch(Host.LookFlat * 2.5f + Vector3.Up * 3.5f, 0.3f);
        Striker.Begin(Jump with { WindUp = time, Only = foe, Recover = foe == null && Rules.MissHurts ? 0.7f : Jump.Recover, OnHit = Around });
        return true;
    }

    private void Around(Combatant foe)
    {
        if (!_legs.Take(foe) || !_legs.Begin(HoldMove.Hurricanrana)) return;
        Host.Motor.Launch(Self.Facing * 0.1f, 0.3f);
        Striker.Begin(Whip with { Recover = _legs.TimeOf(HoldMove.Hurricanrana) / 0.55f });
    }

    // --- Dropkick. Both feet, and down on the back after it

    private static readonly Strike Feet = new(1.9f, 1.3f, 16f, 0.24f, 0.7f) { Poise = 25f, Knockback = 17f, Stun = 0.7f, Whole = true, Moving = true, Clip = "dropkick", Weapon = Fists };

    private bool Dropkick()
    {
        if (!Ready("dropkick") || !Pressed("lucha_dropkick") || !Self.Spend(15f)) return false;
        Cool("dropkick", 0.8f);
        bool flies = !Grounded || Host.Running || Speed > 5f;
        float range = (flies ? 5f : 2.6f) * Rules.Reach, speed = Mathf.Max(Speed, flies ? 11f : 7f);
        var foe = Rules.FindTarget ? Ahead(range, 60f) : null;
        float time = Mathf.Max(FlyAt(foe, speed, foe != null ? range : range * 0.6f), 0.2f), force = Mathf.Clamp(speed / 8f, 0.9f, 1.5f);
        Striker.Begin(Feet with
        {
            WindUp = time, Clip = time > 0.32f ? "missile_dropkick" : Feet.Clip, Damage = Mathf.Round(Feet.Damage * force * Rules.Damage), Knockback = Feet.Knockback * force, Only = foe, Arc = foe != null ? 7f : Feet.Arc,
            OnHit = v => { if (speed > 8f) Fell(v, 1.2f); Host.Motor.Launch(Self.Facing * 0.1f + Vector3.Up * 2f, 0.2f); },
        });
        return true;
    }

    // --- Springboard. Off a wall, a table or somebody. With none of them it is a leap

    private const int Springs = 2;      // off walls and people before the feet are back on something
    private int _sprung;
    private float _top;                 // of the table it is on the way over
    private Vector3 _past;

    private enum Board { None, Wall, Table, Someone }

    private void SpringTick()
    {
        if (Grounded && Host.Motor.FreeToAct) _sprung = 0;
        // Straight up beside a table until the feet are over it, and then on
        if (_past == Vector3.Zero || Self.Body.GlobalPosition.Y < _top && Self.Body.Velocity.Y > 0f) return;
        if (Self.Body.Velocity.Y > 0f) Host.Motor.Launch(_past + Vector3.Up * Self.Body.Velocity.Y, 0.15f);
        _past = Vector3.Zero;
    }

    private string SpringName => FindBoard(out _, out _) switch { Board.None => Grounded ? "Leap" : "", Board.Someone => "Spring off them", Board.Table => "Springboard", _ => "Spring off the wall" };
    private string SpringBlocked => FindBoard(out _, out _) == Board.None && !Grounded ? "Nothing to spring off" : _sprung >= Springs ? "Land first" : "";

    // Whatever a foot can be put on: someone within a step, a wall, or something low ahead
    private Board FindBoard(out Vector3 away, out Combatant who)
    {
        (away, who) = (Vector3.Zero, null);
        if (_sprung < Springs)
        {
            foreach (var foe in Host.Foes(1.7f))
                if (foe.Floored <= 0f && (foe.Body.GlobalPosition - Self.Body.GlobalPosition).AngleTo(Host.LookFlat) < 1.2f) { who = foe; return Board.Someone; }
            if (Wall(out away)) return Board.Wall;
        }
        Vector3 feet = Self.Body.GlobalPosition, over = feet + Host.LookFlat * 0.9f;
        return Grounded && Area.Ray(Self, over + Vector3.Up * 1.35f, over + Vector3.Up * 0.3f, out var top, out var flat, out _) && flat.Y > 0.7f && (_top = top.Y) > feet.Y ? Board.Table : Board.None;
    }

    private bool Spring(Vector3 wishDir)
    {
        // Also out of the end of a blow that has landed
        bool can = Host.CanAct || (Host.KitHasButtons && Striker.IsBusy && Striker.HasLanded && Self.Stunned <= 0f && Host.Motor.FreeToAct && Striker.Current.Clip != "body_land");
        if (!can || !Ready("spring")) return false;
        var board = FindBoard(out var away, out var who);
        if ((board == Board.None && !Grounded) || !Pressed("lucha_spring") || !Self.Spend(board == Board.None ? 8f : 12f)) return false;
        Cool("spring", 0.35f);
        Vector3 way = wishDir.LengthSquared() > 0.01f ? wishDir.Normalized() : Host.LookFlat;
        if (board == Board.Wall) way = Off(way, away);
        var (along, up) = board switch { Board.None => (3.5f, 5.4f), Board.Someone => (4.5f, 7f), Board.Table => (5.5f, 7f), _ => (5f, 7f) };
        Striker.Cancel();
        Host.Motor.ResetAirCounters();
        _past = board == Board.Table ? way * along : Vector3.Zero;
        if (board == Board.Table) along = 0.3f;
        if (!Host.Motor.Launch(way * along + Vector3.Up * up * Mathf.Sqrt(Rules.Height), 0.15f)) { Host.Say("No room to jump"); return true; }
        if (board is Board.Wall or Board.Someone) _sprung++;
        if (who != null) { who.Take(new HitInfo { Source = Self, Direction = way, Damage = 4f * Rules.Damage, Stun = 0.6f, Knockback = 0f, Poise = 10f }); Host.Sound("punch", Area.Middle(who), -2f, 1.2f); }
        Host.Sound("swing", Host.Chest, -8f, 0.8f);
        CombatFx.Burst(Self.Body.GetParent(), Self.Body.GlobalPosition + Vector3.Up * 0.2f, CombatFx.Gold, 12, 2.5f, 0.07f);
        return true;
    }

    // --- Moonsault. Backward off a wall or a ledge. In the open it goes forward, a shooting star

    private static readonly Strike Over = new(1.7f, 7f, 22f, 0f, 0.55f) { Poise = 40f, Knockback = 2f, Stun = 0.8f };
    private BodyFlight _moonsault;

    private string MoonsaultName => Host.Motor.IsOnLedge || Wall(out _) ? "Moonsault" : "Shooting star";

    private bool Moonsault(Vector3 wishDir)
    {
        if (!Ready("moonsault") || !Pressed("lucha_moonsault") || !Self.Spend(20f)) return false;
        Cool("moonsault", 1f);
        bool wall = Wall(out var away);
        Vector3 way = wishDir.LengthSquared() > 0.01f ? wishDir.Normalized() : Host.LookFlat;
        if (wall) way = Off(way, away);
        float range = (wall ? 6.5f : 4f) * Rules.Reach, up = wall ? 6f : Grounded || !Host.Motor.FreeToAct ? 5.6f : 3.5f;
        var foe = InTheWay(way, range);
        Leap(_moonsault, "moonsault", way, foe, range * 0.65f, up, 8f, Over with { OnHit = v => Fell(v, 1.5f) });
        return true;
    }

    // --- Plancha. Belly first at somebody, out of anything

    private static readonly Strike Press = new(1.4f, 7f, 16f, 0f, 0.45f) { Poise = 30f, Knockback = 3f, Stun = 0.6f };
    private BodyFlight _plancha;

    private string DiveName => Host.Motor.IsWallRunning || Host.Motor.IsWallClimbing ? "Wall plancha" : Host.Motor.IsOnLedge ? "Plancha off the ledge" : Host.Motor.IsVaulting ? "Vault plancha" : "Plancha";

    private bool Plancha()
    {
        if (High || !Ready("plancha") || !Pressed("lucha_dive") || !Self.Spend(14f)) return false;
        Cool("plancha", 0.7f);
        var motor = Host.Motor;
        bool wall = motor.IsWallRunning || motor.IsWallClimbing || motor.IsOnLedge;
        Vector3 way = Host.LookFlat;
        if (wall && Wall(out var away)) way = Off(way, away);
        float range = (wall || motor.IsVaulting ? 7f : Host.Running ? 6f : 4.5f) * Rules.Reach, up = wall ? 3.5f : motor.IsVaulting ? 4f : Grounded || motor.IsSliding ? 3.6f : 2.2f;
        Leap(_plancha, "plancha", way, InTheWay(way, range), range * 0.8f, up, 12f, Press with { OnHit = v => Fell(v, 1.3f) });
        return true;
    }

    // --- Frog splash. From high up, down onto everyone below

    private const float HighEnough = 1.5f;
    private static readonly Strike Belly = new(2f, 7f, 24f, 0f, 0.6f) { Poise = 60f, Knockback = 1f, Stun = 1f, Unblockable = true };
    private BodyFlight _splash;

    private bool High => !Grounded && Host.Motor.FreeToAct && Drop > HighEnough;

    private bool Splash()
    {
        if (!High || !Ready("splash") || !Pressed("lucha_dive") || !Self.Spend(16f)) return false;
        Cool("splash", 0.7f);
        float range = 5f * Rules.Reach;
        Combatant under = null;
        float best = range;
        if (Rules.FindTarget)
            foreach (var foe in Host.Foes(30f))
                if (((foe.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f }).Length() is var flat && flat < best && foe.Body.GlobalPosition.Y < Self.Body.GlobalPosition.Y) (under, best) = (foe, flat);
        Leap(_splash, "frog_splash", Host.LookFlat, under, 1.5f, 1.5f, 8f, Belly with { OnHit = v => Fell(v, 1.8f) });
        return true;
    }

    // --- What several of them need

    // Toward someone, or that far ahead
    private void Leap(BodyFlight flight, string clip, Vector3 way, Combatant foe, float range, float up, float most, Strike blow)
    {
        Vector3 to = foe != null ? foe.Body.GlobalPosition - Self.Body.GlobalPosition + Vector3.Up * (foe.Floored > 0f ? 0.2f : 0.9f) : way * range + Vector3.Down * (Host.Motor.FreeToAct && Grounded ? 0f : Mathf.Min(Drop, 4f));
        if (foe != null && Rules.FindTarget) to += (foe.Body.Velocity with { Y = 0f }) * 0.4f;
        if (!flight.Begin(clip, to, up, most, blow, foe)) Host.Say("No room to jump");
    }

    // The nearest one most nearly that way
    private Combatant InTheWay(Vector3 way, float range)
    {
        if (!Rules.FindTarget) return null;
        Combatant best = null;
        float least = 1.1f;
        foreach (var foe in Host.Foes(range + 2f))
        {
            Vector3 to = (foe.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f };
            float off = way.AngleTo(to) + (foe == Host.Target ? -0.5f : 0f);
            if (to.Length() < range && off < least) (best, least) = (foe, off);
        }
        return best;
    }

    // The wall or the ledge the body is at, and which way leads off it
    private bool Wall(out Vector3 away)
    {
        var motor = Host.Motor;
        if (motor.IsOnLedge) { away = motor.LedgeNormal; return true; }
        if (motor.IsWallRunning) { away = motor.WallNormal; return true; }
        away = Vector3.Zero;
        float least = 1.05f;
        for (int i = 0; i < 8; i++)
            if (Area.Ray(Self, Host.Chest, Host.Chest + Self.Facing.Rotated(Vector3.Up, Mathf.Tau * i / 8f) * least, out var at, out var normal, out _) && Mathf.Abs(normal.Y) < 0.35f)
                (away, least) = ((normal with { Y = 0f }).Normalized(), at.DistanceTo(Host.Chest));
        return away != Vector3.Zero;
    }

    // That way, but never back into the wall
    private static Vector3 Off(Vector3 way, Vector3 wall)
    {
        float into = way.Dot(wall);
        return (into >= 0.5f ? way : way - wall * into + wall * 0.7f).Normalized();
    }

    private static void Fell(Combatant foe, float seconds) => (foe.Floored, foe.FaceDown) = (Mathf.Max(foe.Floored, seconds), false);
}
