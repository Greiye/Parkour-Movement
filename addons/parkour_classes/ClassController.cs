using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Decides whether the pad means parkour or combat, and hands it to the current class.
// R3 locks on and draws weapons. While the body is busy with a parkour move, the buttons are always parkour's.
[GlobalClass]
public partial class ClassController : Node
{
    public const string Unused = "class_unused", LockAction = "shared_lock";

    [Export] public float LockRange { get; set; } = 18f;
    [Export] public float NextTargetRange { get; set; } = 12f;
    [Export] public float StandDownTime { get; set; }               // seconds of quiet before weapons go away by themselves, 0 for never
    [Export] public bool FlickTargets { get; set; } = true;         // the right stick changes target while locked on
    [Export] public StringName LookLeftAction { get; set; } = "look_left";
    [Export] public StringName LookRightAction { get; set; } = "look_right";

    [Export] public EscapeTime EscapeTime { get; set; } = EscapeTime.Normal;    // for whoever the Grappler holds
    public float AimPitch { get; set; }                             // radians up, where the camera looks. Set by the host
    public bool Running { get; set; }                               // at a sprint. Likewise

    public ParkourMotor Motor { get; set; }
    public Combatant Self { get; set; }
    public Striker Striker { get; set; }
    public ParkourWeapons.ParkourWeapons Weapons { get; set; }      // optional
    public Shover Shover { get; set; }                              // likewise
    public VirtualPad Pad { get; set; }                             // whose buttons these are when it isn't the player: an enemy's. Null reads the real pad

    public ClassKit Kit { get; private set; }
    public bool InCombat { get; private set; }
    public bool KitHasButtons { get; private set; }
    public bool KitListens => KitHasButtons || (TriggersLive && Kit is { KeepsButtons: true });
    public bool TriggersLive { get; private set; }                  // the kit's triggers work even in the middle of a parkour move
    public bool Sprinting { get; set; }                             // told by the host. The dodge button then slides
    public Combatant Target { get; private set; }

    private const float SoftLanding = 6f;   // m/s: a jump on the level lands at 5

    public event Action StanceChanged;
    public event Action<string, Vector3, float, float> Heard;       // a sound the kit makes: which, where, decibels, pitch
    public event Action<string, float> Performed;                   // an animation that isn't a strike's: which, and for how long
    public void Perform(string clip, float seconds) => Performed?.Invoke(clip, seconds);
    public void Sound(string name, Vector3 at, float volume = 0f, float pitch = 1f) => Heard?.Invoke(name, at, volume, pitch);


    private readonly record struct ButtonNames(StringName Jump, StringName Dash, StringName Slide, StringName Flip, StringName Freerun, StringName Prone, StringName Ragdoll,
        StringName Attack, StringName Aim, StringName Pistol, StringName Knife, StringName Hammer, StringName Next);
    private ButtonNames _names;
    public StringName JumpAction => _names.Jump;                    // the player's own, whoever has it just now
    private MoveSet _moves;
    private Godot.Collections.Array<Maneuver> _alsoAllow;
    private int _rating;
    // Agility without a class, which comes back when one is put down
    public int PlainAgility { get => _rating; set => _rating = value; }
    private (float Skid, float PerSpeed, float Start) _feet;
    private float _quiet, _recover, _fall, _landed;
    private bool _flicked, _stepsIn;

    // Why the last press came to nothing, or what it picked, for the screen
    public string Notice => _noticeLeft > 0f ? _notice : "";
    private string _notice = "";
    private float _noticeLeft;
    public void Say(string text) => (_notice, _noticeLeft) = (text, 1.4f);

