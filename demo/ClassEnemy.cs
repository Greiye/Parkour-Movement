using Godot;
using ParkourClasses;
using ParkourMovement;

// An enemy with one of the player's classes: that class's shirt over red pants, its moves, and a mind to use them.
public partial class ClassEnemy : CombatDummy
{
    public string Kind { get; init; }
    public EnemyType Type => EnemyType.For(Kind);
    public bool Leader { get; init; }           // as tough as the types that are
    public EnemySquad Squad { get; init; }
    public ClassController Classes { get; private set; }
    public EnemyBrain Brain { get; private set; }
    public ParkourMotor Motor { get; private set; }
    public HealthKits Kits { get; private set; }

    public static readonly Color RedPants = new(0.75f, 0.04f, 0.03f);
    private const float WalkSpeed = 2.4f, RunSpeed = 5.2f, Accelerate = 12f, Turn = 9f, HopSpeed = 5.6f;

    private static readonly System.Collections.Generic.Dictionary<string, float> Paces = new();
    private Vector3 _push, _facing;
    private float _stuckInMove;

    public override void _Ready()
    {
        var kit = DemoPlayer.KitNamed(Type?.Class ?? Kind);
        Shirt = kit.Definition.Shirt;
        _facing = -GlobalBasis.Z;
        base._Ready();
        foreach (var name in new[] { "jog", "sprint", "strafe_left", "strafe_right", "walk_back", "box_stance", "karate_front_stance", "karate_back_stance" }) PoseClips.Loop(_anim.GetAnimation(name));

        // None of the player's buttons reach it
        PadLayout.Register(ClassController.Unused);
        StringName none = ClassController.Unused;
        AddChild(Motor = new ParkourMotor { Body = this, Agility = new ParkourAgility(), JumpAction = none, DashAction = none, SlideAction = none, FlipAction = none, FreerunAction = none, ProneAction = none, RagdollAction = none });
        Motor.UseStamina = false;
        AddChild(Classes = new ClassController { Motor = Motor, Self = Combatant, Striker = Striker, Pad = new VirtualPad() });
        Classes.Use(kit);
        Type?.Shape(Combatant);
        Combatant.MaxHealth = Combatant.Health = Most;
        Classes.Performed += (clip, seconds) => OneShot(clip, 0f, 0.99f, seconds);
        Striker.Thrown += strike => { if (strike.Lands > 0f && Current == strike.Clip) OneShot(strike.Clip, strike.Lands, 0.99f, strike.Recover, 0f); };
        Motor.Dashed += StepAside;
        Motor.Rolled += () => OneShot(Motor.Roll == RollKind.Back ? "back_roll" : "forward_roll", 0f, 0.99f, Motor.RollDuration);
        Motor.CartwheelKicked += () => { var (clip, _, to, blend) = FlipPose.Of(Motor); OneShot(clip, Motor.FlipProgress, to, Motor.FlipDuration * (1f - Motor.FlipProgress), blend); };
        Motor.FlipStarted += _ => { var (clip, from, to, blend) = FlipPose.Of(Motor); OneShot(clip, from, to, Motor.FlipDuration, blend); };
        Combatant.Died += () => { Classes.StandDown(); Motor.CancelAll(); };

        var arms = new HandIK();
        _skeleton.AddChild(_bend = new SlipBody { Classes = Classes });
        _skeleton.AddChild(arms);
        _skeleton.AddChild(new HandSway { Amount = () => !(Classes.InCombat || Classes.KeepsWeaponOut) || !Combatant.IsAlive || Striker.IsBusy || Classes.Sword.IsBusy ? 0f : Classes.Sword.Drawn ? 1f : Classes.Kit.Prop != KitProp.None ? 0.8f : 0f, Tired = () => 1f - Combatant.Stamina / Combatant.FullStamina });
        AddChild(new StrikeArms { Classes = Classes, Ik = arms, Skeleton = _skeleton, Slip = _bend });
        AddChild(new SwordArms { Sword = Classes.Sword, Ik = arms, Skeleton = _skeleton, Offset = () => Vector3.Down * Sunk });
        AddChild(new KitProps { Classes = Classes, Skeleton = _skeleton });
        AddChild(new StaffArms { Classes = Classes, Ik = arms, Skeleton = _skeleton, Owns = true });
        LimpLimbs.On(Combatant, _skeleton);
        if (kit.UsesProps) AddChild(new PropHands { Classes = Classes, Ik = arms, Skeleton = _skeleton, Listens = false });
        AddChild(Kits = new HealthKits { Classes = Classes, Action = ClassController.Unused });
        AddChild(new KitInHand { Kits = Kits, Ik = arms, Skeleton = _skeleton });
        Brain = new EnemyBrain(Classes, Squad, GlobalPosition, _facing) { Type = Type, Kits = Kits };
        Squad.Brains.Add(Brain);
    }

