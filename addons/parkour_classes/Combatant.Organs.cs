using System;
using Godot;

namespace ParkourClasses;

// What goes on under the skin of a fighter, and the small targets on it: where they are, and what a hit on one does.
public partial class Combatant
{
    public Organs Organs { get; } = new();
    public SmallTargets Parts { get; } = new();

    public bool HasOrgans => Wounds.Enabled && !Endless && (IsPlayer ? Organs.Rules.Player : Organs.Rules.Enemies);
    public bool HasSmall => Wounds.Enabled && !Endless && SmallTargets.Rules.Any;
    public bool Bleeding => Wounds.Bleeding || (HasOrgans && Organs.Bleeding);
    public bool GravelyWounded { get; private set; }        // what would have been the end of a player who isn't to die of it
    public const float GraveHealth = 0.1f;
    public bool Silenced => HasSmall && SmallTargets.Rules.Silence && Parts.Silenced;

    // The latest of these, for a moment after it happened, and an event for each
    public string Ailment { get; private set; } = "";
    private float _ailing;
    public event Action<string> Ailed;
    private void Ail(string what) { (Ailment, _ailing) = (what, 2.5f); Ailed?.Invoke(what); }

    // Bent over a wound inside, 0 to 1, and more with each cough
    public float Doubled => HasOrgans && Organs.Hurt && !OffLegs ? Organs.Fold * 0.6f + Organs.Cough * 0.4f : 0f;

    // Wounds and what is under them, the worst first
    public string Summary()
    {
        var bits = new System.Collections.Generic.List<string>();
        if (HasOrgans) for (int worst = 2; worst > 0; worst--) for (int i = 0; i < Organs.Count; i++) if (Organs.State(i) == worst) bits.Add($"{Organs.Plan.Zones[i].Name} {(worst == 2 ? "ruptured" : Organs.Bruised(i) ? "bruised" : "damaged")}");
        if (HasOrgans && Organs.CrackedRib) bits.Add("rib cracked");
        if (HasSmall) for (var part = Small.LeftHand; part <= Small.Jaw; part++) if (Parts.Out(part)) bits.Add($"{SmallTargets.Name(part)} {SmallTargets.Word(part, Parts.Gone(part))}");
        if (Wounds.Summary() is { Length: > 0 } rest) bits.Add(char.ToLower(rest[0]) + rest[1..]);
        string all = string.Join(", ", bits);
        return all == "" ? "" : char.ToUpper(all[0]) + all[1..];
    }

    internal float HurtPace => Statuses.Pace * Wounds.Pace * (HasOrgans ? Organs.Pace : 1f) * (HasSmall ? Parts.Pace : 1f) * (Dazed > 0f ? DazedPace : 1f);
    private int LegsGone { get { int n = 0; foreach (var leg in Wounds.Legs) if (Wounds.Broken(leg) || (HasSmall && Parts.Useless(leg))) n++; return n; } }

    // How much of what is out there it sees: 1 with both eyes, 0 with none
    public float Sight => !HasSmall ? 1f : 1f - 0.5f * Parts.BlindEyes;

    // --- where the small ones are

    private Skeleton3D _bones;
    private BoneAttachment3D[] _ends;       // hands, feet, head
    private readonly Vector3[] _inHead = new Vector3[3];
    private int _posed;

    // Call it once the model is in place. For Mixamo-style humanoids
    public void Follow(Skeleton3D skeleton)
    {
        _bones = skeleton;
        skeleton.RestUpdated += () => _posed = 0;       // another body: measured again
        string[] names = ["LeftHand", "RightHand", "LeftFoot", "RightFoot", "Head"];
        _ends = new BoneAttachment3D[names.Length];
        for (int n = 0; n < names.Length; n++)
            for (int i = 0; i < skeleton.GetBoneCount(); i++)
                if (skeleton.GetBoneName(i).EndsWith(names[n])) { skeleton.AddChild(_ends[n] = new BoneAttachment3D { BoneName = skeleton.GetBoneName(i) }); break; }
        if (Array.Exists(_ends, e => e == null)) _ends = null;
    }