    // LT and RT, and X where parkour has no use for it, draw weapons and act in the same press. The rest are parkour's until then
    public PropHands Props { get; set; }                    // optional: hands that pick up what stands about
    public Func<PadSlot, bool> Taken { get; set; }          // slots that something else answers to, such as a prop in the hands
    public bool DrawsAndActs(PadSlot slot) => !InCombat && Kit != null && Taken?.Invoke(slot) != true && slot is PadSlot.LT or PadSlot.RT or PadSlot.X && Able && !Limp && (Upright || (Kit.TriggersInMotion && slot != PadSlot.X));
    private bool Upright => Motor.FreeToAct || Motor.IsRolling || Motor.IsDashing;
    private bool Limp => Motor.IsLimbClimbing || Motor.IsRagdolling || Motor.IsFallen;
    // R3 finds nobody to lock on to, so it puts weapons away
    public bool LockPutsAway => InCombat && (Target != null || Nearest(LockRange) == null);

    private bool Able => Self.IsAlive && Self.Stunned <= 0f && Self.HeldBy == null;
    public bool CanAct => KitHasButtons && Able && Motor.FreeToAct && !Striker.IsBusy && _recover <= 0f && !Sword.IsBusy && Disarmed <= 0f;
    public bool CanDodge => KitHasButtons && Able && !Self.Crawling && Sword.State is not (SwordState.Swing or SwordState.Bounce or SwordState.Bound) && Motor.FreeToAct && _recover <= 0f && (!Striker.IsBusy || Striker.HasLanded || CombatTempo.Cancellable(Striker.Current));   // a dodge gives up a melee wind-up, or the sword's, before it lands

    // An attack out of a wall run, a slide, a hang
    public bool CanActMoving => TriggersLive && !Motor.FreeToAct && !Striker.IsBusy && _recover <= 0f && Disarmed <= 0f;

    public bool BlocksJump => Self.Stunned > 0f || Self.Crawling || Self.Rooted > 0f || Self.Wounds.LegsHurt == 2 || Self.HeldBy != null || Sword.Other != null || (Kit?.BlocksJump ?? false) || (Pad == null && FacesView);      // the player doesn't hop about in a fight
    public float MoveScale => !Able ? 0f : Kit == null ? (Shover?.MoveScale ?? 1f) * Self.Wounds.Pace
        : Self.Pace * (Shover?.MoveScale ?? 1f) * Kit.Definition.SpeedScale * (InCombat ? Kit.MoveScale : 1f) * (Avoiding != Avoid.None ? 0f : Striker.IsBusy && !Striker.HasLanded && CombatTempo.Weight > 0f ? 0.5f : Striker.IsBusy || _recover > 0f ? 0.35f : 1f) * (Self.Guarding ? 0.5f : 1f) * SwordPace;

    // How quickly the feet change speed. The host multiplies its ground acceleration by it.
    public float Grip => 1f / (Self.Weight * Self.Weight);

    // The body faces where the camera looks, or the target, rather than where it walks
    public bool FacesView => InCombat && KitHasButtons;

    // Turned toward the target by the lock. Someone in your own arms is in front already, so the camera is yours again.
    public bool FacesTarget => FacesView && IsInstanceValid(Target) && Target.HeldBy != Self;

    // From the body toward the target, or straight ahead
    public Vector3 Aim
    {
        get
        {
            if (Target == null) return Self.Facing;
            Vector3 to = Target.Body.GlobalPosition - Self.Body.GlobalPosition;
            to.Y = 0f;
            return to.LengthSquared() > 0.01f ? to.Normalized() : Self.Facing;
        }
    }

    public override void _Ready()
    {
        PadLayout.Register(Unused);
        PadLayout.Register(LockAction, JoyButton.RightStick, key: Key.Tab, use: ButtonUse.ClassMoving | ButtonUse.ClassFighting);
        Self.Struck += (_, result, _) => { if (Kit != null && result != HitResult.None) { _quiet = 0f; if (!InCombat && Self.IsAlive && (Kit.UsesProps || Taken?.Invoke(PadSlot.LT) != true)) Draw(); } };
        Striker.Started += _ => _quiet = 0f;
        Striker.Aim = strike => ZoneFor(false, strike.Left);
        ReadySword();
        ReadyContext();
        PadLayout.ActionOf(PadSlot.A);
        Striker.Landed += (_, _, _) => _leapLeft = 0f;
    }

