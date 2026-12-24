using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

public partial class AllClassesTest
{
    private HitInfo Blow(float damage, BodyZone on, bool ranged = false)
        => new() { Source = Foe, Direction = (Self.Body.GlobalPosition - Foe.Body.GlobalPosition).Normalized(), Damage = damage, On = [on], Ranged = ranged };

    private async Task Shieldbearer()
    {
        var kit = Kit<ShieldbearerKit>();
        ShieldRules.Reset();

        // Raised, it stops what it is in front of
        await Face(Vector3.Forward * 1.4f);
        Hold("shield_raise");
        await Frames(30);
        Check("LT raises the shield", kit.IsRaised && Self.Guarding && !kit.IsLow, $"raised {kit.IsRaised}");
        var head = Self.Take(Blow(20f, BodyZone.Head));
        Check("High, it stops a blow to the head outright", head == HitResult.Blocked && Self.Health == Self.MaxHealth, $"{head}, {Self.Health}");
        Check("A block costs stamina", Self.Stamina is > 80f and < 95f, $"{Self.Stamina:0}");
        var leg = Self.Take(Blow(10f, BodyZone.LeftLeg));
        Check("High, the legs are open", leg == HitResult.Hit && Self.Health < Self.MaxHealth, $"{leg}, {Self.Health}");
        Self.Restore();
        await Look(-0.5f);
        (head, leg) = (Self.Take(Blow(10f, BodyZone.Head)), Self.Take(Blow(10f, BodyZone.RightLeg)));
        Check("Low, it is the other way round", kit.IsLow && head == HitResult.Hit && leg == HitResult.Blocked, $"low {kit.IsLow}, head {head}, leg {leg}");
        ShieldRules.Aimed = false;
        Self.Restore();
        await Frames(3);
        head = Self.Take(Blow(10f, BodyZone.Head));
        Check("Set to cover everything, it does", head == HitResult.Blocked, $"{head}");
        (ShieldRules.Aimed, ShieldRules.Through) = (true, 0.5f);
        await Look(0f);
        Self.Restore();
        await Frames(3);
        Self.Take(Blow(20f, BodyZone.Torso));
        Check("The damage slider lets half through", Mathf.IsEqualApprox(Self.MaxHealth - Self.Health, 10f), $"{Self.MaxHealth - Self.Health}");
        ShieldRules.Reset();
        Self.Restore();
        Foe.Body.GlobalPosition = Self.Body.GlobalPosition - Self.Facing * 1.4f;
        var behind = Self.Take(Blow(10f, BodyZone.Torso));
        Check("Nothing from behind is stopped", behind == HitResult.Hit, $"{behind}");

        // Just in time
        await Face(Vector3.Forward * 1.4f);
        await Frames(30);
        Hold("shield_raise");
        await Frames(4);
        var perfect = Self.Take(Blow(20f, BodyZone.Torso));
        Check("Raised just in time, it throws them off balance", perfect == HitResult.Evaded && Foe.Stunned > 0f && Foe.Poise < Foe.MostPoise, $"{perfect}, stunned {Foe.Stunned:0.00}, poise {Foe.Poise:0}");
        await Face(Vector3.Forward * 7f);
        await Frames(30);
        Hold("shield_raise");
        await Frames(4);
        Self.Take(Blow(20f, BodyZone.Torso, true));
        await Frames(40);
        Check("A shot raised against just in time goes back", Dealt >= 19f, $"{Dealt}");

        // Bash, rim, charge, slam
        await Face(Vector3.Forward * 1.2f);
        for (int i = 0; i < 3; i++) await Press("shield_bash", 20);
        Check("Three bashes, the last a shove", Dealt is >= 23f and <= 27f && _foe.GlobalPosition.DistanceTo(_player.GlobalPosition) > 1.6f, $"{Dealt}, {_foe.GlobalPosition.DistanceTo(_player.GlobalPosition):0.0} m");
        await Face(Vector3.Forward * 1.2f);
        Hold("shield_raise");
        await Frames(30);
        await Press("shield_bash", 3);
        bool up = kit.IsRaised;
        await Frames(20);
        Check("Bashes from behind the shield", up && Dealt >= 6f, $"raised {up}, {Dealt}");
        await Face(Vector3.Forward * 1.2f);
        await Press("shield_rim", 45);
        Check("Rim strike wears balance down", Dealt >= 19f && Foe.Poise < Foe.MostPoise - 30f, $"{Dealt}, poise {Foe.Poise:0}");
        await Face(Vector3.Forward * 4f);
        await Tap("shield_charge");
        await Frames(4);
        Check("The shield is up in a charge", Self.Guarding && kit.IsWhole, $"{Self.Guarding}");
        await Frames(28);
        Check("A charge knocks them down", Dealt >= 11f && Foe.Floored > 0f, $"{Dealt}, floored {Foe.Floored:0.0}");
        await Press("shield_charge", 20);
        Check("Says when the charge is back", Classes.Notice.StartsWith("Charge again"), Classes.Notice);
        await Face(Vector3.Forward * 4.5f);
        await Frames(260);
        _player.Velocity = Vector3.Up * 6f;
        await Frames(12);
        bool air = !_player.IsOnFloor();
        await Press("shield_charge", 45);
        Check("In the air it is a dive", air && Dealt >= 11f, $"air {air}, {Dealt}");
        await Face(Vector3.Forward * 1.8f);
        await Press("shield_slam", 35);
        Check("Slam shakes whoever is near", Dealt is >= 9f and <= 11f && Foe.Stunned + Foe.Staggered >= 0f && Foe.Poise < Foe.MostPoise - 20f, $"{Dealt}, poise {Foe.Poise:0}");

        // Thrown: there and back
        await Face(Vector3.Forward * 8f);
        await Press("shield_throw", 3);
        Check("Out of the hand", !kit.HasShield && kit.Prop == KitProp.None && kit.Label(PadSlot.RT) == "Call it back", kit.Label(PadSlot.RT));
        Hold("shield_raise");
        await Frames(14);
        Check("No shield, no block, and it says so", !Self.Guarding && Classes.Notice.StartsWith("The shield is out"), Classes.Notice);
        Input.ActionRelease("shield_raise");
        bool back = await Until(() => kit.HasShield, 150);
        Check("Hits and comes back by itself", back && Dealt is >= 13f and <= 23f, $"back {back}, {Dealt}");

        var more = new[] { new Vector3(3f, 0f, -11f), new Vector3(-2f, 0f, -13f) }.Select(o => new CombatDummy { Position = Open + o }).ToArray();
        await Face(Vector3.Forward * 8f);
        foreach (var one in more) _scene.AddChild(one);
        await Frames(5);
        await Press("shield_throw", 1);
        var flying = kit.Thrown;
        int struck = 0;
        await Until(() => { if (IsInstanceValid(flying)) struck = flying.Struck; return kit.HasShield; }, 240);
        Check("Glances from one to the next", more.All(d => d.Combatant.Health < d.Combatant.MaxHealth) && kit.HasShield, $"struck {struck}, {string.Join(" ", more.Select(d => d.Combatant.Health))}");
        foreach (var one in more) one.QueueFree();

        // Called back early, off a wall, dropped, picked up
        await Away();
        await Place(Open);
        await Press("shield_throw", 12);
        float far = kit.Thrown?.GlobalPosition.DistanceTo(_player.GlobalPosition) ?? 0f;
        await Tap("shield_throw");
        await Frames(2);
        bool called = kit.Thrown is { IsReturning: true };
        await Press("shield_throw", 14);
        Check("RT calls it back early", called && far > 2f, $"{far:0.0} m, returning {called}");
        Check("And says it is coming", kit.HasShield || Classes.Notice.StartsWith("The shield is on its way"), Classes.Notice);
        await Until(() => kit.HasShield, 120);
        await Place(new Vector3(26f, 0.05f, 8f), -Mathf.Pi / 2f);
        await Look(0.05f);
        await Press("shield_throw", 1);
        back = await Until(() => kit.HasShield, 240);
        Check("Comes back off a wall", back, $"{back}");
        ShieldRules.ComesBack = false;
        await Place(Open);
        await Look(-0.1f);
        await Press("shield_throw", 1);
        bool down = await Until(() => kit.Thrown is { IsDown: true }, 200);
        await Frames(60);
        Vector3 lies = kit.Thrown?.GlobalPosition ?? Vector3.Zero;
        Check("Set not to return, it lies where it fell", down && !kit.HasShield && lies.Y < 0.4f, $"{lies}");
        await Place(lies with { Y = 0.05f });
        Check("Walking over it picks it up", await Until(() => kit.HasShield, 20), $"{kit.HasShield}");
        await Place(Open);
        await Press("shield_throw", 1);
        await Until(() => kit.Thrown is { IsDown: true }, 200);
        await Press("shield_throw", 1);
        Check("Or RT calls it", await Until(() => kit.HasShield, 200), $"{kit.HasShield}");
        ShieldRules.Reset();

        // In the middle of parkour
        await WallRunAt("shield_throw", 9f);
        Check("Throws out of a wall run", Dealt >= 13f && _wasRunning, $"{Dealt}, running {_wasRunning}");
        await Until(() => kit.HasShield, 200);
        await SlideAt("shield_throw", 5f);
        Check("Throws out of a slide", Dealt >= 13f && _wasRunning, $"{Dealt}, sliding {_wasRunning}");
        await Until(() => kit.HasShield, 200);
        await Press("shield_throw", 5);
        var gone = kit.Thrown;
        _player.UseClass("Fighter");
        await Frames(3);
        Check("Another class leaves nothing behind", !IsInstanceValid(gone) && Self.Covers == null && Self.Leak == CombatRules.BlockedDamage, $"{IsInstanceValid(gone)}");
    }
}