    // Eyes and jaw from the head bone, reckoned once from how the body stands at rest
    private void Measure()
    {
        if (_ends == null || _posed > 3 || ++_posed != 3) return;
        var rest = _bones.GetBoneGlobalRest(_bones.FindBone(_ends[4].BoneName));
        // The model faces its own +Z
        float tall = Size / _bones.GlobalBasis.Scale.Y;
        Vector3[] at = [new(0.032f, 1.665f, 0.095f), new(-0.032f, 1.665f, 0.095f), new(0f, 1.575f, 0.09f)];
        // Measured on the soldier's head, from its joint to its crown. Another head has them as far up its own
        const float joint = 1.599f, crown = 1.801f;
        int top = -1;
        for (int i = 0; i < _bones.GetBoneCount(); i++) if (_bones.GetBoneName(i).EndsWith("HeadTop_End")) top = i;
        float high = top < 0 ? crown * tall : _bones.GetBoneGlobalRest(top).Origin.Y, low = top < 0 ? joint * tall : rest.Origin.Y;
        for (int i = 0; i < 3; i++) _inHead[i] = rest.AffineInverse() * ((at[i] * tall) with { Y = low + (at[i].Y - joint) / (crown - joint) * (high - low) });
    }

    public Vector3 PointOn(Small part)
    {
        if (_ends != null && _posed >= 3 && HeldPoseWeight <= 0.5f)
        {
            if (part >= Small.LeftEye) return _ends[4].GlobalTransform * _inHead[part - Small.LeftEye];
            var end = _ends[(int)part].GlobalTransform;
            return end.Origin + end.Basis.Y.Normalized() * 0.07f * Size;
        }
        return Frame() * (part switch
        {
            Small.LeftHand => new(-0.3f, 0.92f, -0.05f), Small.RightHand => new(0.3f, 0.92f, -0.05f), Small.LeftFoot => new(-0.12f, 0.06f, -0.08f), Small.RightFoot => new(0.12f, 0.06f, -0.08f),
            Small.LeftEye => new(-0.032f, 1.665f, -0.095f), Small.RightEye => new(0.032f, 1.665f, -0.095f), _ => new Vector3(0f, 1.575f, -0.09f),
        });
    }

    public Vector3 WeaponPoint => Sword is { Drawn: true } blade ? blade.On(0.3f) : PointOn(Small.RightHand) + (Facing * 0.13f + Vector3.Up * 0.08f) * Size;

    // The mark there, or the middle of the part. Of the eyes, the one nearer to whoever asks
    public Vector3 PointOn(BodyZone zone, AimSpot spot, Vector3? seenFrom = null)
    {
        if (spot == AimSpot.Weapon) return ClassController.HasWeapon(this) ? WeaponPoint : PointOn(Small.RightHand);
        if (spot == AimSpot.Belly) return Frame() * new Vector3(0f, 1.03f, 0f);
        bool left = spot == AimSpot.Eyes && seenFrom is { } eye && eye.DistanceSquaredTo(PointOn(Small.LeftEye)) < eye.DistanceSquaredTo(PointOn(Small.RightEye));
        return SmallTargets.On(zone, spot, left) is { } part ? PointOn(part) : PointOn(zone);
    }

    // For who aims at nothing in particular: anywhere on that part, or now and then at a small one
    public (Vector3 At, AimSpot Spot) AnyMark(BodyZone zone)
    {
        if (HasSmall && SmallTargets.Pick() is var (part, spot)) return (PointOn(part, spot), spot);
        if (zone != BodyZone.Torso || !HasOrgans) return (PointOn(zone), AimSpot.Middle);
        return (Frame() * new Vector3((Organs.Roll() - 0.5f) * 0.24f, 0.95f + Organs.Roll() * 0.45f, 0f), AimSpot.Middle);
    }