    // Null goes back to plain parkour.
    public void Use(ClassKit kit)
    {
        if (Kit != null)
        {
            StandDown();
            SwordOut = false;
            Kit.Unequip();
            GiveBack();
            Motor.Moves = _moves;
            Motor.AlsoAllow = _alsoAllow;
        }
        else
        {
            _names = new(Motor.JumpAction, Motor.DashAction, Motor.SlideAction, Motor.FlipAction, Motor.FreerunAction, Motor.ProneAction, Motor.RagdollAction,
                Weapons?.AttackAction, Weapons?.AimAction, Weapons?.PistolAction, Weapons?.KnifeAction, Weapons?.HammerAction, Weapons?.NextAction);
            (_moves, _alsoAllow, _rating) = (Motor.Moves, Motor.AlsoAllow, Motor.Agility.Rating);
            _feet = (Motor.SkidBaseDuration, Motor.SkidPerSpeed, Motor.StartBaseDuration);
        }
        Kit = kit;
        if (Striker.Familiarity is { } known)
        {
            known.LearnSpeed.Clear();
            known.LearnKind.Clear();
            if (kit != null) foreach (var (family, speed) in kit.Definition.Learns) known.LearnSpeed[family] = speed;
            if (kit != null) foreach (var (kind, speed) in kit.Definition.LearnsKind) known.LearnKind[kind] = speed;
        }
        if (kit == null)
        {
            Motor.Agility.Rating = _rating;
            Self.MaxHealth = 100f;
            Bear(1f);
            Self.Restore();
            return;
        }
        kit.Host = this;
        Self.TooTired = () => Say("Worn out: slower until you get your breath back");
        Striker.StepsIn = () => KitHasButtons && Self.Body.IsOnFloor() && Motor.FreeToAct && _stepsIn;
        foreach (var action in kit.Actions) PadLayout.Register(action.Name, action.Slot);
        ApplyMoves();
        Motor.Agility.Rating = kit.Definition.Agility;
        Self.MaxHealth = kit.Definition.Health;
        Bear(kit.Definition.Weight);
        Self.Restore();
        if (Weapons != null)
        {
            Weapons.Draw(ParkourWeapons.Weapon.None);
            Weapons.AttackAction = Weapons.AimAction = Weapons.PistolAction = Weapons.KnifeAction = Weapons.HammerAction = Weapons.NextAction = Unused;
        }
        kit.Equip();
    }

    // The motor's skids and push-offs last longer for the heavy
    private void Bear(float weight)
    {
        Self.Weight = weight * Self.Size * Self.Size * Self.Size;
        (Motor.SkidBaseDuration, Motor.SkidPerSpeed, Motor.StartBaseDuration) = (_feet.Skid * weight, _feet.PerSpeed * weight, _feet.Start * weight);
    }

    // The class's own moves, for a kit that has taken some away for a while
    public void ApplyMoves()
    {
        Motor.Moves = Kit.Definition.Moves;
        Motor.AlsoAllow = new Godot.Collections.Array<Maneuver>(Kit.Definition.AlsoAllow);
    }

    private void GiveBack()
    {
        ParkourButtons();
        if (Weapons != null) (Weapons.AttackAction, Weapons.AimAction, Weapons.PistolAction, Weapons.KnifeAction, Weapons.HammerAction, Weapons.NextAction) = (_names.Attack, _names.Aim, _names.Pistol, _names.Knife, _names.Hammer, _names.Next);
    }

    private void ParkourButtons()
        => (Motor.JumpAction, Motor.DashAction, Motor.SlideAction, Motor.FlipAction, Motor.FreerunAction, Motor.ProneAction, Motor.RagdollAction)
            = (_names.Jump, _names.Dash, _names.Slide, _names.Flip, _names.Freerun, _names.Prone, _names.Ragdoll);

