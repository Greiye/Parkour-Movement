using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// The moves that go through someone's own body: over, down, round and into walls.
public partial class Hold
{
    // Where the hips land, and which way the head then lies, as metres ahead of the holder and to the right. With the button held,
    // the holder goes down with them into Then.
    private sealed record Fall(float Time, float Damage, float Stun, float Floored, Vector2 At, Vector2 Head, float Hump)
    {
        public bool Over { get; init; }                 // backward, round the holder's hips
        public bool FaceDown { get; init; }
        public GroundPosition Then { get; init; }
        public string Clip { get; init; }               // the holder's
    }

    private Dictionary<HoldMove, Fall> _falls;
    private Dictionary<HoldMove, Fall> Falls => _falls ??= new()
    {
        [HoldMove.Suplex] = new(SuplexTime, SuplexDamage, 1.4f, 2.2f, new(-0.95f, 0f), new(1f, 0f), 0f) { Over = true },
        [HoldMove.BellyToBack] = new(SuplexTime, SuplexDamage + 4f, 1.5f, 2.4f, new(-0.95f, 0f), new(1f, 0f), 0f) { Over = true },
        [HoldMove.Spinebuster] = new(0.5f, 20f, 0.9f, 2f, new(1.45f, 0f), new(1f, 0f), 0.35f) { Then = GroundPosition.HalfGuard, Clip = "spinebuster" },
        [HoldMove.RockBottom] = new(0.55f, 24f, 1.1f, 2.2f, new(0.85f, 0.1f), new(0.3f, 0.95f), 0.5f) { Then = GroundPosition.SideControl, Clip = "rock_bottom" },
        [HoldMove.Takeover] = new(0.55f, 20f, 1.1f, 2.2f, new(0.75f, 0f), new(0f, 1f), 0.6f) { Then = GroundPosition.SideControl, Clip = "takeover" },
        [HoldMove.Snapdown] = new(0.35f, 18f, 1f, 1.9f, new(1.35f, 0f), new(-1f, 0f), 0f) { FaceDown = true, Then = GroundPosition.BackControl, Clip = "snapdown" },
        [HoldMove.Tackle] = new(0.4f, 16f, 0.8f, 2f, new(1.5f, 0f), new(1f, 0f), 0.1f) { Then = GroundPosition.FullMount, Clip = "tackle" },
        [HoldMove.Powerbomb] = new(0.95f, 32f, 1.5f, 2.4f, new(1.3f, 0f), new(1f, 0f), 0f) { Then = GroundPosition.FullMount, Clip = "powerbomb" },
        [HoldMove.Hurricanrana] = new(0.55f, 22f, 1.2f, 2f, new(-1.1f, 0f), new(1f, 0f), 0f) { Over = true, Clip = "hurricanrana" },
        [HoldMove.AnklePick] = new(0.4f, 6f, 0.3f, 0f, new(1.35f, 0f), new(1f, 0f), 0f) { Clip = "ankle_pick" },
    };

    private const float DragTime = 0.3f, RamTime = 0.45f, SwingTime = 2.4f, AnkleTilt = 0.49f, Hips = 0.95f, LieHeight = 0.16f;

    public float TimeOf(HoldMove move) => Falls.TryGetValue(move, out var fall) ? fall.Time : move switch { HoldMove.ArmDrag => DragTime, HoldMove.Ram => RamTime, HoldMove.Swing => SwingTime, HoldMove.FaceSmash => SmashTime, _ => LiftTime };
    public string ClipOf(HoldMove move) => Falls.TryGetValue(move, out var fall) ? fall.Clip : move == HoldMove.FaceSmash ? "face_smash" : null;

    public static string NameOf(HoldMove move) => move switch
    {
        HoldMove.BellyToBack => "Belly-to-back throw", HoldMove.Overhead => "Overhead lift", HoldMove.RockBottom => "Rock Bottom", HoldMove.Takeover => "Headlock takeover",
        HoldMove.AnklePick => "Ankle pick", HoldMove.ArmDrag => "Arm drag", HoldMove.Ram => "Ram", HoldMove.Swing => "Giant swing", HoldMove.FaceSmash => "Face smash", _ => move.ToString(),
    };

    public bool Follow { get; set; }                    // go down with them instead of letting go
    public Vector3? Faces => Pressed != Against.None ? _into : Move == HoldMove.Swing ? _out : Ground != GroundPosition.None ? _faces : null;     // where the holder's body points, when not where they look

    private Vector3 _out;           // from the holder to whoever is swung round
    private float _turned;
    private Vector3? _letGo;        // where to, at the next chance
    private readonly Dictionary<Combatant, float> _clipped = new();