    // Where to put it for that mark. With organs in there the torso has a chest and a belly, not one middle
    public Vector3 MarkOn(BodyZone zone, AimSpot spot, Vector3 from)
        => zone == BodyZone.Torso && spot == AimSpot.Middle && HasOrgans ? Frame() * new Vector3(0f, 1.27f, 0f) : PointOn(zone, spot, from);
    internal Vector3 Across(Vector2 off) => Frame().Basis * new Vector3(off.X, off.Y, 0f);

    private static float Reach(Small part) => part switch { Small.LeftHand or Small.RightHand => 0.075f, Small.LeftFoot or Small.RightFoot => 0.095f, Small.Jaw => 0.045f, _ => 0.03f };

    // What a shot along this line meets first of those, if any. Weapon: the weapon itself
    private (Small? Part, bool Weapon) Meets(Vector3 at, Vector3 way)
    {
        Vector3 middle = Area.Middle(this);
        float axis = (middle - at).Dot(way), first = float.MaxValue;
        (Small?, bool) found = default;
        void Try(Vector3 mark, float reach, Small? part, bool weapon)
        {
            float along = (mark - at).Dot(way);
            // Past the middle of them, the body itself is in the way, unless the line goes by it
            if ((along > axis + 0.05f && Mathf.Abs(mark.Y - middle.Y) < 0.5f * Size && ((mark - middle) with { Y = 0f }).Cross(way).Length() < 0.17f * Size) || along < -1.2f || along >= first || (at + way * along).DistanceTo(mark) > reach * SmallTargets.Rules.Size * Size) return;     // behind the body
            (first, found) = (along, (part, weapon));
        }
        if (SmallTargets.Rules.Disarm && ClassController.HasWeapon(this)) Try(WeaponPoint, 0.06f, null, true);
        for (var part = Small.LeftHand; part <= Small.Jaw; part++)
        {
            if (part >= Small.LeftEye && way.Dot(Facing) > -0.3f && Floored <= 0f) break;       // not from behind
            Try(PointOn(part), Reach(part), part, false);
        }
        // What is held is in front of the hand from most sides: whichever the line goes nearer to
        float Off(Vector3 mark) => (at + way * (mark - at).Dot(way)).DistanceTo(mark);
        if (found.Item2 && Off(PointOn(Small.RightHand)) < Mathf.Min(Off(WeaponPoint) + 0.005f, Reach(Small.RightHand) * SmallTargets.Rules.Size * Size)) found = (Small.RightHand, false);
        return found;
    }

    // Before the damage is dealt: the small target it lands on, and so the part of the body, if it does
    private (Small? Part, bool Weapon) Finds(HitInfo hit)
    {
        if (!HasSmall || hit.At is not { } at) return default;
        Vector3 way = (hit.Path ?? hit.Direction).Normalized();
        if (hit.Spot is not { } spot) return hit.Path == null ? default : Meets(at, way);
        if (spot is AimSpot.Middle or AimSpot.Belly) return default;
        // Called, and it only has to come close. A blow with the hands does; a shot may have been dodged
        bool Near(Vector3 mark, float reach) => !hit.Ranged || (at + way * (mark - at).Dot(way)).DistanceTo(mark) < Mathf.Max(0.09f, reach * SmallTargets.Rules.Size * 1.2f) * Size;
        if (spot == AimSpot.Weapon && SmallTargets.Rules.Disarm && ClassController.HasWeapon(this) && Near(WeaponPoint, 0.06f)) return (null, true);
        Small? best = null;
        float closest = float.MaxValue;
        foreach (var part in SmallTargets.Those(spot))
        {
            Vector3 mark = PointOn(part);
            float off = mark.DistanceTo(at + way * (mark - at).Dot(way));
            if (off < closest && Near(mark, Reach(part))) (best, closest) = (part, off);
        }
        return (best, false);
    }