    protected override void LastOn(Skeleton3D skeleton) { }     // its arms aren't on yet

    public override void _ExitTree() => Squad.Brains.Remove(Brain);

    protected override bool GetsUp => Squad.Tuning.GetUp;
    protected override string Thought => Squad.Tuning.ShowThoughts && Brain.Doing != "" ? $"{Kind}: {Brain.Doing}{(Brain.HasTurn ? " *" : "")}\n{(Brain.Said == "" ? "" : $"\"{Brain.Said}\"\n")}" : "";

    private float Most => Classes.Kit.Definition.Health * Squad.Tuning.Health * (Type?.Health ?? 1f);

    protected virtual void Tune()
    {
        float most = Most;
        Combatant.Tough = Squad.Tuning.Tough && (Leader || Type is { Tough: true });
        if (!Mathf.IsEqualApprox(most, Combatant.MaxHealth)) (Combatant.Health, Combatant.MaxHealth) = (Combatant.Health * most / Combatant.MaxHealth, most);
        Combatant.Might = Squad.Tuning.Damage;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Rise(dt);
        KeepLow(dt);
        Tune();
        if (Squad.Brains[0] == Brain) Squad.Tick(dt);
        Brain.Tick(dt);
        if (Combatant.IsAlive && Combatant.Lured > 0f && !Brain.Fighting) Brain.HeadFor(Combatant.LuredTo);

        // As the player's own: last frame's knockback out, this one's in
        Vector3 v = Velocity, wish = Brain.Wish;
        if (_push != Vector3.Zero) v -= _push.Normalized() * Mathf.Clamp(v.Dot(_push.Normalized()), 0f, _push.Length());
        Classes.AimPitch = 0f;
        Classes.Running = Brain.Run && new Vector2(v.X, v.Z).Length() > RunSpeed * 0.7f;
        Classes.StickPush = wish.Length();
        Classes.Tick(dt, wish.LimitLength());
        Cover(Combatant.IsAlive && Combatant.Stunned <= 0f && Combatant.HeldBy == null && !_floored && !IsCrawling);
        if (Combatant.Carried) { (Velocity, _push) = (Vector3.Zero, Vector3.Zero); return; }

        if (Brain.Face.LengthSquared() > 0.01f && Combatant.IsAlive && Combatant.Stunned <= 0f && Motor.FreeToAct)
            Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-Brain.Face.X, -Brain.Face.Z), Mathf.Min((Striker.IsBusy || IsCrawling ? 0.4f : 1f) * Turn, Striker.TurnRate) * dt), 0f);
        Vector3 target = wish * (Brain.Run ? RunSpeed : WalkSpeed) * Squad.Tuning.Speed * Classes.MoveScale * Kits.MoveScale;
        if (IsCrawling) target = wish.LimitLength(1f) * CrawlSpeed * (Classes.MoveScale > 0f ? 1f : 0f) * (Striker.IsBusy ? 0.3f : 1f);
        float ease = 1f - Mathf.Exp(-(IsOnFloor() ? Accelerate * Classes.Grip : 1.5f) * dt);
        (v.X, v.Z) = (Mathf.Lerp(v.X, target.X, ease), Mathf.Lerp(v.Z, target.Z, ease));
        if (!IsOnFloor()) v.Y -= _gravity * dt;
        else if (Brain.Hop && !Classes.BlocksJump) v = v with { Y = HopSpeed } + wish.Normalized() * 1.5f;
        v += _push = Combatant.Push;

        Motor.FaceView = true;
        var step = Motor.Step(delta, v, IsOnFloor() ? wish : Vector3.Zero);
        if (step.TookOver) _push = Vector3.Zero;
        else { Velocity = step.Velocity; MoveAndSlide(); Prop.RunInto(this, step.Velocity); SlideOffHeads(); }
        // It can't work its way out of a ledge or a bar it happened to catch
        _stuckInMove = Motor.FreeToAct ? 0f : _stuckInMove + dt;
        if (_stuckInMove > 1.5f) Motor.CancelAll();
        Tread((Velocity with { Y = 0f }).Length() * dt);
        if (GlobalPosition.Y < -20f) { GlobalPosition = _home; Velocity = Vector3.Zero; Motor.CancelAll(); }
    }

    // Come down on someone after a leap, it would stand there
    private void SlideOffHeads()
    {
        for (int i = 0; i < GetSlideCollisionCount(); i++)
        {
            var hit = GetSlideCollision(i);
            if (hit.GetNormal().Y < 0.5f || hit.GetCollider() is not CharacterBody3D under) continue;
            Vector3 off = (GlobalPosition - under.GlobalPosition) with { Y = 0f };
            Velocity = (off.LengthSquared() > 0.001f ? off.Normalized() : GlobalBasis.X) * 4f;
        }
    }

    protected override void Swing(Strike strike)
    {
        float time = strike.WindUp + strike.Recover;
        if (strike.Whole && Motor.IsFlipping) return;      // the flip is the blow
        if (OwnClip(strike)) return;
        if (strike.Both) OneShot("two_hand_shove", 0f, 0.99f, time);
    }

    private void StepAside()
    {
        Vector3 way = GlobalBasis.Inverse() * Motor.DashDirection;
        float time = Mathf.Max(Motor.StepDuration * 1.1f, 0.32f);
        if (Classes.Kit.StepClip == "") return;
        if (Classes.Kit.StepClip is { } own) OneShot(own + (way.X < 0f ? "_left" : "_right"), 0f, 0.99f, time * 1.2f);
        else if (way.Z > 0.75f) OneShot("dodge_back", 0.08f, 0.72f, time);
        else OneShot(way.X < 0f ? "side_step_left" : "side_step_right", 0f, 0.99f, time);
    }

    protected override Transform3D Moved(Transform3D body) => FlipPose.Turned(Motor, body);

    protected override bool Gait(Vector3 velocity)
    {
        if (IsCrawling) return false;
        velocity.Y = 0f;
        float speed = velocity.Length() / Size;     // longer legs take fewer steps
        if (Motor.IsProne) Play("prone_aim");
        else if (!IsOnFloor()) Play("jump_air");
        else if (Classes.KitHasButtons && Classes.Kit.StandsIn is { } stance && (speed < 0.25f || stance.Walks)) { Play(stance.Clip, stance.Rate); if (!_anim.IsPlaying() || stance.At > 0f && Mathf.Abs(stance.At - (float)_anim.CurrentAnimationPosition) is > 0.08f and < 0.92f) _anim.Seek(stance.At); }
        else if (speed < 0.25f) Play(Classes.InCombat || Classes.KeepsWeaponOut ? "guard" : "idle");
        else
        {
            Vector3 way = GlobalBasis.Inverse() * velocity.Normalized();
            string clip = Mathf.Abs(way.X) > 0.75f ? way.X < 0f ? "strafe_left" : "strafe_right" : way.Z > 0f ? "walk_back" : speed > 4.4f ? "sprint" : speed > 2.6f ? "jog" : "walk";
            Play(clip, clip.StartsWith("strafe") ? Mathf.Max(speed / 1.6f, 0.4f) : speed / Pace(clip));
        }
        return true;
    }

    private float Pace(string clip)
    {
        if (!Paces.TryGetValue(clip, out float pace)) Paces[clip] = pace = Mathf.Max(0.5f, Mathf.Abs(PoseClips.GaitSpeed(_anim, _skeleton, clip, clip == "walk_back" ? -1f : 1f)) * (1.8f / 2.79f));
        return pace;
    }
}