    // Lying with the hips here and the head that way. Rolled is 0 face up, 1 face down
    private static Transform3D Lying(Vector3 hips, Vector3 head, float rolled = 0f)
    {
        Vector3 face = Vector3.Up.Rotated(head, Mathf.Pi * rolled);
        return new(new Basis(head.Cross(face), head, face), hips - head * Hips);
    }

    private void Falling(Fall fall)
    {
        Vector3 ahead = Fighter.Facing, right = ahead.Cross(Vector3.Up), floor = Fighter.Body.GlobalPosition;
        Vector3 hips = ahead * fall.At.X + right * fall.At.Y, head = (ahead * fall.Head.X + right * fall.Head.Y).Normalized();
        float t = MoveProgress;
        Transform3D end = Lying(floor + hips + Vector3.Up * LieHeight, head, fall.FaceDown ? 1f : 0f);
        Victim.HeldPose = fall.Over ? Over(ahead, right, t) : Move == HoldMove.Powerbomb ? Bomb(ahead, floor, end, t) : Arc(Standing(ahead, 0.5f, 0f, Behind), end, t * t * (2f - t), fall.Hump);
        Victim.HeldPoseWeight = Move == HoldMove.Powerbomb ? 1f : Mathf.Min(1f, _moveTime / 0.12f);
        Stand(ahead, Behind);
        if (t < 1f) return;

        var victim = Victim;
        if (Move == HoldMove.AnklePick)
        {
            (Move, HeldFor, Behind) = (HoldMove.Front, 0f, false);
            Hurt(victim, fall.Damage, fall.Stun, ahead);
            Landed?.Invoke(Landing.Slam);
            return;
        }
        if (Follow && fall.Then != GroundPosition.None)
        {
            Settle(fall.Then, floor + hips, head);
            Hurt(victim, fall.Damage, fall.Stun, ahead);
            Landed?.Invoke(Landing.Slam);
            return;
        }
        Lay(victim, hips - head * FeetBehind, head, fall.FaceDown);
        Release();
        Hurt(victim, fall.Damage, fall.Stun, hips.Normalized());
        (victim.Floored, victim.FaceDown) = (fall.Floored, fall.FaceDown);
        Landed?.Invoke(fall.Over ? Landing.Suplex : Landing.Slam);
    }

    private const float FeetBehind = 0.75f;     // a body lying down has its own position at the feet

    // Their body from the holder's place to this far off, turned so that lying down there puts the head that way
    private static void Lay(Combatant victim, Vector3 offset, Vector3 head, bool faceDown)
    {
        victim.Body.Rotation = new Vector3(0f, Mathf.Atan2(head.X, head.Z) + (faceDown ? Mathf.Pi : 0f), 0f);
        victim.Body.MoveAndCollide(offset with { Y = 0f });
    }

    private void Hurt(Combatant who, float damage, float stun, Vector3 way, float knockback = 0f, BodyZone[] on = null)
        => who.Take(new HitInfo { Source = Fighter, Direction = way, Damage = Mathf.Round(damage * Fighter.Stats.ThrowPower), Stun = stun, Knockback = knockback, Unblockable = true, On = on ?? Wounds.All });

    // From one pose to another by way of the hips, which rise in the middle
    private static Transform3D Arc(Transform3D from, Transform3D to, float t, float hump)
    {
        Vector3 hip = Vector3.Up * Hips, at = (from * hip).Lerp(to * hip, t) + Vector3.Up * hump * Mathf.Sin(t * Mathf.Pi);
        var turn = new Basis(from.Basis.GetRotationQuaternion().Slerp(to.Basis.GetRotationQuaternion(), t));
        return new(turn, at - turn * hip);
    }

    // Lifted, then round over the holder's hips as they arch backward
    private Transform3D Over(Vector3 ahead, Vector3 right, float t)
    {
        float lift = Mathf.SmoothStep(0f, 0.45f, t), round = Mathf.Pow(Mathf.Clamp((t - 0.3f) / 0.7f, 0f, 1f), 1.4f);
        Vector3 pivot = Fighter.Body.GlobalPosition + Vector3.Up * Mathf.Lerp(0.95f, 0.55f, round);
        Transform3D from = Standing(ahead, Mathf.Lerp(0.5f, 0.38f, lift), 0.25f * lift, Behind);
        var turn = new Basis(right, 2.75f * round);
        return new(turn * from.Basis, pivot + turn * (from.Origin - pivot));
    }