    private void HitSmall((Small? Part, bool Weapon) on, HitInfo hit)
    {
        bool hard = hit.Damage >= SmallTargets.HardDamage || hit.Poise >= SmallTargets.HardPoise;
        if (on.Part is { } part) Parts.Hit(part, hard);
        if (!IsAlive || !SmallTargets.Rules.Disarm || HeldBy != null || !(on.Weapon || on.Part == Small.RightHand)) return;
        if (on.Weapon && !hard)
        {
            // Only knocked aside
            Exposed = Mathf.Max(Exposed, 0.7f);
            Guarding = false;
            return;
        }
        if (!ClassController.HasWeapon(this) || Organs.Roll() >= LooseWeapon.Drops.Grip) return;
        if (ClassController.KnockLoose(this) is { } what && hit.Source is { } by) ClassController.Of(by)?.Say($"Disarmed: {what}");
    }

    // --- under the skin

    // That point in the body's own space. The brain and the neck are where the head is, which nods and turns
    private Vector3 Within(Vector3 at, bool head)
    {
        var body = Frame().AffineInverse();
        Vector3 into = body * at;
        if (body * ((PointOn(Small.LeftEye) + PointOn(Small.RightEye)) * 0.5f) - new Vector3(0f, 1.665f, -0.095f) is var nod && nod.Length() < 0.35f && (head || (into.Y > 1.4f && Mathf.Abs(into.X - nod.X) < 0.06f && into.Y - nod.Y > 1.47f))) into -= nod;
        return into;
    }

    // During a blow: true when it was the end of them there and then
    private void Pierce(HitInfo hit)
    {
        if (!HasOrgans || hit.Depth <= 0f || hit.At is not { } at) return;
        var body = Frame().AffineInverse();
        Vector3 way = body.Basis * (hit.Path ?? hit.Direction);
        if (way.LengthSquared() < 0.0001f) return;
        Vector3 into = Within(at, LastHit == BodyZone.Head);
        var worse = Organs.Hit(into, way.Normalized(), hit.Depth, out int ends);
        float much = Organs.Rules.Penalty;
        foreach (int i in worse) Suffer(i);
        Stamina = Mathf.Min(Stamina, FullStamina);
        if (ends >= 0 && !hit.NeverKills) GivesOut(ends, false);
        else if (!IsAlive && worse.Count > 0) Organs.TellKilled(this, worse[^1]);
    }

    private void Suffer(int i)
    {
        var e = Organs.Effect(i);
        float much = Organs.Rules.Penalty;
        Stunned = Mathf.Max(Stunned, Mathf.Max(e.Stun, e.Floor) * much);
        Floored = Mathf.Max(Floored, e.Floor * much);
        if (e.Sleep > 0f) Asleep = Mathf.Max(Asleep, e.Sleep * much);
        Breathless = Mathf.Max(Breathless, e.Winds * much);
        if (e.Cut > 0 && !Organs.Bruised(i)) Wounds.Open(i == 0 || Organs.Plan.Zones[i].Middle.Y > 1.47f ? BodyZone.Head : BodyZone.Torso, e.Cut);
        if (e.Stun > 0f || e.Floor > 0f || e.Sleep > 0f) Guarding = false;
    }

    // --- blunt blows

    public const float WindedShare = 0.5f, WindPerForce = 1.2f;       // of the health while there is breath to lose instead, and the stamina that takes
    public const float Winding = 8f, Bruising = 10f, Concussing = 15f, Cracking = 18f, Felling = 24f;       // force. Cracking breaks a rib, and ruptures what is hurt already
    public const float WindedFor = 2.5f, DazedFor = 4f, OutFor = 3f, DazedPace = 0.8f, DazedGrip = 0.45f;   // seconds; shares
    private const float RibsFrom = 1.17f, IntoLung = 0.25f;         // metres up; the chance that a rib that is cracked already goes in
    public float Dazed { get; private set; }        // seconds left of a blow to the head: slow, and nothing held steady

    private float Force(HitInfo hit, float damage, BodyZone[] on) => on.Length == 1 ? damage * hit.Crush * ThroughArmor(on, true) / Mathf.Max(0.1f, Weight) : 0f;