    // Call when a foe's weapon is wrested from them: it is ours now, with nothing learned about it. Null if they had none
    public ParkourWeapons.WeaponItem TakeWeapon(Combatant foe)
    {
        if (!foe.Armed) return null;
        var item = foe.Holding ?? ParkourWeapons.WeaponItem.New(ParkourWeapons.Weapon.Knife);
        (foe.Armed, foe.Holding) = (false, null);
        if (item.Slot == ParkourWeapons.Weapon.Sword)
        {
            item.Taken = SwordOut = true;
            Sword.Item = item;
            Weapons?.Familiarity?.TakenFromEnemy(item.Id);
        }
        else Weapons?.TakeFromEnemy(item);
        return item;
    }

    // How fast this character learns a weapon, for WeaponFamiliarity.SkillSpeed: strength for the heavy ones, agility for the light, 1 at 8
    public float SkillSpeed(string weapon)
        => ParkourWeapons.WeaponFamiliarity.FamilyOf(weapon) == ParkourWeapons.WeaponFamily.Unarmed ? 1f
            : CharacterStats.Scale(ParkourWeapons.WeaponFamiliarity.IsHeavy(weapon) ? Self.Stats.Strength : Motor.Agility.Rating, 0.6f, 1.8f);

    // The host calls this every physics frame, just before Motor.Step.
    public void Tick(float dt, Vector3 wishDir)
    {
        Self.Tick(dt);
        (_recover, _noticeLeft, Disarmed) = (Mathf.Max(0f, _recover - dt), _noticeLeft - dt, Mathf.Max(0f, Disarmed - dt));
        TickLean(dt);
        if (Kit == null) return;
        FeelLanding();

        if (Pad == null && Input.IsActionJustPressed(LockAction)) ToggleLock();
        else if (Pad == null && Array.Exists(Kit.Actions, a => DrawsAndActs(a.Slot) && Input.IsActionJustPressed(a.Name)) && !ParkourPressed()) Draw();
        if (InCombat)
        {
            KeepTarget();
            Flick();
            TickCalls(dt);
            if (Target != null) _quiet = 0f;
            else if ((_quiet += dt) > StandDownTime && StandDownTime > 0f) StandDown();
        }
        bool upright = Upright;
        KitHasButtons = InCombat && upright;
        TriggersLive = InCombat && Able && !Limp;
        if (!upright) { if (Striker.Current is not { Moving: true }) Striker.Cancel(); Self.Guarding = false; }
        Self.Height = (Motor.IsProne || Self.Crawling ? 0.5f : Motor.IsSliding || Motor.IsCrouching ? 1.1f : 1.8f) * Self.Size;

        Self.Agility = Motor.Row.Rating;
        _stepsIn = wishDir.Dot(Self.Facing) > -0.3f;       // not while backing off
        TickAvoid(dt);
        TickContext(dt);
        Kit.Advance(dt);
        string slide = SlideButton();
        if (slide != null) { Kit.Forget(PadSlot.RB); Striker.Cancel(); Self.Guarding = false; }
        Leap(dt);
        if (InCombat && !Duck()) Kit.Tick(dt, wishDir);
        Self.HeadShift = (Kit.Lean + AvoidLean).Head(Self.Facing);
        TickSword(dt);
        Striker.Tick(dt);

        // Last, so the motor's step this frame sees the right buttons
        ParkourButtons();
        if (KitListens) Motor.DashAction = Motor.SlideAction = Motor.FlipAction = Motor.FreerunAction = Motor.ProneAction = Motor.RagdollAction = Unused;
        if (ContextTakes) Motor.RagdollAction = Unused;
        if (BlocksJump) Motor.JumpAction = Unused;
        if (slide != null) Motor.SlideAction = slide;
        Pad?.EndFrame();
    }