    // Pulled past by one arm, so that the holder ends up at their back with both arms round them
    private void Dragged(Vector3 ahead)
    {
        float t = Mathf.SmoothStep(0f, 1f, MoveProgress);
        var pose = Arc(Standing(ahead, 0.75f, 0f), Standing(ahead, 0.5f, 0f, true), t, 0f);
        Victim.HeldPose = pose with { Origin = pose.Origin + ahead.Cross(Vector3.Up) * 0.35f * Mathf.Sin(t * Mathf.Pi) };
        Victim.HeldPoseWeight = Mathf.Min(1f, _moveTime / 0.1f);
        if (MoveProgress < 1f) return;
        (Move, Part, Behind, HeldFor) = (HoldMove.Front, BodyPart.Torso, true, 0f);
        Jolt(2f);
    }

    // Head first at whatever is in the way. The host moves the holder
    private void Ramming(Vector3 ahead, KinematicCollision3D hit)
    {
        if (hit != null && hit.GetNormal().Y < 0.5f)
        {
            var (victim, other) = (Victim, FighterOf(hit.GetCollider()));
            Release();
            Hurt(victim, other == null ? 20f : 12f, 1.1f, ahead);
            victim.Floored = 1.7f;
            Slump(victim, ahead);
            if (other != null) Hurt(other, 10f, 0.6f, ahead, 7f);
            else Prop.Rammed(hit.GetCollider(), 45f, hit.GetPosition(), ahead);
            Landed?.Invoke(other == null ? Landing.Splat : Landing.Crash);
        }
        else if (MoveProgress >= 1f) Move = HoldMove.Front;
    }

    // Feet in the holder's hands, shoulders on the floor, or off it as they are swung round
    private Transform3D ByTheAnkles(Vector3 way, float tilt)
    {
        Vector3 head = way * Mathf.Cos(tilt) - Vector3.Up * Mathf.Sin(tilt), face = way * Mathf.Sin(tilt) + Vector3.Up * Mathf.Cos(tilt);
        return new(new Basis(head.Cross(face), head, face), Fighter.Body.GlobalPosition + way * 0.5f + Vector3.Up * 0.8f);
    }

    // Round and round, faster and flatter, and anyone near gets their head. Let go of, they leave when they next point the right way
    private void Swinging(float dt)
    {
        float wound = Mathf.Clamp(_moveTime / 1.2f, 0f, 1f), turn = Mathf.Lerp(3f, 9.5f, wound) * dt;
        _turned += turn;
        _out = _out.Rotated(Vector3.Up, turn).Normalized();
        Stand(_out, false);
        Victim.Body.MoveAndCollide(_out * 1.1f);
        Show(ByTheAnkles(_out, Mathf.Lerp(AnkleTilt, 0.04f, Mathf.Min(1f, wound * 2f))), dt * 3f);

        Vector3 from = Fighter.Body.GlobalPosition + Vector3.Up * 0.9f, along = Vector3.Up.Cross(_out);
        var ray = PhysicsRayQueryParameters3D.Create(from, from + _out * 1.9f, 1, new Godot.Collections.Array<Rid> { Fighter.Body.GetRid(), Victim.Body.GetRid() });
        using var met = _moveTime > 0.3f ? Fighter.Body.GetWorld3D().DirectSpaceState.IntersectRay(ray) : null;
        if (met is { Count: > 0 } && !Prop.Rammed(met["collider"].AsGodotObject(), 60f, met["position"].AsVector3(), along))
        {
            var victim = Victim;
            Release();
            Hurt(victim, 12f + 8f * wound, 1f, -_out);
            victim.Floored = 1.8f;
            Slump(victim, _out);
            Landed?.Invoke(Landing.Splat);
            return;
        }
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
        {
            if (node is not Combatant foe || foe == Fighter || foe == Victim || foe.Team == Fighter.Team || !foe.IsAlive) continue;
            Vector3 to = (foe.Body.GlobalPosition - Fighter.Body.GlobalPosition) with { Y = 0f };
            if (to.Length() > 2.1f + foe.Radius || to.Normalized().Dot(_out) < 0.85f || _turned - _clipped.GetValueOrDefault(foe, -10f) < 5f) continue;
            _clipped[foe] = _turned;
            Hurt(foe, 8f + 8f * wound, 0.7f, along, 9f);
            foe.Floored = Mathf.Max(foe.Floored, wound > 0.6f ? 1.4f : 0f);
            Hurt(Victim, 3f, 0f, along);
            Landed?.Invoke(Landing.Crash);
            if (Victim is not { IsAlive: true }) { Release(); return; }
        }
        if (_letGo is null && MoveProgress < 1f) return;
        Vector3 way = _letGo ?? Fighter.Facing;
        if (_out.Dot(way.Normalized()) < 0.8f) return;
        _clipped.Clear();
        Fling(way, 1f + 0.8f * wound, ThrowTime + 0.25f * wound, 2f * wound);
    }
}