    private void Batter(HitInfo hit, float force, BodyZone[] on)
    {
        float much = Organs.Rules.Penalty;
        if (on[0] == BodyZone.Head)
        {
            if (!HasOrgans || force < Concussing) return;
            bool first = Dazed <= 0f;
            Dazed = Mathf.Max(Dazed, DazedFor * much);
            if (force >= Felling) { Asleep = Mathf.Max(Asleep, OutFor * much); Guarding = false; Ail("Knocked out"); }
            else if (first) Ail("Dazed");
            return;
        }
        if (on[0] != BodyZone.Torso) return;
        if (force >= Winding) Breathless = Mathf.Max(Breathless, WindedFor * much);
        if (!HasOrgans || force < Bruising) return;
        var body = Frame().AffineInverse();
        Vector3 way = ((body.Basis * hit.Direction) with { Y = 0f }).Normalized();
        if (way == Vector3.Zero) return;
        // A blow that touched nowhere in particular: a punch is to the side it went for, the rest to the pit of the stomach or a kick to the ribs
        Vector3 at = hit.At is { } met ? body * met : new(hit.Boxing ? 0.07f * (LastBoxZone == BoxZone.LowerTorsoLeft ? -1f : 1f) : 0f, hit.Kick ? 1.2f : 1.12f, 0f);
        if (Organs.Batter(at, way, force >= Cracking) is >= 0 and var organ) Suffer(organ);
        if (force >= Cracking && at.Y is >= RibsFrom and < 1.47f) Organs.CrackRib(at.X < 0f, IntoLung, out organ);
        Stamina = Mathf.Min(Stamina, FullStamina);
    }

    // An organ that nobody lives without. tell: say that it was the end, for when no blow of this moment will
    private void GivesOut(int organ, bool tell)
    {
        if (!IsAlive) return;
        if (IsPlayer && !Organs.Rules.Lethal)
        {
            GravelyWounded = true;
            Health = Mathf.Max(1f, Mathf.Min(Health, MaxHealth * GraveHealth));
            (Floored, Stunned) = (Mathf.Max(Floored, 1.6f), Mathf.Max(Stunned, 1.6f));
            Guarding = false;
            Grave?.Invoke();
            return;
        }
        Health = Least;
        if (IsAlive) { Unbalance(Poise, 0.8f); return; }        // too tough for that
        Organs.TellKilled(this, organ);
        if (tell) { Guarding = false; Falls(); Died?.Invoke(); }
    }
    public event Action Grave;

    private void TickOrgans(float dt)
    {
        Measure();
        Parts.Tick(dt);
        if (Ailment != "" && (_ailing -= dt) <= 0f) Ailment = "";
        if (!IsAlive || !HasOrgans) return;
        float lost = Organs.Tick(dt, IsPlayer ? Organs.Rules.PlayerBleed : Organs.Rules.EnemyBleed, out int gives) * MaxHealth;
        if (gives >= 0) { GivesOut(gives, true); return; }
        if (lost <= 0f) return;
        if (IsPlayer && !Organs.Rules.Lethal && Health - lost < MaxHealth * GraveHealth * 0.5f) { if (!GravelyWounded) GivesOut(Organs.Worst(), false); return; }
        int from = Organs.Worst();
        Lose(lost);
        if (!IsAlive) Organs.TellKilled(this, from);
    }

    // Back to health bit by bit, for a host that lets that happen
    public void Mend(float dt)
    {
        Wounds.Mend(dt);
        Organs.Mend(dt);
        Parts.Mend(dt);
        if (Health > MaxHealth * GraveHealth * 2f) GravelyWounded = false;
    }

    // With a health kit. splint: all it does is stop the bleeding and hold what is broken
    public void Dress(bool splint)
    {
        Wounds.Dress(splint);
        Organs.Dress(splint);
        Parts.Dress(splint);
        GravelyWounded = false;
    }

    public void HealInside() { Organs.Reset(); Parts.Reset(); GravelyWounded = false; }
}
