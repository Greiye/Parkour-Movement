using System;
using Godot;

namespace ParkourClasses;

// Joint locks and chokes: put on from a hold, and kept on until something gives. A broken limb leaves the holder where they were, free to
// go on to the next. A choke or a twisted neck ends it.
public partial class Hold
{
    [Export] public float LockedEscape { get; set; } = 0.45f;       // how much slower they get out of one

    public Submission Locked { get; private set; }
    public BodyZone LockedLimb { get; private set; }
    public float LockTime => Locked == null ? 0f : Mathf.Max(0.05f, Locked.Seconds * Wounds.Rules.LockTime * Mathf.Sqrt(Mathf.Max(Victim.Weight, 0.25f)));
    public float LockProgress => Locked == null ? 0f : Mathf.Clamp(_locked / LockTime, 0f, 1f);

    public event Action<Submission> LockedOn;
    public event Action<Submission, Combatant, BodyZone> Snapped;   // a limb of theirs
    public event Action<Submission, Combatant> Finished;            // out cold, or worse

    private float _locked;

    // The limb it would take: the one on the holder's side, or else the other. Null when neither is left
    public BodyZone? LimbFor(Submission what)
    {
        if (Victim == null || what.On.Length == 0) return null;
        float left = _side * (_rolled > 0.5f ? -1f : 1f);
        int near = Ground != GroundPosition.None && left > 0f ? 0 : 1;
        foreach (int i in new[] { near, 1 - near }) if (!Victim.Wounds.Broken(what.On[i])) return what.On[i];
        return null;
    }

    // "" when it can be put on now
    public string WhyNoLock(Submission what) => Victim == null ? "Nobody held" : !what.Fits(this) ? $"No {what.Name.ToLower()} from here"
        : what.On.Length > 0 && LimbFor(what) == null ? $"Both {(what.On == Wounds.Legs ? "legs" : "arms")} are broken already" : "";

    public bool Lock(Submission what)
    {
        if (Locked != null || IsBusy || Move != HoldMove.Front || WhyNoLock(what) != "") return false;
        var limb = LimbFor(what) ?? BodyZone.Head;
        Unpress();
        Pinning = false;
        if (what.Standing && Part == BodyPart.Ankles) PullDown(GroundPosition.HalfGuard);
        if (what.Turns) (Behind, _tip, _tipping, Victim.Lean) = (true, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        if (Ground != GroundPosition.None && what.On.Length > 0) _side = (limb is BodyZone.LeftArm or BodyZone.LeftLeg ? 1f : -1f) * (_rolled > 0.5f ? -1f : 1f);
        (Locked, LockedLimb, _locked) = (what, limb, 0f);
        LockedOn?.Invoke(what);
        return true;
    }

    // Lets the pressure off and keeps the hold
    public void Unlock()
    {
        if (Locked is not { } was) return;
        (Locked, _locked) = (null, 0f);
        if (Victim != null && was.Turns) (Part, Behind, HeldFor, _where) = (BodyPart.Torso, true, 0f, null);
    }

    // Down onto the floor with whoever is held, and there at once
    public void PullDown(GroundPosition place)
    {
        if (Victim == null || Ground != GroundPosition.None) return;
        Vector3 head = Part == BodyPart.Ankles && _toward.LengthSquared() > 0.5f ? _toward : Fighter.Facing;
        var pose = Victim.HeldPoseWeight > 0f ? Victim.HeldPose : Standing(head, 0.6f, 0f);
        Settle(place, Fighter.Body.GlobalPosition + head * 0.95f, head);
        (Victim.HeldPose, _settle) = (pose, 0f);
    }

    // True once there is nothing more to do this frame
    private bool Squeeze(float dt)
    {
        if (EscapeTime != EscapeTime.Never)
        {
            Fighter.Stamina = Mathf.Max(0f, Fighter.Stamina - Locked.Stamina * Fighter.Stats.StaminaCost * dt);
            if (Fighter.Stamina <= 0f) { Unlock(); return false; }
        }
        Fighter.Resting = false;
        if ((_locked += dt) < LockTime) return false;
        var (what, victim, limb) = (Locked, Victim, LockedLimb);
        Unlock();
        if (what.Ends == LockEnd.Break)
        {
            bool up = Ground == GroundPosition.None;
            if (up) Release();
            victim.Wounds.Break(limb);
            Hurt(victim, what.Damage, up ? 0.9f : 0f, Fighter.Facing, 0f, [limb]);
            Jolt(2.5f);
            Snapped?.Invoke(what, victim, limb);
            return up || !victim.IsAlive;
        }
        bool standing = Ground == GroundPosition.None;
        victim.FaceDown = Ground == GroundPosition.BackControl;
        Release();
        if (standing) victim.HeldPoseWeight = 0f;       // and down from there on their own
        victim.PassOut(new HitInfo { Source = Fighter, Direction = Fighter.Facing, Unblockable = true, On = [BodyZone.Head] });
        Finished?.Invoke(what, victim);
        return true;
    }

    // Standing, close in, with the one held turned as the lock wants them
    private void StandLocked(Vector3 ahead, float dt)
    {
        (_where, _pull, _toward) = (null, Vector3.Zero, ahead);
        Stand(ahead, Behind);
        Victim.Body.MoveAndCollide(ahead * (Fighter.Radius + Victim.Radius - 0.15f));
        Show(Standing(ahead, Locked.Apart, 0f, Behind), dt);
    }

    private string LockedClip => Locked.On.Length == 0 ? Locked.Held : $"{Locked.Held}_{(LockedLimb is BodyZone.LeftArm or BodyZone.LeftLeg ? "left" : "right")}";
}
