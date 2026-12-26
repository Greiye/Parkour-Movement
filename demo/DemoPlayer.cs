using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Third-person test controller for ParkourMotor. Not part of the module.
public partial class DemoPlayer : CharacterBody3D
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public ParkourCamera Camera { get; set; }
    [Export] public Node3D Visual { get; set; }
    [Export] public Label Hud { get; set; }
    [Export] public CaptureTool.CaptureTool Capture { get; set; }

    [Export] public float BaseRunSpeed { get; set; } = 5.5f;
    [Export] public float SlowWalkSpeed { get; set; } = 0.8f;
    [Export] public float WalkSpeed { get; set; } = 1.8f;
    [Export] public float BackSpeed { get; set; } = 2.6f;
    [Export] public float BaseAirLerp { get; set; } = 3f;
    [Export] public float GroundLerp { get; set; } = 12f;
    [Export] public float JumpVelocity { get; set; } = 5f;
    [Export] public float MouseSensitivity { get; set; } = 0.003f;
    [Export] public Vector2 StickLookSpeed { get; set; } = new(3.2f, 2.2f); // radians per second at full tilt
    [Export] public float VisualHeight { get; set; } = 1.8f;
    [Export] public float ModelHeight { get; set; } = 2.79f; // height of the imported model, feet at its origin

    public event Action Jumped;

    public string Task { get; set; } = ""; // what to try at the current test station

    public ParkourWeapons.ParkourWeapons Weapons { get; set; }
    [Export] public MotionSmoother Smoother { get; set; }
    [Export] public SlowMotion SlowMotion { get; set; }

    public ClassController Classes { get; private set; }
    public PadPanel Pad { get; private set; }
    public HitSounds HitSounds { get; private set; }
    public FightMusic Music { get; private set; }
    public HitImpact Impact { get; private set; }
    public AudioStreamPlayer Ambience { get; private set; }     // the air of the hall
    private readonly List<CombatDummy> _dummies = new();
    private readonly HashSet<Combatant> _grabbed = new();       // held on to while limp
    private float _sinceHurt = 100f, _outCold;
    [Export] public float HealDelay { get; set; } = 6f;         // seconds without being hurt
    [Export] public float HealRate { get; set; } = 8f;          // then this much health a second
    [Export] public float HealsTo { get; set; } = 1f / 3f;      // and no further than this share of the whole
    [Export] public float OutColdTime { get; set; } = 2.2f;     // seconds down before starting over
    [Export] public float LockTurnSpeed { get; set; } = 12f;   // radians per second

    public bool IsSprinting { get; private set; }

    // Diegetic by default: stamina and grip are read from breathing, posture and shaking hands.
    // The bar, the grip ring and move-name flashes are training/debug, behind this one toggle.
    private bool _metersOnScreen;
    public bool MetersOnScreen
    {
        get => _metersOnScreen;
        set { _metersOnScreen = value; ApplyMeters(); }
    }

    public void ApplyMeters()
    {
        if (Animator?.Meter != null) Animator.Meter.Enabled = _metersOnScreen;
        if (GetNodeOrNull<GripMeter>("GripMeter") is { } grip) grip.Enabled = _metersOnScreen;
        if (!_metersOnScreen) _eventTimer = 0f;
    }
    public SoldierAnimator Animator => _animator ??= (SoldierAnimator)GetNode("Animator");
    private SoldierAnimator _animator;

    private bool _sprintToggled;
    private const float HoldToReset = 0.6f;
    private float _backHeld = -1f;      // seconds, below zero when it isn't
    private bool _usingPad;
    public bool UsingPad => _usingPad;
    public CarrySlots Carried { get; private set; }
    private Label _help;
    private float _spawnYaw;
    private Vector3 _push;      // knockback in the velocity since last frame

    private float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private Vector3 _spawn;
    private string _lastEvent = "-";
    private float _eventTimer;

    // What was thrown away goes now. Left to closing time, .NET's clean-up and Godot's can run into each other.
    public override void _ExitTree() { GC.Collect(); GC.WaitForPendingFinalizers(); }

    public override void _Ready()
    {
        _spawn = GlobalPosition;
        _spawnYaw = Rotation.Y;
        Hud.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Hud.OffsetRight = 400f;
        _help = new Label { VerticalAlignment = VerticalAlignment.Bottom };
        Hud.GetParent().AddChild(_help);
        _help.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft, Control.LayoutPresetMode.Minsize, 16);
        _help.GrowVertical = Control.GrowDirection.Begin;
        Motor.Agility ??= new ParkourAgility();
        PadButtons.NintendoStyle = false; // as on an Xbox pad. The menu switches it
        Motor.AutoVault = GetTree().CurrentScene?.SceneFilePath.StartsWith("res://tests/") != true;
        AddReload();
        SetUpClasses();
        SetUpMode();
        ApplyMeters();   // meters off by default: breathing, posture and shaking hands say it
        Hud.GetParent().AddChild(ModeLight = new ModeLight { Player = this });
        Hud.GetParent().AddChild(Wheel = new WeaponWheel());
        AddChild(Carried = new CarrySlots { Weapons = Weapons });
        Input.MouseMode = Input.MouseModeEnum.Captured;
        // Skinned mesh AABBs ignore the skeleton's scale, so size from the known model height
        Visual.Scale = Vector3.One * (VisualHeight / ModelHeight);

        if (Capture != null)
            Capture.Tag = () => $"agility{Motor.Row.Rating}" + (_eventTimer > 0f ? "-" + _lastEvent.ToLower().Replace(' ', '-') : "");

        Motor.Dashed += () => Flash("Dash");
        Motor.Lunged += () => Flash("Lunge");
        Weapons.Fired += () => Camera.Kick(0.012f * (Weapons.Familiarity?.Kick(Weapons.IdInHand) ?? 1f));
        Weapons.Slashed += kind => Flash(kind == 3 ? "Stab" : "Slash");
        Weapons.KnifeThrown += () => Flash("Knife throw");
        Weapons.KnifeTaken += () => Flash("Knife back");
        Motor.WallKicked += () => Flash("Wall jump");
        Motor.MantleStarted += () => Flash("Mantle");
        Motor.SlideStarted += () => Flash("Slide");
        Motor.WallRunStarted += () => Flash("Wall run");
        Motor.LedgeGrabbed += () => Flash("Ledge grab");
        Motor.LedgeJumped += () => Flash("Ledge jump");
        Motor.LedgeClimbStarted += () => Flash("Ledge climb");
        Motor.FlipStarted += kind => Flash(kind switch
        {
            FlipKind.RoundOff => "Round-off",
            FlipKind.WallSpin => "Wallspin",
            FlipKind.CartLeft or FlipKind.CartRight => Motor.IsCartwheelKick ? "Cartwheel kick" : Motor.OnOneHand ? "One-handed cartwheel" : "Cartwheel",
            FlipKind.Handspring => "Handspring",
            FlipKind.Webster => "Webster",
            FlipKind.KipUp => "Kip-up",
            FlipKind.Flyaway => Motor.IsReleaseMove ? "Release move" : "Flyaway",
            FlipKind.KongSpring => "Kong handspring",
            FlipKind.Front => Motor.FlipChain > 1 ? $"Front flip x{Motor.FlipChain}" : "Front flip",
            FlipKind.Back when Motor.FlipChain > 1 => $"Backflip x{Motor.FlipChain}",
            FlipKind.Back => Motor.IsWallFlip ? "Wall backflip" : "Backflip",
            _ => Motor.IsWallFlip ? "Wall aerial" : "Side aerial",
        });
        Motor.HandstandStarted += () => Flash("Handstand");
        Motor.GiantTurned += () => Flash(Motor.GiantTurns > 1 ? $"Giant swing x{Motor.GiantTurns}" : "Giant swing");
        Motor.WallClimbStarted += () => Flash("Wall climb");
        Motor.PrecisionJumped += () => Flash("Precision jump");
        Motor.BalanceStarted += () => Flash("Balance");
        Motor.BalanceLost += () => Flash("Lost balance");
        Motor.CrouchStarted += () => Flash("Crouch");
        Motor.ProneStarted += () => Flash("Prone");
        Motor.BarGrabbed += () => Flash("Bar swing");
        Motor.PoleGrabbed += () => Flash("Pole");
        Motor.RagdollStarted += () => { if (!(_lastEvent.StartsWith("Failed") || _lastEvent == "Crash") || _eventTimer < 1.1f) Flash("Ragdoll"); };
        Motor.RagdollRecovered += () => Flash("Recovered");
        Motor.FlipBotched += () => Flash("Mistimed landing");
        Motor.Winded += () => Flash("Out of breath");
        Motor.Braced += () => Flash("Stopped at the wall");
        Motor.Skidded += () => Flash("Skid");
        Motor.Crashed += () => Flash("Crash");
        Motor.CatLeaped += () => Flash("Cat leap");
        Motor.TicTacked += () => Flash("Tic-tac");
        Motor.CornerSwung += () => Flash("Corner swing");
        Motor.LedgeLowered += () => Flash("Drop to hang");
        Motor.ZipStarted += () => Flash("Zip line");
        Motor.PipeGrabbed += () => Flash("Pipe hang");
        Motor.SlideHopped += () => Flash("Slide-hop");
        Motor.SqueezeStarted += () => Flash("Squeeze");
        Motor.SteppedUp += () => Flash("Step up");
        Motor.VaultStarted += () => Flash(Motor.Vault switch { VaultKind.Flip => "Vault flip", VaultKind.Handspring => "Handspring vault", VaultKind.Spin => "Spin vault", VaultKind.Kong => "Kong vault", VaultKind.Lazy => "Lazy vault", VaultKind.Step => "Step vault", _ => "Speed vault" });
        Motor.Stumbled += () => Flash("Stumble");
        Motor.Fell += _ => Flash("Fall");
        Motor.JumpBotched += () => Flash("Weak jump");
        Motor.MoveFailed += move => Flash("Failed " + MoveName(move));
        Motor.LedgeSlipped += () => Flash("Lost grip");
        Motor.RolledOver += () => Flash(Motor.IsSupine ? "On the back" : "On the front");
        Motor.LimbClimbStarted += () => Flash("Limb climbing");
        Motor.Hurt += (amount, cause) =>
        {
            Classes.Self.Suffer(amount, cause switch { "landing" or "stumble" => Wounds.Legs, "knock on the head" => [BodyZone.Head], "impact" => [BodyZone.Torso], _ => null }, true);
            _sinceHurt = 0f;
            Flash($"{(cause == "" ? "Hurt" : char.ToUpper(cause[0]) + cause[1..])}, {amount:0} damage");
        };
        CallDeferred(nameof(SpawnEnemies));
        Motor.Rolled += () => Flash(Motor.Roll switch { RollKind.Forward => "Roll", RollKind.Back => "Back roll", _ => "Side roll" });
    }

    private void SetUpClasses()
    {
        CollisionLayer |= Combatant.FighterLayer;
        CollisionMask |= Combatant.FighterLayer;
        Weapons.TargetLayers |= Combatant.FighterLayer;
        var self = new Combatant { Body = this, IsPlayer = true };
        var striker = new Striker { Fighter = self };
        AddChild(self);
        AddChild(striker);
        AddChild(Classes = new ClassController { Motor = Motor, Self = self, Striker = striker, Weapons = Weapons });
        AddChild(Classes.Shover = new Shover { Motor = Motor, Classes = Classes });
        Classes.Shover.Shoved += _ => { Flash("Shove"); HitSounds.Play("punch", GlobalPosition + Vector3.Up * 1.3f, -2f, 0.8f); };
        AddChild(HitSounds = Weapons.Sounds = new HitSounds());
        AddChild(Impact = new HitImpact { Self = self, Time = SlowMotion, Impacts = Animator.Impacts, Sounds = HitSounds });
        AudioBuses.Ensure();
        AddChild(Ambience = new AudioStreamPlayer { Stream = Looped("res://demo/sounds/hall_loop.wav"), VolumeDb = -4f, Autoplay = true, Bus = AudioBuses.Ambience });
        Classes.StanceChanged += () => { if (Classes.Kit?.As<RogueKit>() != null) HitSounds.Play(Classes.InCombat ? "knife_draw" : "knife_away", GlobalPosition + Vector3.Up); }; // daggers aren't one of Weapons' own
        self.Wounds.Worsened += HearBone(self);
        // A brawl with music under it would go over the top
        if (AudioServer.GetBusEffectCount(0) == 0) AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { CeilingDb = -1f });
        AddChild(Music = new FightMusic { Classes = Classes });
        Weapons.HitAt += (what, _, damage) => { if (what is CombatDummy) Music.Stir(damage); };
        Hear(striker, self);
        striker.Started += strike =>
        {
            if (strike.Lands > 0f) Animator.WindUp(strike.Clip, strike.Lands, strike.WindUp);
            else if (strike.Clip != null) Animator.PlayMove(strike.Clip, strike.WindUp + strike.Recover);
            else if (strike.Both) Animator.ShoveOff(strike.WindUp + strike.Recover);
        };
        striker.Thrown += strike => { if (strike.Lands > 0f) Animator.FollowThrough(strike.Clip, strike.Lands, strike.Recover); };
        Classes.Performed += Animator.PlayMove;
        Weapons.PutAway += weapon => Animator.PlayMove(weapon switch { Weapon.Pistol => "pistol_away", Weapon.Knife => "knife_away", Weapon.Hammer => "hammer_away", Weapon.Sword => "sword_away", _ => "instrument_away" }, 0.45f);
        Weapons.ReloadStarted += () => Animator.PlayMove("reload_mag", Mathf.Max(Weapons.ReloadLeft, 0.4f));
        Classes.Heard += (name, at, volume, pitch) => HitSounds.Play(name, at, volume, pitch);
        Motor.Ragdoll.Grabbed += (what, _) => { Flash("Grab"); if (what is CombatDummy foe) _grabbed.Add(foe.Combatant); };
        Motor.Ragdoll.LetGo += _ => { if (!Motor.Ragdoll.IsHolding(0) && !Motor.Ragdoll.IsHolding(1)) _grabbed.Clear(); };
        self.Struck += (hit, result, damage) =>
        {
            if (result == HitResult.Evaded) return;
            _sinceHurt = 0f;
            if (hit.Source != null) Music.Stir(damage);
            HitImpact.React(Animator.Reel, self.LastHit, hit.Direction, Mathf.Clamp(0.15f + damage / 50f, 0.15f, 0.7f) * (result == HitResult.Blocked ? 0.4f : 1f));
            if (result == HitResult.Hit) Animator.Sounds.Say("grunt");
            if (result == HitResult.Hit) Flash($"Hit{(Wounds.Enabled && self.LastHit is { } part ? $" in the {Wounds.Name(part)}" : "")}, {damage:0} damage");
        };
        self.Wounds.Worsened += what => Flash(what);
        HearSword(Classes.Sword);
        Classes.Sword.Met += (kind, mine, at) =>
        {
            Flash(SwordWord(kind, mine));
            if (kind == BladeMeeting.Wall) Impact.Feel(at, 0.15f); else Impact.Feel(at, 0.4f, kind == BladeMeeting.Parry ? 1.4f : 1f);
        };
        Classes.Sword.LockEnded += won => Flash(won ? "Won the lock" : "Lost the lock");
        Classes.Sword.Disarmed += won => Flash(won ? "Disarm" : "Sword lost");
        self.Died += () =>
        {
            _outCold = OutColdTime;
            Classes.StandDown();
            Motor.StayDown = true;
            Motor.StartRagdoll(-GlobalBasis.X * 2f);
        };
        Weapons.Items.Add(WeaponItem.Own(Weapon.Hammer));
        Familiarity.SkillSpeed = Classes.SkillSpeed;
        // The demo has no weapon mods yet: the pause menu changes these weights, and how many parts are new
        foreach (var weapon in WeaponNames.Keys) Familiarity.SetWeight(weapon, 1f);
        UseFamiliarity = true;
        WoundMarks.On(Classes.Self, Weapons.Skeleton);
        Animator.Slip.Classes = Classes;
        AddChild(new PartGlow { Classes = Classes });
        Classes.PartCalled += part => Flash($"Aim: {Wounds.Name(part)}");
        AddChild(new StrikeArms { Classes = Classes, Ik = Weapons.Ik, Skeleton = Weapons.Skeleton, Slip = Animator.Slip });
        AddChild(new GrabGlow { Classes = Classes });
        LimpLimbs.On(Classes.Self, Weapons.Skeleton);
        SetUpProps();
        AddChild(SwordArms = new SwordArms { Sword = Classes.Sword, Ik = Weapons.Ik, Skeleton = Weapons.Skeleton, Offset = () => Smoother.Offset });
        AddChild(new KitProps { Classes = Classes, Skeleton = Weapons.Skeleton });
        AddChild(new StaffArms { Classes = Classes, Ik = Weapons.Ik, Skeleton = Weapons.Skeleton, Offset = () => Smoother.Offset });
        Hud.GetParent().AddChild(Pad = new PadPanel
        {
            Classes = Classes, Camera = Camera.Camera,
            TextNow = ButtonNow, JumpText = JumpNow, Note = StateNow,
            ActionNow = ActionNow,
            Extra = () => Kits.IsUsing ? $"Patching up {Kits.Progress * 100f:0}%" : $"Health kits {(Kits.Infinite ? "∞" : $"{Kits.Count}/{Kits.Most}")} ({MoveList.ButtonFor(HealAction, _usingPad)})",
        });
    }

    public SwordArms SwordArms { get; private set; }

    // Getting used to weapons. Kept through respawns, changes of class and the start menu, gone on quitting
    public WeaponFamiliarity Familiarity { get; } = StartMenu.Practice ?? new();
    public static readonly Dictionary<string, string> WeaponNames = new()
    {
        [WeaponFamiliarity.Pistol] = "Pistol", [WeaponFamiliarity.Knife] = "Knife", [WeaponFamiliarity.Daggers] = "Daggers", [WeaponFamiliarity.Unarmed] = "Unarmed", [WeaponFamiliarity.Hammer] = "Hammer", [WeaponFamiliarity.Sword] = "Sword", [WeaponFamiliarity.Sticks] = "Sticks", [WeaponFamiliarity.Staff] = "Staff",
    };

    public string NameOf(string weapon) => Weapons.Items.Find(i => i.Id == weapon) is { Made: not null } made ? made.Name : (Weapons.Items.Find(i => i.Id == weapon) is { Taken: true } ? "Taken " : "") + WeaponNames[WeaponFamiliarity.KindOf(weapon)];

    // Off is one health bar, for everyone
    public bool BodyParts
    {
        get => Wounds.Enabled;
        set
        {
            Wounds.Enabled = value;
            foreach (var node in GetTree().GetNodesInGroup(Combatant.Group)) if (node is Combatant c) c.Wounds.Reset();
        }
    }

    // Off leaves every weapon as it was made
    public bool UseFamiliarity
    {
        get => Weapons.Familiarity != null;
        set => Weapons.Familiarity = Classes.Striker.Familiarity = Classes.Sword.Familiarity = value ? Familiarity : null;
    }

    // Null with empty hands and no class
    public string WeaponInHand => Classes.Sword.Drawn ? Classes.Sword.Item.Id : Classes.Kit?.WeaponInHand ?? Weapons.IdInHand;

    public string FamiliarityText(string weapon)
    {
        if (!UseFamiliarity || weapon == null) return "";
        float lost = Familiarity.Rate == GainRate.Max ? 0f : Familiarity.LostToWeight(weapon), parts = Familiarity.Rate == GainRate.Max ? 0f : Familiarity.LostToParts(weapon);
        return $"{Familiarity.LevelName(weapon)} {Mathf.FloorToInt(Familiarity.Level(weapon) * 100f + 0.01f)}%{(lost >= 0.005f ? $" (new weight -{lost * 100f:0})" : "")}{(parts >= 0.005f ? $" (new parts -{parts * 100f:0})" : "")}";
    }

    private bool MovesLimbs => Motor.IsRagdolling || Motor.IsLimbClimbing;

    // The action each of the panel's rows is outside combat
    private string ActionNow(PadSlot slot) => slot switch
    {
        PadSlot.LT => MovesLimbs ? "limb_left_hand" : "aim", PadSlot.RT => MovesLimbs ? "limb_right_hand" : "attack",
        PadSlot.X => MovesLimbs ? "limb_left_leg" : "dash", PadSlot.Y => "jump",
        PadSlot.A => "slide", PadSlot.B => MovesLimbs ? "limb_right_leg" : "freerun", PadSlot.RB => "flip", PadSlot.LB => "ragdoll", _ => "sprint",
    };

    // What the buttons do outside combat, as things stand
    private string ButtonNow(PadSlot slot) => slot switch
    {
        _ when Classes.Self.HeldBy != null || !Classes.Self.IsAlive => "",
        PadSlot.LB => Motor.IsRagdolling ? "Let go to recover" : "Ragdoll (hold)",
        PadSlot.A when Motor.IsRagdolling => "Tuck",
        PadSlot.LT when MovesLimbs => "Left hand",
        PadSlot.RT when MovesLimbs => "Right hand",
        PadSlot.X when MovesLimbs => "Left leg",
        PadSlot.B when MovesLimbs => "Right leg",
        PadSlot.Y when Motor.IsRagdolling => "Spread out",
        PadSlot.Y when MovesLimbs => "Spring up",
        _ when Motor.IsRagdolling => "",
        PadSlot.X => Motor.IsProne ? (Motor.IsSupine ? "Roll onto front" : "Roll onto back") : Motor.IsCrouching ? "" : "Dash, lunge (hold)",
        PadSlot.Y => Classes.BlocksJump || Weapons.IsAiming ? "" : JumpNow(),
        PadSlot.B when Weapons.Current == Weapon.Pistol => "Reload",
        PadSlot.B => $"Mode: {ModeName}",
        PadSlot.A when Motor.IsFlipping && Motor.Flip is FlipKind.SideLeft or FlipKind.SideRight => Animator.TuckedAerials ? "Straighten (hold)" : "Tuck (hold)",
        PadSlot.A when Motor.IsOnZip && !Motor.IsZipping => "Slide down",
        PadSlot.A => Motor.IsOnLedge || Motor.IsHolding || Motor.IsLimbClimbing ? "Let go" : Motor.IsProne ? "Rise to a crouch" : Motor.IsCrouching ? "Stand, prone (hold)" : IsSprinting || Velocity.Length() > 3.5f ? "Slide" : "Crouch, prone",
        PadSlot.RB => FlipNow(),
        PadSlot.L3 => Motor.UseStamina ? $"Sprint ({Motor.SprintLasts:0} s)" : "Sprint",
        PadSlot.LT when PropHands.AimText != "" => PropHands.AimText,
        PadSlot.RT when PropHands.AttackText != "" => PropHands.AttackText,
        PadSlot.LT => Weapons.Current == Weapon.Hammer ? "" : Weapons.Current != Weapon.None ? "Aim" : MoveList.Fill(_usingPad ? "Weapon: {weapon_next}" : "Weapon: {pistol}, {knife}, {hammer}", _usingPad),
        PadSlot.RT => Weapons.Current switch { Weapon.Pistol => "Shoot", Weapon.Knife => Weapons.IsAiming ? "Throw" : "Slash", Weapon.Hammer => "Swing", _ => "" },
        _ => "",
    };

    private string ModeName => Motor.Mode switch { LocomotionMode.Parkour => "Parkour", LocomotionMode.Freerun => "Free-running", _ => "Default" };

    private string FlipNow()
    {
        bool Can(Maneuver move) => Motor.Row.Has(move) && Motor.Allows(move);
        if (Motor.IsHandstanding) return "Over and out";
        if (Motor.IsOnBar) return Can(Maneuver.Flyaway) ? "Flyaway" : "";
        if (Motor.IsOnLedge || Motor.IsCrouching && !Motor.IsProne) return Can(Maneuver.Handstand) ? "Handstand" : "";
        if (Motor.IsCrouching) return "";
        if (Motor.IsFlipping) return Can(Maneuver.Layout) ? "Hold: straight" : "";
        if (Input.IsActionPressed("left") || Input.IsActionPressed("right"))
        {
            string name = MoveName(Motor.SideManeuver);
            return char.ToUpper(name[0]) + name[1..];
        }
        if (new Vector2(Velocity.X, Velocity.Z).Length() <= 2.5f) return "Backflip";
        return Motor.IsFreerunning && Can(Maneuver.Handspring) ? "Handspring" : "Round-off";
    }

    private string JumpNow()
    {
        if (Motor.IsHandstanding) return "Over and out";
        if (Motor.OnBack && Motor.HasKipUp) return "Kip-up";
        if (Motor.IsRagdolling) return "Spread out";
        if (Motor.IsLimbClimbing) return "Spring up";
        if (Motor.IsOnLedge) return "Climb up";
        if (Motor.IsHolding) return "Leap off";
        if (Motor.IsCrouching) return "Stand up";
        if (Animator.Hints.Next is { } next) { string name = MoveName(next.Move); return char.ToUpper(name[0]) + name[1..]; }
        return IsOnFloor() ? "Jump" : "";
    }

    private string Rounds => $"{Weapons.Ammo}/{(Weapons.InfiniteAmmo ? Weapons.MagazineSize : Weapons.Reserve)}";

    private string StateNow() => Motor.IsRagdolling ? "limp" : Motor.IsLimbClimbing ? "limb climbing" : Motor.IsSupine ? "prone, face up" : Motor.IsProne ? "prone" : Motor.IsTakingCover ? Motor.IsLowCover ? "behind cover" : "against the wall" : Motor.IsCrouching ? "crouched" : Weapons.Current switch
    {
        Weapon.Pistol => GameMode.Debug ? $"pistol {Rounds}" : "pistol", Weapon.Knife => Weapons.InfiniteKnives ? "knives" : $"knives {Weapons.Knives}", Weapon.Hammer => "hammer", _ => "unarmed",
    };

    // A fighter's blows, whoever throws them
    private void Hear(Striker striker, Combatant fighter)
    {
        Vector3 Chest(Combatant c) => c.Body.GlobalPosition + Vector3.Up * 1.25f;
        Impact.Watch(fighter);
        striker.Started += strike =>
        {
            if (strike.Cry) { HitSounds.Say("war_cry", fighter.Body, 2f); return; }
            HitSounds.Play("swing", Chest(fighter), strike.Blade ? -4f : -7f, strike.WindUp > 0.15f ? 0.85f : 1.1f);
            if (fighter.Body == this && strike.Damage >= 14f) Animator.Sounds.Say("effort");
        };
        striker.Landed += (strike, target, result) =>
        {
            if (strike.Cry) return;
            bool steel = strike.Blade || target.Armed;
            if (result == HitResult.Blocked) HitSounds.Play(steel ? "clang" : "punch", Chest(target), steel ? 0f : -5f, steel ? 1f : 0.8f);
            else if (result == HitResult.Hit) HitSounds.Play(strike.Blade ? "cut" : "punch", Chest(target), strike.Damage >= 14f ? 2f : -1f, strike.Damage >= 14f ? 0.9f : 1.05f);
        };
    }

    // An enemy: their steps, cries and falls
    private static string SwordWord(BladeMeeting kind, bool mine) => kind switch
    {
        BladeMeeting.Lock => "Blades locked", BladeMeeting.Wall => "Hit the wall", BladeMeeting.Block => mine ? "Blocked" : "Block",
        BladeMeeting.Parry => mine ? "Parried" : "Parry", BladeMeeting.Beat => mine ? "Beat" : "Your blade is beaten aside", _ => mine ? "Your blade is caught" : "Crossguard catch",
    };

    private void HearSword(Sword sword)
    {
        Vector3 Chest() => sword.Fighter.Body.GlobalPosition + Vector3.Up * 1.25f;
        sword.Swung += thrust => HitSounds.Play("sword_swing", Chest(), thrust ? -2f : 0f, thrust ? 1.15f : 1f);
        sword.DrawnChanged += drawn => { if (drawn || sword.Fighter.IsAlive) HitSounds.Play(drawn ? "sword_draw" : "sword_away", Chest()); };
        sword.Cut += (foe, result, damage) => HitSounds.Play(result == HitResult.Blocked ? "sword_clash" : "cut", foe.Body.GlobalPosition + Vector3.Up * 1.25f, 1f);
        sword.Met += (kind, mine, at) =>
        {
            if (mine) HitSounds.Play(kind switch { BladeMeeting.Parry => "sword_parry", BladeMeeting.Lock or BladeMeeting.Catch => "sword_lock", BladeMeeting.Wall => "sword_wall", _ => "sword_clash" }, at, 1f);
        };
        sword.LockEnded += won => { if (won) HitSounds.Play("scuffle", Chest()); };
        sword.Disarmed += won => { if (won) HitSounds.Play("sword_parry", Chest(), 0f, 0.92f); };
    }

    private Action<string> HearBone(Combatant who) => what => { if (what.StartsWith("Broken")) HitSounds.Play("bone", who.Body.GlobalPosition + Vector3.Up); };

    private void HearFoe(CombatDummy foe)
    {
        if (foe.Sword != null) HearSword(foe.Sword);
        foe.Combatant.Wounds.Worsened += HearBone(foe.Combatant);
        foe.Stepped += on => Animator.Sounds.PlayFor(foe, "step_" + on, -6f);
        foe.Combatant.Struck += (hit, result, damage) => { if (hit.Source == Classes.Self && result != HitResult.None) Music.Stir(damage); if (result == HitResult.Hit && damage >= 4f && foe.Combatant.IsAlive) HitSounds.Say("hurt", foe); };
        foe.Combatant.Died += () =>
        {
            HitSounds.Say("death", foe);
            if (foe.Combatant.Floored <= 0f && !foe.Combatant.Carried) After(0.5f, () => { if (IsInstanceValid(foe)) HitSounds.Play("body_fall", foe.GlobalPosition); });
        };
    }

    private void After(float seconds, Action what) => CreateTween().TweenCallback(Callable.From(what)).SetDelay(seconds);

    private static AudioStream Looped(string path)
    {
        var sound = GD.Load<AudioStreamWav>(path);
        (sound.LoopMode, sound.LoopEnd) = (AudioStreamWav.LoopModeEnum.Forward, (int)(sound.GetLength() * sound.MixRate));
        return sound;
    }

    // Easiest first, by how tight the timing is and how much there is to keep track of: six easy, eleven in between, eight hard
    public static readonly string[] ClassNames = { "None", "Brawler", "Fighter", "Shieldbearer", "Boxer", "Karate", "Generalist",
        "Taekwondo", "Staff Fighter", "Rogue", "Ranger", "Gunslinger", "Monk", "Stick Fighter", "Sorcerer", "Wizard", "Trapper", "Tinkerer",
        "Grappler", "Jiu-Jitsu Fighter", "Duelist", "Luchador", "Capoeirista", "Bard", "Cartomancer", "Gymnast" };

    public static ClassKit KitNamed(string name) => name switch { "Fighter" => new FighterKit(), "Duelist" => new DuelistKit(), "Rogue" => new RogueKit(), "Grappler" => new GrapplerKit(), "Jiu-Jitsu Fighter" => new JiuJitsuKit(), "Gunslinger" => new GunslingerKit(),
        "Ranger" => new RangerKit(), "Monk" => new MonkKit(), "Boxer" => new BoxerKit(), "Karate" => new KarateKit(), "Taekwondo" => new TaekwondoKit(), "Capoeirista" => new CapoeiristaKit(), "Brawler" => new BrawlerKit(), "Gymnast" => new GymnastKit(),
        "Sorcerer" => new SorcererKit(), "Trapper" => new TrapperKit(), "Tinkerer" => new TinkererKit(), "Bard" => new BardKit(), "Wizard" => new WizardKit(), "Cartomancer" => new CartomancerKit(), "Generalist" => new GeneralistKit(), "Stick Fighter" => new StickFighterKit(), "Shieldbearer" => new ShieldbearerKit(), "Staff Fighter" => new StaffFighterKit(), "Luchador" => new LuchadorKit(), _ => null };

    // Every class's buttons, for mixing
    public static readonly System.Lazy<Skill[]> Skills = new(() => ClassNames.Select(KitNamed).Where(k => k != null).SelectMany(k => { var skills = SkillBook.Of(k); k.Discard(); return skills; }).ToArray());

    public Loadout Loadout { get; private set; }     // null without a class

    // The class as it is, whatever was mixed in before
    public void UseClass(string name) => UseLoadout(ClassNames.Skip(1).Contains(name) ? new Loadout(name, Skills.Value) : null);

    // Call it again after changing the loadout
    public void UseLoadout(Loadout loadout)
    {
        Loadout = loadout;
        Classes.Use(loadout?.Kit(KitNamed));
        if (GameMode.Debug) ApplyMode();
        Motor.Mode = Classes.Kit?.Definition.Agility >= 12 ? LocomotionMode.Parkour : LocomotionMode.Default;
        CombatDummy.Dress(Visual, Classes.Kit?.Definition.Shirt);
        if (Classes.Kit?.As<GunslingerKit>() is { } gunslinger) gunslinger.Time = SlowMotion;
        foreach (var kit in Classes.Kit is MixKit mix ? mix.Kits : [Classes.Kit]) if (kit?.Hold is { } hold) Follow(kit, hold);
    }

    // What a hold does, to be heard and seen
    private void Follow(ClassKit kit, Hold hold)
    {
        hold.Taken += () => HitSounds.Play("seize", GlobalPosition + Vector3.Up * 1.2f);
        hold.MoveStarted += move =>
        {
            HitSounds.Play("scuffle", GlobalPosition + Vector3.Up);
            Animator.Sounds.Say("effort");
            Flash((kit as IHolds)?.NameOf(move) ?? Hold.NameOf(move));
            if (move is HoldMove.Suplex or HoldMove.BellyToBack) Animator.Suplex(hold.SuplexTime);
            else if (hold.ClipOf(move) is { } clip) Animator.Wrestle(clip, hold.TimeOf(move) / 0.55f);
        };
        hold.Shifted += place => { Flash(Hold.NameOf(place)); HitSounds.Play("scuffle", GlobalPosition + Vector3.Up * 0.3f); };
        hold.Broke += () => { Flash("They got loose"); HitSounds.Play("scuffle", GlobalPosition + Vector3.Up, 2f, 1.1f); };
        hold.Yanked += _ => { Flash("Yank"); HitSounds.Play("seize", GlobalPosition + Vector3.Up * 1.2f, 0f, 1.15f); Animator.Sounds.Say("effort"); };
        hold.Pinned += against => { Flash(against == Against.Wall ? "Wall pin" : "Over the edge"); HitSounds.Play(against == Against.Wall ? "body_fall" : "seize", GlobalPosition + Vector3.Up * 1.2f); };
        hold.Cracked += foe => { if (foe.Yielded > 0f) Flash("They give up"); };
        hold.Landed += _ => { HitSounds.Play("slam", GlobalPosition + Vector3.Up * 0.3f, 2f); HitSounds.Play("body_fall", GlobalPosition + Vector3.Up * 0.3f, -2f); };
        hold.LockedOn += what => { Flash(what.Name); HitSounds.Play("seize", GlobalPosition + Vector3.Up * 0.6f, 0f, 0.85f); Animator.Sounds.Say("effort"); };
        hold.Snapped += (_, foe, zone) => { Flash(zone switch { BodyZone.LeftArm => "Left arm", BodyZone.RightArm => "Right arm", BodyZone.LeftLeg => "Left leg", _ => "Right leg" } + " broken"); Crack(foe); };
        hold.Finished += (what, foe) => { Flash(what.Ends == LockEnd.Choke ? "Out cold" : "Neck broken"); if (what.Ends == LockEnd.Twist) Crack(foe); };
        if (kit is not IHolds grappler) return;
        grappler.Performed += (clip, seconds) =>
        {
            Animator.Wrestle(clip, seconds);
            if (clip == "taunt") HitSounds.Say("taunt", this);
            if (clip is "clothesline" or "dropkick" or "headbutt" or "taunt" or "elbow_drop") Flash(clip == "elbow_drop" ? "Flying elbow" : char.ToUpper(clip[0]) + clip[1..]);
        };
        grappler.Struck += (foe, damage) => HitSounds.Play("punch", foe.Body.GlobalPosition + Vector3.Up, damage >= 14f ? 2f : -1f, damage >= 14f ? 0.85f : 1.05f);
        if (grappler is not GrapplerKit wrestler) return;
        wrestler.Slammed += foe => { HitSounds.Play("slam", foe.Body.GlobalPosition, 2f); HitSounds.Play("body_fall", foe.Body.GlobalPosition, -2f); };
        wrestler.Disarmed += foe => { Flash("Disarm"); HitSounds.Play("ring", foe.Body.GlobalPosition + Vector3.Up, -3f, 1.2f); };
    }

    private void Crack(Combatant foe) => HitSounds.Play("punch", foe.Body.GlobalPosition + Vector3.Up * 0.5f, 3f, 1.9f);

    // A swordsman and a practice post, there once someone goes to them
    public static readonly Vector3 SwordYard = new(68f, 0.1f, 30f);
    private bool _yardOpen;

    private void OpenSwordYard()
    {
        if (_yardOpen) return;
        _yardOpen = true;
        var foe = new CombatDummy { Mode = DummyMode.Sword, Position = SwordYard + new Vector3(2.5f, -0.05f, -4f), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        var rig = new SwordRig { Position = SwordYard + new Vector3(-2.5f, -0.1f, -4f), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        GetParent().AddChild(foe);
        GetParent().AddChild(rig);
        Hear(foe.Striker, foe.Combatant);
        HearFoe(foe);
        HearSword(rig.Sword);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseMotion m && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            if (Classes.TakesLook) { Classes.Kit.Swept(m.Relative); return; }
            if (Classes.Steering) { Classes.SteerBy(m.Relative); return; }
            if (Classes.Calling) { Classes.CallBy(m.Relative); return; }
            if (!Motor.IsWallJumping && !Classes.FacesTarget) RotateY(-m.Relative.X * MouseSensitivity * (Weapons.IsAiming ? AimLookSpeed : 1f));
            Camera.AddPitch(-m.Relative.Y * MouseSensitivity * (Weapons.IsAiming ? AimLookSpeed : 1f));
        }
        if (e is InputEventJoypadButton || e is InputEventJoypadMotion { AxisValue: > 0.3f or < -0.3f }) _usingPad = true;
        else if (e is InputEventKey or InputEventMouseButton) _usingPad = false;

        if (e is InputEventMouseButton { Pressed: true })
            Input.MouseMode = Input.MouseModeEnum.Captured;

        if (ButtonMap.Hit(e, "agility_up")) Motor.Agility.Rating = Mathf.Min(Motor.Agility.Rating + 1, AgilityTable.Max);
        if (ButtonMap.Hit(e, "agility_down")) Motor.Agility.Rating = Mathf.Max(Motor.Agility.Rating - 1, AgilityTable.Min);
        // On one button, as the pad's Back comes, a tap changes the view and holding it starts over
        if (ButtonMap.Share("camera_view", "reset", e))
        {
            if (ButtonMap.Hit(e, "camera_view")) _backHeld = 0f;
            else if (_backHeld >= 0f && e.IsActionReleased("camera_view")) { _backHeld = -1f; NextView(); }
        }
        else if (ButtonMap.Hit(e, "camera_view")) NextView();
        else if (ButtonMap.Hit(e, "reset")) Respawn();
        if (ButtonMap.Hit(e, "sprint_toggle") && !(Classes.KitHasButtons && Classes.Kit.ClaimsSprintToggle)) _sprintToggled = !_sprintToggled;
    }

    private void NextView()
    {
        Camera.Cycle();
        Flash(ViewName());
    }

    public override void _PhysicsProcess(double delta)
    {
        // Let go in the pause menu counts as neither
        if (_backHeld >= 0f && !Input.IsActionPressed("camera_view")) _backHeld = -1f;
        if (_backHeld >= 0f && (_backHeld += (float)delta) >= HoldToReset) { _backHeld = -1f; Respawn(); }
        float dt = (float)delta;
        float yaw = Rotation.Y;
        Look(dt / (float)Engine.TimeScale); // looking round stays quick in slow motion
        Smoother.Turned(Classes.FacesTarget ? Mathf.AngleDifference(yaw, Rotation.Y) : 0f);
        Vector2 input = Input.GetVector("left", "right", "forward", "backward");
        Vector3 wishDir = Motor.Stagger((GlobalBasis * new Vector3(input.X, 0f, input.Y)).Normalized());

        // Knockback is added on top of walking, so take out last frame's before working out this one's
        Vector3 v = Velocity;
        if (_push != Vector3.Zero) v -= _push.Normalized() * Mathf.Clamp(v.Dot(_push.Normalized()), 0f, _push.Length());
        Classes.Sprinting = IsSprinting;
        (Classes.AimPitch, Classes.Running) = (Camera.Pitch, IsSprinting && new Vector2(v.X, v.Z).Length() > BaseRunSpeed * 0.8f);
        Classes.StickPush = input.Length();
        Classes.Tick(dt, wishDir);
        Motor.MustCrawl = Classes.Self.Crawling;
        HoldMode();
        ReadReload(dt);
        ReadWheel(dt);
        Carried.Shown = Classes.Kit == null;
        KeepHold();
        if (Classes.FlickPull > 0f && HitImpact.Rules.Rumble > 0f) foreach (int pad in Input.GetConnectedJoypads()) Input.StartJoyVibration(pad, Classes.FlickPull * HitImpact.Rules.Rumble, 0f, 0.05f);
        Music.Threatened = _foes.Exists(foe => foe.Combatant.IsAlive && foe.Brain.Fighting);
        _sinceHurt += dt;
        if (!Classes.Self.IsAlive)
        {
            if ((_outCold -= dt) <= 0f) { Respawn(); return; }
            wishDir = Vector3.Zero;
        }
        else if (_sinceHurt > HealDelay && !(Wounds.Enabled && Classes.Self.Wounds.Bleeding))
        {
            // By itself only back on the feet. The rest takes a health kit
            float upTo = Classes.Self.MaxHealth * (GameMode.Debug ? 1f : HealsTo);
            if (Classes.Self.Health < upTo) Classes.Self.Health = Mathf.Min(upTo, Classes.Self.Health + HealRate * dt);
            Classes.Self.Wounds.Mend(dt);
        }
        Classes.Shover.Tick(dt, v, wishDir);
        float speed = GaitSpeed(input) * Classes.MoveScale * PropHands.MoveScale * Kits.MoveScale;
        Camera.Aiming = Weapons.IsAiming;
        Camera.Steady = Weapons.IsRaised;
        Camera.Leaned = Classes.LeanedOut;
        Weapons.Lean = Classes.LeaningOut > 0f ? Animator.Slip.Shoulder(1) : Vector3.Zero;      // the hips are in the model already
        Weapons.Sway = Camera.Sway;
        (Weapons.Unsteady, Weapons.Fumble, Motor.WeakArms) = (Classes.Self.Wounds.Unsteady, Classes.Self.Wounds.Fumble, Classes.Self.Wounds.ArmsHurt == 2);
        (Motor.HurtArms, Motor.HurtLegs) = (Classes.Self.Wounds.ArmsHurt, Classes.Self.Wounds.LegsHurt);
        Motor.BadHand = Motor.HurtArms != 1 ? -1 : Classes.Self.Wounds.Crippled(BodyZone.LeftArm) || Classes.Self.Wounds.Broken(BodyZone.LeftArm) ? 0 : 1;
        Weapons.FirstPerson = Camera.Inside;
        Camera.Sprinting = IsSprinting && new Vector2(v.X, v.Z).Length() > Motor.ScaleGroundSpeed(BaseRunSpeed) * 1.05f;
        float lerp = IsOnFloor() ? GroundLerp * Classes.Grip : Motor.ScaleAirControl(BaseAirLerp);
        Vector3 target = wishDir * speed;
        v.X = Mathf.Lerp(v.X, target.X, 1f - Mathf.Exp(-lerp * dt));
        v.Z = Mathf.Lerp(v.Z, target.Z, 1f - Mathf.Exp(-lerp * dt));
        if (!IsOnFloor()) v.Y -= _gravity * dt;
        v += _push = Classes.Self.Push;

        Motor.FaceView = Camera.View == CameraView.FirstPerson || Weapons.IsRaised || Classes.FacesView;
        (Motor.CoverReady, Motor.CoverAiming) = (Weapons.Current != Weapon.None && !IsSprinting, Weapons.IsAiming || Weapons.IsRaised);
        var step = Motor.Step(delta, v, wishDir);
        if (!step.TookOver)
        {
            v = step.Velocity;
            if (Classes.TakeLeap() || (step.Jump && !Classes.BlocksJump && !(Weapons.IsAiming && IsOnFloor())))
            {
                v.Y = JumpVelocity * Motor.JumpScale();
                Jumped?.Invoke();
            }
            Velocity = v;
            MoveAndSlide();
            Classes.Shover.Pushed(Prop.RunInto(this, v));
        }
        else _push = Vector3.Zero;

        if (GlobalPosition.Y < -20f) Respawn();
        UpdateHud(dt);
    }

    // Whoever a limp player has hold of can't get on with anything
    private void KeepHold()
    {
        if (!Motor.IsRagdolling) { _grabbed.Clear(); return; }
        foreach (var foe in _grabbed) if (IsInstanceValid(foe)) foe.Stunned = Mathf.Max(foe.Stunned, 0.4f);
    }

    private void Look(float dt)
    {
        Vector2 stick = Classes.TakesLook || Classes.Steering || Wheel.IsOpen ? Vector2.Zero : Classes.LookStick;     // the class or the blade has it
        stick *= stick.Length(); // finer control near the centre
        stick *= AimLook(_usingPad);
        if (Classes.FacesTarget)
        {
            Vector3 aim = Classes.Aim;
            if (Classes.Swinging && Classes.Striker.TurnRate > LockTurnSpeed) Rotation = new Vector3(0f, Classes.SwingYaw(dt), 0f);
            else Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-aim.X, -aim.Z), Mathf.Min(LockTurnSpeed, Classes.Striker.TurnRate) * dt), 0f);
        }
        else if (!Motor.IsWallJumping && !Classes.Calling) RotateY(-stick.X * StickLookSpeed.X * dt);
        if (Classes.Called is { } part && Classes.Calling)
        {
            // The stick picks the part, and the camera keeps them in view, a little toward it
            Vector3 to = (Classes.Target.PointOn(part) + Classes.Target.PointOn(BodyZone.Torso)) * 0.5f - Camera.Camera.GlobalPosition;
            Camera.AddPitch((Mathf.Atan2(to.Y, (to with { Y = 0f }).Length()) - Camera.Pitch) * (1f - Mathf.Exp(-5f * dt)));
        }
        else if (!Classes.Calling) Camera.AddPitch(-stick.Y * StickLookSpeed.Y * dt);
    }

    // How far the stick is pushed sets the gait: slow walk, walk, then run. Keys always push fully.
    private float GaitSpeed(Vector2 input)
    {
        float push = Mathf.Min(input.Length(), 1f);
        if (push < 0.5f || input.Y > -0.3f) _sprintToggled = false;
        IsSprinting = push > 0.5f && input.Y < -0.3f && (_sprintToggled || Input.IsActionPressed("sprint")) && Classes.Self.Wounds.LegsHurt == 0;
        if (IsSprinting) return Motor.ScaleSprintSpeed(BaseRunSpeed);
        if (Input.IsActionPressed("walk")) push = Mathf.Min(push, 0.65f);

        float speed = push <= 0.35f ? Mathf.Lerp(0.3f, SlowWalkSpeed, push / 0.35f)
            : push <= 0.65f ? Mathf.Lerp(SlowWalkSpeed, WalkSpeed, (push - 0.35f) / 0.3f)
            : Mathf.Lerp(WalkSpeed, BaseRunSpeed, (push - 0.65f) / 0.35f);
        // Nobody runs backward: facing the view, stepping back tops out at a quick walk
        if (Motor.FaceView && input.Y > 0.3f) speed = Mathf.Min(speed, BackSpeed);
        return Motor.ScaleGroundSpeed(speed);
    }

    private static string MoveName(Maneuver move) => move switch
    {
        Maneuver.WallKick => "wall kick", Maneuver.WallRun => "wall run", Maneuver.WallClimb => "wall climb", Maneuver.WallSpin => "wallspin",
        Maneuver.SideAerial => "side aerial", Maneuver.OneHandCartwheel => "one-handed cartwheel", Maneuver.KipUp => "kip-up", Maneuver.KongSpring => "kong handspring",
        Maneuver.GiantSwing => "giant swing", Maneuver.ReleaseMove => "release move", Maneuver.RoundOff => "round-off", Maneuver.FrontFlip => "front flip",
        Maneuver.LedgeJump => "ledge jump", Maneuver.PrecisionJump => "precision jump", Maneuver.CatLeap => "cat leap", Maneuver.TicTac => "tic-tac", Maneuver.CornerSwing => "corner swing", _ => move.ToString().ToLower(),
    };

    private string ViewName() => Camera.View switch
    {
        CameraView.OverShoulder => "Over the shoulder",
        CameraView.FirstPerson => "First person",
        _ => "Third person",
    };

    // Moves the player to a test station, and makes it the reset point.
    // Where to come back to from now on
    public void Checkpoint(Vector3 position, float yaw) => (_spawn, _spawnYaw) = (position, yaw);

    public void GoTo(Vector3 position, float yaw, int rating)
    {
        (_spawn, _spawnYaw) = (position, yaw);
        if (position == SwordYard) OpenSwordYard();
        if (Classes.Kit == null && !GameMode.Debug) Motor.Agility.Rating = rating;
        Respawn();
    }

    public void Respawn()
    {
        GlobalPosition = _spawn;
        Velocity = Vector3.Zero;
        Rotation = new Vector3(0f, _spawnYaw, 0f);
        Camera.ResetPitch();
        _sprintToggled = false;
        Motor.StayDown = false;
        Motor.CancelAll();
        Weapons.Restock();
        PropHands.PutDown();
        PropSpots?.Mend();
        _sinceHurt = 100f;
        Classes.StandDown();
        Classes.Self.Restore();
        Kits.Refill();
        _push = Vector3.Zero;
    }

    private void UpdateHud(float dt)
    {
        if (Hud == null) return;
        if (_eventTimer > 0f) _eventTimer -= dt;
        var row = Motor.Row;
        Vector3 flat = new Vector3(Velocity.X, 0f, Velocity.Z);
        // The stat block only changes with the row/magic/freerunning; rebuilding it
        // (and the unlocked join) every physics frame was steady string churn.
        if (_hudHeadFor != (row, Motor.AllowMagic, Motor.IsFreerunning))
        {
            _hudHeadFor = (row, Motor.AllowMagic, Motor.IsFreerunning);
            _hudHead =
                $"Agility {row.Rating} ({row.Label}){(Motor.AllowMagic ? "   MAGIC" : "")}{(Motor.IsFreerunning ? "   FREE-RUNNING" : "")}\n" +
                $"Unlocked: {string.Join(", ", row.Unlocked)}\n";
            _hudStats =
                $"   Vault {row.VaultHeight:0.00} m   Mantle reach {row.MantleMaxHeight:0.00} m above feet\n" +
                $"Wall kicks {row.WallKicks}   Air dashes {row.AirDashes}   Dash cooldown {row.DashCooldown:0.0}s\n" +
                $"Slide {row.SlideTime:0.00}s   Wall runs {row.WallRuns} x {row.WallRunTime:0.0}s\n";
        }
        Hud.Text = _hudHead +
            $"Speed {flat.Length():0.0} m/s" + _hudStats +
            (MetersOnScreen && Motor.UseStamina && Motor.Stamina < 1f ? $"Stamina {Motor.Stamina * 100f:0}%\n" : "") +
            (MetersOnScreen && Motor.LimitedGrip && Motor.Grip < 1f ? $"Grip {Motor.Grip * 100f:0}%, {Motor.Grip * row.GripTime:0} s left\n" : "") +
            (Motor.IsHanging ? Say("On ledge: sideways to shimmy, {jump} up / to the side / away, {slide} drop") : "") +
            (Motor.IsLimbClimbing ? Say("Climbing: push to move. Hold {limb_left_hand}, {limb_right_hand}, {limb_left_leg} or {limb_right_leg} to place one limb. {jump} springs up, {slide} lets go") : "") +
            (Motor.IsOnBar ? Say("On bar: push with the swing, {jump} lets go, {slide} drops") : "") +
            (Motor.IsOnPole ? Say("On pole: forward climbs, back climbs down, sideways to go round, {jump} leaps, {slide} slides down") : "") +
            (Motor.IsOnZip ? Say(Motor.IsZipping ? "Sliding: {slide} lets go, {jump} leaps off" : "On a line: push to climb along it, {slide} slides down, {jump} leaps off") : "") +
            (Motor.IsOnPipe ? Say("On pipe: forward and back move, {jump} climbs on top, or leaps while moving, {slide} drops") : "") +
            (Motor.IsBalancing ? $"Balance [{Meter(Motor.Lean)}]\n" : "") +
            (Motor.IsRagdolling ? Say("Limp: {slide} tuck, {jump} spread, hold {ragdoll} to stay limp, let go to recover. {limb_left_hand}, {limb_right_hand}, {limb_left_leg}, {limb_right_leg} move one limb; a hand grabs what it reaches") : "") +
            (Weapons.Current == Weapon.Pistol && GameMode.Debug ? $"Pistol {(Weapons.IsReloading ? "reloading" : Rounds)}   {(Classes.Kit == null ? FamiliarityText(WeaponInHand) : "")}\n" : Weapons.Current == Weapon.Knife ? $"{(Weapons.Item.Made != null ? Weapons.Item.Name : Weapons.Item.Taken ? "Taken knife" : "Knives")} {(Weapons.InfiniteKnives ? "unlimited" : Weapons.Knives)}   {(Classes.Kit == null ? FamiliarityText(WeaponInHand) : "")}\n" : Weapons.Current == Weapon.Hammer ? $"{Weapons.Item.Name}   {FamiliarityText(WeaponInHand)}\n" : "") +
            (!PropHands.Listening ? "" : PropHands.Held is { } prop ? Say(prop.Kind.Heavy ? $"Carrying a {prop.Kind.Name}: {{attack}} throws, tap {{aim}} to put it down" : $"Holding a {prop.Kind.Name}: {{attack}} swings, hold {{aim}} and {{attack}} to throw, tap {{aim}} to put it down") : PropHands.Near is { } near ? Say($"{{attack}} picks up the {near.Kind.Name}") : "") +
            (Classes.Kit != null && UseFamiliarity ? $"{NameOf(WeaponInHand)}   {FamiliarityText(WeaponInHand)}\n" : "") +
            (SlowMotion.IsSlow ? "SLOW MOTION\n" : "") +
            $"Momentum {Bars[Mathf.Clamp(Mathf.RoundToInt(Motor.Momentum * 20f), 0, 20)]}\n" +
            (MetersOnScreen ? $"Last: {(_eventTimer > 0f ? _lastEvent : "-")}\n" : "") +
            (Task != "" ? "\n" + MoveList.Fill(Task, _usingPad) : "");
        Pad.UsingPad = _usingPad;
        _help.Text = Help();
    }

    private (AgilityRow row, bool magic, bool free) _hudHeadFor;
    private string _hudHead = "", _hudStats = "";
    private static readonly string[] Bars = Enumerable.Range(0, 21).Select(n => new string('|', n)).ToArray();
    private (bool pad, bool noKit, int version, bool nintendo) _helpFor;
    private string _helpText;

    private string Help()
    {
        var key = (_usingPad, Classes.Kit == null, ButtonMap.Version, PadButtons.NintendoStyle);
        if (_helpText != null && _helpFor == key) return _helpText;
        _helpFor = key;
        return _helpText = HelpText();
    }

    private string HelpText()
    {
        string walk = string.Join(", ", new[] { "forward", "left", "backward", "right" }.Select(a => MoveList.ButtonFor(a, false)));
        string camera = !ButtonMap.Of("reset", _usingPad).Any(e => e.IsAction("camera_view")) ? "{camera_view} camera, {reset} start over" : "{camera_view} camera, hold it to start over";
        return MoveList.Fill(_usingPad
            ? $"{{weapon_next}} weapon or sword, hold for the wheel, {{slowmo}} slow motion\n{{heal}} health kit, {{capture_record}} record\n{camera}, {{pause}} pause, moves and test stations"
            : (Classes.Kit == null ? $"{(walk.Length == 10 ? walk.Replace(", ", "") : walk)} move, {{walk}} walk, {{prone}} prone, {{pistol}} pistol, {{knife}} knife, {{hammer}} hammer, {{heal}} health kit, {{slowmo}} slow motion, {{agility_down}} / {{agility_up}} agility\n" : "{shared_sword} sword or the class's own weapons\n")
                + $"{camera}, {{pause}} pause, moves and test stations\n{{capture_photo}} photo, {{capture_record}} record, {{capture_hide}} hide this", _usingPad);
    }

    private string Say(string text) => MoveList.Fill(text + "\n", _usingPad);

    // A dot sliding between the two ends
    private static readonly string[] Meters = Enumerable.Range(0, 21).Select(i => new string('-', i) + "O" + new string('-', 20 - i)).ToArray();
    private static string Meter(float lean) => Meters[Mathf.Clamp(Mathf.RoundToInt((lean + 1f) * 10f), 0, 20)];

    public void Found(string what) { Flash(what); HitSounds.Play("seize", GlobalPosition + Vector3.Up, -4f, 1.4f); }

    public void Flash(string name) { _lastEvent = name; _eventTimer = MetersOnScreen ? 1.2f : 0f; }
}