    // The buttons, whoever is pressing them
    public bool IsHeld(string action) => Pad == null ? Input.IsActionPressed(action) : Kit.SlotOf(action) is { } slot && Pad.IsHeld(slot);
    public bool IsJustPressed(string action) => Pad == null ? Input.IsActionJustPressed(action) : Kit.SlotOf(action) is { } slot && Pad.IsPressed(slot);
    public bool IsJumpJustPressed => Pad == null ? Input.IsActionJustPressed(JumpAction) : Pad.IsJumpPressed;

    // For whoever has no pad to lock on with: weapons out, and at this one. Null keeps them out with no one in mind
    public void Engage(Combatant foe)
    {
        if (Kit == null || !Self.IsAlive) return;
        (Target, _hadTarget) = (foe, foe != null);
        if (!InCombat) Draw();
        _quiet = 0f;
    }

    // The same button is also a move of the player's own just now
    private bool ParkourPressed()
        => Array.Exists([_names.Jump, _names.Dash, _names.Slide, _names.Flip, _names.Freerun, _names.Prone, _names.Ragdoll], a => a != null && Input.IsActionJustPressed(a));

    // At a sprint the dodge button slides instead, and the motor hears it as its own
    private string SlideButton()
    {
        if (!CanDodge || Kit.Performing || !Sprinting || !Self.Body.IsOnFloor() || !(Motor.Row.Has(Maneuver.Slide) || Motor.AlsoAllow.Contains(Maneuver.Slide))) return null;
        return Kit.ActionOn(PadSlot.RB) is { } dodge && IsJustPressed(dodge) && (Self.Body.Velocity with { Y = 0f }).Length() >= Motor.ScaleGroundSpeed(Motor.SlideMinSpeed) ? dodge : null;
    }

    public Vector3 Chest => Self.Body.GlobalPosition + Vector3.Up * Mathf.Min(1.35f, Self.Height * 0.75f) + LeanedOut;

    // What a shot should be sent at: the locked target, led by how far it will have moved, or whatever is under the middle of the screen
    public Vector3 AimPoint(Vector3 from, float speed = 0f, float gravity = 0f)
    {
        var foe = IsInstanceValid(Target) ? Target : UnderCrosshair();
        Vector3 at;
        if (foe != null) at = ZoneFor(true) is var zone && zone != BodyZone.Torso ? foe.PointOn(zone) : foe.Body.GlobalPosition + Vector3.Up * Mathf.Min(1.2f, foe.Height * 0.65f);
        else
        {
            var (eye, look) = View;
            at = eye + look * 45f;
            using var query = PhysicsRayQueryParameters3D.Create(eye, at, 1, new Godot.Collections.Array<Rid> { Self.Body.GetRid() });
            using var hit = Self.Body.GetWorld3D().DirectSpaceState.IntersectRay(query);
            if (hit.Count > 0) at = hit["position"].AsVector3();
        }
        if (speed <= 0f) return at;
        float time = from.DistanceTo(at) / speed;
        if (foe != null) at += (foe.Body.Velocity with { Y = 0f }) * time;
        return at + Vector3.Up * 0.5f * gravity * time * time;
    }

    // Where the camera looks, along the ground
    public Vector3 LookFlat => View.Look is var look && (look with { Y = 0f }).LengthSquared() > 0.001f ? (look with { Y = 0f }).Normalized() : Self.Facing;

    public (Vector3 Eye, Vector3 Look) View
        => Pad != null ? (Chest, IsInstanceValid(Target) ? (Area.Middle(Target) - Chest).Normalized() : Self.Facing)
            : GetViewport().GetCamera3D() is { } camera ? (camera.GlobalPosition, -camera.GlobalBasis.Z) : (Chest, Self.Facing);

    private Combatant UnderCrosshair()
    {
        Combatant best = null;
        float closest = Mathf.DegToRad(5f);
        foreach (var foe in Foes(45f))
        {
            InView(foe, out float off);
            if (off < closest) (best, closest) = (foe, off);
        }
        return best;
    }

    // A heavy body needs a moment after a real drop, unless it rolled. Rolls begin a frame after touching down, so this waits one too.
    private void FeelLanding()
    {
        if (_landed > 0f && Motor.FreeToAct) Recover(Mathf.Min((_landed - SoftLanding) * (Self.Weight - 1f) * 0.18f, 0.5f));
        _landed = 0f;
        if (!Motor.FreeToAct) _fall = 0f;
        else if (!Self.Body.IsOnFloor()) _fall = -Self.Body.Velocity.Y;
        else { if (_fall > SoftLanding) _landed = _fall; _fall = 0f; }
    }

    // Can't act again for this long, after something that isn't a strike
    public void Recover(float seconds) => _recover = Mathf.Max(_recover, seconds);

    public void StayInCombat() => _quiet = 0f;
    public bool KeepsWeaponOut { get; set; }        // in hand even with nobody to fight, as a training dummy's is

    private void ToggleLock()
    {
        if (InCombat && Target != null) { StandDown(); return; }
        Target = Nearest(LockRange);
        if (InCombat) { if (Target == null) StandDown(); }
        else Draw();
    }

    private void Draw()
    {
        InCombat = true;
        _grown = 0f;
        if (Kit.Fences && SwordGone <= 0f) SwordOut = true;
        Sword.Drawn = SwordOut;      // or the press that draws goes to the class
        _quiet = 0f;
        Kit.ForgetPresses();
        Kit.Enter();
        StanceChanged?.Invoke();
    }

    // Weapons away, back to traversal
    // What putting this class's own things away looks like
    internal string AwayClip => SwordOut ? "sword_away" : Kit?.Prop switch
    {
        KitProp.Bow => "bow_away", KitProp.Staff => "staff_away", KitProp.Shield => "shield_away", KitProp.Pistol => "pistol_away",
        KitProp.Hatchet or KitProp.Sticks => "hammer_away", KitProp.None => null, _ => "instrument_away",
    };

    public void StandDown()
    {
        if (!InCombat) return;
        if (AwayClip is { } away) Perform(away, 0.5f);
        InCombat = KitHasButtons = false;
        Target = null;
        _recover = 0f;
        Striker.Cancel();
        Sword.Drawn = Sword.Steering = false;
        Self.Guarding = false;
        Kit.Exit();
        Kit.ForgetPresses();
        StanceChanged?.Invoke();
    }

    private void KeepTarget()
    {
        if (Target == null && !_hadTarget) return;
        if (Pad != null) { if (!IsInstanceValid(Target) || Target.IsQueuedForDeletion() || !Target.IsAlive) Target = null; return; }     // it has a mind of its own
        bool good = IsInstanceValid(Target) && !Target.IsQueuedForDeletion() && Target.IsAlive && Distance(Target) < LockRange * 1.3f;
        if (!good) Target = Nearest(NextTargetRange);
        _hadTarget = Target != null;
    }

    private bool _hadTarget;

    private float Distance(Combatant other) => Self.Body.GlobalPosition.DistanceTo(other.Body.GlobalPosition);

    private Combatant Nearest(float range)
    {
        Combatant best = null;
        // Whoever has given up only when there is nobody else
        float Far(Combatant foe) => Distance(foe) + (foe.Yielded > 0f ? 100f : 0f);
        foreach (var foe in Foes(range)) if (best == null || Far(foe) < Far(best)) best = foe;
        return best;
    }

    // Living opponents within this distance
    public IEnumerable<Combatant> Foes(float range)
    {
        var all = Combatant.All;   // the registry, not a group scan; by index, so one leaving mid-scan cannot throw
        for (int i = 0; i < all.Count; i++)
            if (IsFoe(all[i], out var foe) && Distance(foe) < range) yield return foe;
    }

    private bool IsFoe(Node node, out Combatant foe)
    {
        foe = node as Combatant;
        return foe != null && foe != Self && foe.Team != Self.Team && foe.IsAlive && !foe.IsQueuedForDeletion() && !foe.Body.IsQueuedForDeletion();
    }

    public bool TakesLook => Kit is { TakesLook: true };
    public Vector2 LookStick => Pad == null && InputMap.HasAction(LookLeftAction) && InputMap.HasAction(LookRightAction) && InputMap.HasAction(LookUpAction) && InputMap.HasAction(LookDownAction)
        ? Input.GetVector(LookLeftAction, LookRightAction, LookUpAction, LookDownAction) : Vector2.Zero;

    [Export] public float FlickTurnTime { get; set; } = 0.22f;      // seconds the view takes to come round to the new target
    public float FlickPull { get; private set; }                    // how hard the pad should rumble: the stick is on its way to changing target
    public bool Swinging => _swing < 1f;                            // the view is on its way there

    private const float FlickFeel = 0.3f, FlickFull = 0.7f, FlickSlant = 35f;   // of the stick, and degrees off level that still count as aside
    private float _swing = 1f, _swingFrom;

    // Pushed most of the way there is a rumble that grows, and at the end of it the next one that way is the target.
    // The stick has to come back to the middle before it can do so again
    private void Flick()
    {
        FlickPull = 0f;
        if (Steering) { _flicked = true; return; }
        if (Pad != null || !FlickTargets || !FacesTarget || Kit.ClaimsFlick || !InputMap.HasAction(LookLeftAction) || !InputMap.HasAction(LookRightAction)) return;
        float push = Input.GetAxis(LookLeftAction, LookRightAction), up = InputMap.HasAction(LookUpAction) && InputMap.HasAction(LookDownAction) ? Input.GetAxis(LookDownAction, LookUpAction) : 0f;
        if (Mathf.Abs(push) < FlickFeel) { _flicked = false; return; }
        if (_flicked || Mathf.Abs(up) > Mathf.Abs(push) * Mathf.Tan(Mathf.DegToRad(FlickSlant)) || Beside(push) is not { } next) return;
        if (Mathf.Abs(push) < FlickFull) { FlickPull = Mathf.Remap(Mathf.Abs(push), FlickFeel, FlickFull, 0.05f, 0.35f); return; }
        _flicked = true;
        Target = next;
        (_calledOn, _called, _pushed) = (next, _calledBefore, true);        // the part aimed at carries over, not one this push went past
        (_swing, _swingFrom) = (0f, Mathf.Atan2(-Self.Facing.X, -Self.Facing.Z));
    }

    // The nearest one round that way
    private Combatant Beside(float push)
    {
        Vector3 aim = Aim, from = Self.Body.GlobalPosition;
        Combatant best = null;
        float bestAngle = Mathf.Pi;
        foreach (var foe in Foes(LockRange))
        {
            if (foe == Target) continue;
            Vector3 to = (foe.Body.GlobalPosition - from) with { Y = 0f };
            float right = -aim.SignedAngleTo(to, Vector3.Up) * Mathf.Sign(push);
            if (right > 0.01f && right < bestAngle) (best, bestAngle) = (foe, right);
        }
        return best;
    }

    // The way to face just after a flick: slowly off, quickly round, slowly there. For the host to call while Swinging, once a frame
    public float SwingYaw(float dt)
    {
        Vector3 aim = Aim;
        _swing = Mathf.Min(1f, _swing + dt / Mathf.Max(FlickTurnTime, 0.01f));
        float t = _swing < 0.5f ? 4f * _swing * _swing * _swing : 1f - Mathf.Pow(2f - 2f * _swing, 3f) * 0.5f;
        return Mathf.LerpAngle(_swingFrom, Mathf.Atan2(-aim.X, -aim.Z), t);
    }
}
