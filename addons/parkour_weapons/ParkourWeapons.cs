using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourWeapons;

public enum Weapon { None, Pistol, Knife, Hammer, Sword }

// Anything that can be hurt by a shot, a slash or a thrown knife
public interface IDamageable
{
    float TakeHit(float damage, Vector3 point, Vector3 direction);  // the damage done: 0 if it missed its mark or was already down
    float TakeBlow(float damage, Vector3 point, Vector3 direction) => TakeHit(damage, point, direction);     // the same from something blunt
    float TakeCut(float damage, Vector3 point, Vector3 direction, Vector3 along) => TakeHit(damage, point, direction);  // and from an edge drawn along it
    float TakePierce(float damage, Vector3 point, Vector3 direction, float depth) => TakeHit(damage, point, direction);     // and from something that goes this far in, metres
}

// Part of a building: it stands still, so knives hold in it and make a handhold, and it answers 0 to everything as nobody was hurt
public interface IStructure : IDamageable
{
    bool IsSolidAt(Vector3 point, Vector3 direction);       // still there, after what has hit it so far
    void TakeBlast(Vector3 at, float radius, float damage, float arc, Vector3 facing);      // everything in reach, except the floor under it
    object Whole { get; }                                   // the same for every part of one building, so that a blast reaches it once
}

// A pistol, throwing knives and a hammer that work alongside every ParkourMotor move. The right arm is posed by HandIK over
// whatever the body is doing, so no weapon animations are needed. Where a move needs a hand, the left one does it.
public partial class ParkourWeapons : Node3D
{
    public ParkourMotor Motor { get; set; }
    public HandIK Ik { get; set; }
    public LedgeHands Hands { get; set; }
    public Skeleton3D Skeleton { get; set; }
    public Camera3D Camera { get; set; }

    public StringName AttackAction { get; set; } = "attack";
    public StringName AimAction { get; set; } = "aim";
    public StringName PistolAction { get; set; } = "pistol";
    public StringName KnifeAction { get; set; } = "knife";
    public StringName HammerAction { get; set; } = "hammer";
    public StringName NextAction { get; set; } = "weapon_next";

    public int MagazineSize { get; set; } = 12;
    public bool InfiniteAmmo { get; set; } = true;
    public int Magazines { get; set; } = 3;             // spare ones carried, without InfiniteAmmo
    public int Reserve { get; private set; }            // rounds in them
    public bool OutOfAmmo => !InfiniteAmmo && Reserve <= 0;
    public int KnivesCarried { get; set; } = 3;
    public float ShotInterval { get; set; } = 0.16f;
    public float ReloadTime { get; set; } = 1.3f;
    public float ShotDamage { get; set; } = 35f;
    public float SlashDamage { get; set; } = 30f;
    public float StabDamage { get; set; } = 50f;
    public float ThrowDamage { get; set; } = 60f;
    public float ThrowSpeed { get; set; } = 24f;
    public float KnifeReach { get; set; } = 1.3f;       // from the shoulder
    public float HammerDamage { get; set; } = 45f;
    public float HammerReach { get; set; } = 1.45f;
    public float Range { get; set; } = 120f;
    public float MovingSpread { get; set; } = 1.5f;     // how much wider the shot circle is at a run or in the air: 1.5 is two and a half times
    public float CrouchSpread { get; set; } = 0.7f;     // times
    public float ProneSpread { get; set; } = 0.5f;

    public HitSounds Sounds { get; set; }               // optional: recordings instead of the simple built-in shot and thud

    public event Action Fired;
    public event Action<Weapon> PutAway;                        // a weapon goes back to where it is carried
    public event Action ReloadStarted;                          // a magazine is being changed
    public event Action<Vector3, Vector3> Shot;         // where the bullet's line starts and ends
    public event Action<int> Slashed;                   // 1 and 2 are slashes or hammer swings, 3 a stab
    public event Action KnifeThrown;
    public event Action KnifeStuck;
    public event Action KnifeTaken;
    public event Action<WeaponItem> TookFromEnemy;
    public event Action<GodotObject, float> Hit;        // what was hit, damage
    public event Action<GodotObject, Vector3, float> HitAt;     // and where

    public WeaponFamiliarity Familiarity { get; set; }  // optional: practice makes them steadier, faster and, for the knife, stronger
    public const float ShotXp = 10f, SlashXp = 10f, StabXp = 15f, ThrowXp = 20f, HammerXp = 20f;

    public Weapon Current { get; private set; }
    public List<WeaponItem> Items { get; } = [WeaponItem.Own(Weapon.Pistol), WeaponItem.Own(Weapon.Knife)];    // what is carried. The next-weapon button steps through it
    public WeaponItem Item { get; private set; }        // the one in hand
    public int Ammo { get => Pick(Weapon.Pistol)?.Rounds ?? 0; private set { if (Pick(Weapon.Pistol) is { } gun) gun.Rounds = value; } }
    public int Knives => Pick(Weapon.Knife)?.Count ?? 0;
    public int MostKnivesOut { get; set; } = 20;        // with InfiniteKnives, the oldest thrown one goes when there are more
    public uint TargetLayers { get; set; } = 2;         // physics layers that can be hit besides the motor's WorldMask

    public bool InfiniteKnives
    {
        get => _infinite;
        set { _infinite = value; if (value) foreach (var item in Items) item.Count = MostOf(item); }
    }
    private bool _infinite;
    public bool IsReloading => _reload > 0f;
    public float ReloadLeft => _reload;                         // seconds of magazine-changing left
    public bool IsAiming => Current is Weapon.Pistol or Weapon.Knife && CanUse && Input.IsActionPressed(AimAction);
    public bool IsRaised => _raise > 0f || _swing > 0;  // the arm is up, or swinging
    public bool IsSwinging => _swing > 0;
    public bool IsShown => Current != Weapon.None && CanUse;
    public Vector3 AimPoint { get; private set; }
    public Vector3? AimOverride { get; set; }           // aims here instead of where the camera looks, for a lock-on
    public float Unsteady { get; set; } = 1f;           // set by the host: times the shot circle, for hurt arms
    public float Loose { get; set; } = 1f;              // set by a class: times it again, for shots loosed too fast to aim
    public float Fumble { get; set; } = 1f;             // and times how long a reload takes
    public Vector2 Sway { get; set; }                   // set by the host: how far a hand aiming at AimOverride wanders, radians right and up
    public float FirstPerson { get; set; }              // set by the host, 0..1: the weapon is then held to the view instead of the bobbing body

    public float Spread { get; private set; }           // degrees from the middle of the aim to the edge of the circle a shot or throw can land in. 0 without Familiarity
    public RandomNumberGenerator Rng { get; } = new();

    // Used to the weapon, low and still: shots land on the point aimed at. Crouching takes more practice than lying down, and standing is never steady enough
    public bool IsPinpoint => Item != null && Familiarity != null && (Motor.IsProne || Motor.IsCrouching) && Pace < 0.04f
        && Familiarity.Level(Item.Id) >= (Motor.IsProne ? WeaponFamiliarity.PinpointLevel : WeaponFamiliarity.CrouchPinpointLevel);

    // One hand is enough for every move here: the other holds on. Only lying flat out stops it.
    public bool CanUse => !Motor.IsFallen;

    public static readonly MoveInfo[] Moves =
    {
        new("Weapons", "Pistol", null, "{pistol} draws it, {attack} fires, {aim} aims"),
        new("Weapons", "Knife", null, "{knife} draws it, {attack} slashes twice, then stabs"),
        new("Weapons", "Throw knife", null, "{aim} and {attack} with the knife. Sticks into walls"),
        new("Weapons", "Hammer", null, "{hammer} draws it, {attack} swings. Slow and heavy: strength learns it faster"),
        new("Weapons", "Climb a stuck knife", Maneuver.LedgeGrab, "{jump} at it to hang, {jump} again to spring up"),
        new("Weapons", "Pull out a knife", null, "{attack} beside it"),
    };

    private readonly List<ThrownKnife> _thrown = new();
    private Node3D _pistol, _knife, _hammer;
    private MeshInstance3D _made;   // stands in for the knife or hammer when the one in hand has its own shape
    private OmniLight3D _flash;
    private AudioStreamPlayer3D _bang, _thunk;
    private AimCircle _circle;
    private readonly Dictionary<Weapon, WeaponItem> _picked = new();     // of each sort, the one that is drawn
    private int _upperArm, _hand, _head;
    private float _arm;             // shoulder to wrist, metres
    private const float KickSpring = 16f;
    private float RaiseRate => IsAiming ? 4f : 0.7f / 0.18f;     // seconds up: 0.25 to the sights, and 0.18 before a shot from the hip goes off
    private float _kickSpeed;
    private float _raise, _hot, _cooldown, _every, _reload, _kick;
    private bool _queued;
    private int _swing, _combo;     // 1, 2 slashes, 3 stab, 4 throw
    private float _swingTime, _swingLength, _comboTimer;
    private bool _released;
    private readonly HashSet<GodotObject> _struck = new();

    public override void _Ready()
    {
        ProcessPriority = 1; // after LedgeHands has placed the hands
        TopLevel = true;
        Refill();
        AddChild(_flash = new OmniLight3D { LightColor = new Color(1f, 0.8f, 0.5f), LightEnergy = 3f, OmniRange = 5f, Visible = false });
        AudioBuses.Ensure();
        AddChild(_bang = new AudioStreamPlayer3D { Stream = WeaponModels.Shot(), MaxPolyphony = 4, Bus = AudioBuses.Fight });
        AddChild(_thunk = new AudioStreamPlayer3D { Stream = WeaponModels.Thunk(), MaxPolyphony = 4, Bus = AudioBuses.Fight });
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(_circle = new AimCircle { Visible = false });
    }

    // The skeleton's size is only settled once the host has run
    private void Attach()
    {
        int Bone(string ending) => Enumerable.Range(0, Skeleton.GetBoneCount()).First(i => Skeleton.GetBoneName(i).EndsWith(ending));
        (_upperArm, _hand, _head, _leftArm) = (Bone("RightArm"), Bone("RightHand"), Bone("Head"), Bone("LeftArm"));
        int fore = Bone("RightForeArm");
        void Measure()
        {
            Vector3 elbow = Skeleton.GetBoneGlobalRest(fore).Origin;
            _arm = (Skeleton.GetBoneGlobalRest(_upperArm).Origin.DistanceTo(elbow) + elbow.DistanceTo(Skeleton.GetBoneGlobalRest(_hand).Origin)) * Skeleton.GlobalBasis.Scale.X;
        }
        Measure();
        Skeleton.RestUpdated += Measure;        // another body has arms of its own length

        _pistol = WeaponModels.InHand(Skeleton, WeaponModels.Pistol());
        _knife = WeaponModels.InHand(Skeleton, WeaponModels.Knife());
        _hammer = WeaponModels.InHand(Skeleton, WeaponModels.Hammer());
        _made = (MeshInstance3D)WeaponModels.InHand(Skeleton, new MeshInstance3D { Name = "Made" });
        _knifeGrip = _knife.Transform;
    }

    // The one last picked of a sort, or a knife that isn't thrown away
    public void Draw(Weapon weapon)
    {
        if (weapon == Weapon.Knife && Knives == 0 && Items.Find(i => i.Slot == Weapon.Knife && i.Count > 0) is { } spare) _picked[Weapon.Knife] = spare;
        var item = Pick(weapon);
        if (item is { Slot: Weapon.Knife, Count: 0 }) item = null;
        if (item == Item) return;
        var was = Current;
        (Item, Current) = (item, item?.Slot ?? Weapon.None);
        if (was != Current) { HearDraw(was); if (was != Weapon.None) PutAway?.Invoke(was); }
        Familiarity?.Drawn(IdInHand);
        _swing = 0;
        _queued = false;
        _hot = _reload = 0f;
        Spread = WantedSpread();
        if (Current == Weapon.Pistol && Ammo == 0) Reload();
    }

    private void Reload()
    {
        if (OutOfAmmo) return;
        _reload = ReloadTime * Handling * Fumble;
        ReloadStarted?.Invoke();
        Sounds?.Play("reload", Shoulder, 0f, Mathf.Clamp(1f / Handling, 0.75f, 1.25f));
    }

    private void HearDraw(Weapon was)
    {
        if (was == Weapon.Pistol) Sounds?.Stop("reload");
        string sound = Current switch { Weapon.Pistol => "pistol_draw", Weapon.Knife => "knife_draw", Weapon.Hammer => "seize", _ => was switch { Weapon.Pistol => "pistol_away", Weapon.Knife => "knife_away", _ => "" } };
        Sounds?.Play(sound, Shoulder);
    }

    public void Draw(WeaponItem item)
    {
        if (!Items.Contains(item)) return;
        _picked[item.Slot] = item;
        Draw(item.Slot);
    }

    public bool HostStepsThrough { get; set; }      // the host reads the next-weapon button and calls DrawNext itself
    public bool HostDirectional { get; set; }       // host owns R2 directional melee (knife/hammer); pistol still fires

    public void DrawNext()
    {
        int next = Items.FindIndex(Items.IndexOf(Item) + 1, i => i.Slot != Weapon.Knife || i.Count > 0);
        if (next < 0) Draw(Weapon.None); else Draw(Items[next]);
    }

    public WeaponItem Pick(Weapon weapon)
    {
        if (weapon == Weapon.None) return null;
        if (_picked.TryGetValue(weapon, out var item) && Items.Contains(item)) return item;
        return _picked[weapon] = Items.Find(i => i.Slot == weapon);
    }

    // For familiarity
    public string IdInHand => Item?.Id;
    public string IdOf(Weapon weapon) => Pick(weapon)?.Id;

    // Call with what an enemy was holding. It starts at nothing in familiarity unless it was learned before, and is the one drawn next of its sort. One of each sort
    // can be carried besides one's own: the last one is dropped.
    public void TakeFromEnemy(WeaponItem item)
    {
        Items.RemoveAll(old => { if (!old.Taken || old.Slot != item.Slot || old == item) return false; Forget(old); return true; });
        if (!Items.Contains(item)) Items.Add(item);
        bool known = item.Taken || item.IsOwn;     // one that was dropped and picked up again is no stranger
        item.Taken = true;
        item.Count = MostOf(item);
        item.Rounds = MagazineSize;
        if (!known) Familiarity?.TakenFromEnemy(item.Id);
        _picked[item.Slot] = item;
        if (Current == item.Slot) Draw(item.Slot);
        TookFromEnemy?.Invoke(item);
    }

    // Leaves everything taken from enemies behind
    public void DropTaken()
    {
        if (Item is { Taken: true }) Draw(Weapon.None);
        Items.RemoveAll(item => { if (item.Taken) Forget(item); return item.Taken; });
    }

    // Its thrown ones go with it
    private void Forget(WeaponItem item)
    {
        foreach (var knife in _thrown.ToArray()) if (knife.Item == item) { _thrown.Remove(knife); if (IsInstanceValid(knife)) knife.Take(); }
    }

    private int MostOf(WeaponItem item) => item.Taken || item.Made != null || item.Slot != Weapon.Knife ? 1 : KnivesCarried;

    private float Handling => Familiarity?.Time(IdInHand) ?? 1f;
    private float Power => Familiarity?.Damage(IdInHand) ?? 1f;

    // Everything back in place, for a respawn
    public void Restock()
    {
        foreach (var knife in _thrown.ToArray()) { _thrown.Remove(knife); if (IsInstanceValid(knife)) knife.Take(); } // gone if what it stuck in is
        Refill();
        _reload = 0f;
    }

    private void Refill() { Reserve = Magazines * MagazineSize; foreach (var item in Items) (item.Count, item.Rounds) = (MostOf(item), MagazineSize); }

    private static bool Pressed(StringName action) => InputMap.HasAction(action) && Input.IsActionJustPressed(action);

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (_pistol == null) Attach();
        if (Pressed(PistolAction)) Draw(Current == Weapon.Pistol ? Weapon.None : Weapon.Pistol);
        if (Pressed(KnifeAction)) Draw(Current == Weapon.Knife ? Weapon.None : Weapon.Knife);
        if (Pressed(HammerAction)) Draw(Current == Weapon.Hammer ? Weapon.None : Weapon.Hammer);
        if (!HostStepsThrough && Pressed(NextAction)) DrawNext();

        FindAim();
        float wanted = WantedSpread();
        Spread = wanted == 0f && Spread < 0.05f ? 0f : Mathf.Lerp(Spread, wanted, 1f - Mathf.Exp(-8f * dt));
        PickUp();
        if (_cooldown > 0f) _cooldown -= dt;
        if (_comboTimer > 0f && (_comboTimer -= dt) <= 0f) _combo = 0;
        if (_reload > 0f && CanUse && (_reload -= dt) <= 0f) Load();

        if (Pressed(AttackAction) && !(HostDirectional && Current is Weapon.Knife or Weapon.Hammer)) Attack();
        if (!CanUse) { _queued = false; _swing = 0; }
        if (_queued && _raise > 0.7f && _cooldown <= 0f && _reload <= 0f) Fire();
        if (_swing > 0) Swing(dt);
        if (_hot > 0f) _hot -= dt;
    }

    private void Load()
    {
        int more = InfiniteAmmo ? MagazineSize - Ammo : Mathf.Min(MagazineSize - Ammo, Reserve);
        if (!InfiniteAmmo) Reserve -= more;
        Ammo += more;
    }

    // Throws the knife at AimPoint, for a host with its own button for it. False when there is none, or the hand is busy.
    public bool TryThrow()
    {
        if (Current != Weapon.Knife || Knives == 0 || !CanUse || _swing > 0) return false;
        BeginSwing(4, 0.45f);
        return true;
    }

    // Fires at AimPoint as soon as the arm is up, for a host with its own trigger. The next shot can come this many seconds after it, or as usual. False when it can't.
    public bool TryShoot(float every = 0f)
    {
        if (Current != Weapon.Pistol || !CanUse || _reload > 0f || Ammo <= 0) return false;
        (_hot, _queued, _every) = (0.7f, true, every);
        return true;
    }

    // False when there is nothing to fill, or it is being done
    public bool TryReload()
    {
        if (Current != Weapon.Pistol || !CanUse || _reload > 0f || Ammo >= MagazineSize || OutOfAmmo) return false;
        _queued = false;
        Reload();
        return true;
    }

    private void BeginSwing(int kind, float seconds)
    {
        _swing = kind;
        _swingTime = 0f;
        _swingLength = Motor.ScaleDuration(seconds) * Handling * (Item?.Made?.Pace ?? 1f);
        _released = _taught = false;
        _struck.Clear();
    }

    private void Attack()
    {
        if (Current != Weapon.Pistol && PullOut()) return;
        if (!CanUse) return;
        if (Current == Weapon.Pistol)
        {
            _hot = 0.7f; // the arm stays up a moment after a shot from the hip
            if (_reload <= 0f) _queued = true;
        }
        else if (Current == Weapon.Hammer && _swing == 0)
        {
            BeginSwing(_combo % 2 + 1, 0.9f);
            (_combo, _comboTimer) = (_swing, 1.4f);
            Sounds?.Play("hammer_swing", Shoulder);
            Slashed?.Invoke(_swing);
        }
        else if (Current == Weapon.Knife && _swing == 0)
        {
            bool toss = Input.IsActionPressed(AimAction);
            BeginSwing(toss ? 4 : _combo % 3 + 1, toss ? 0.6f : 0.48f);
            if (_swing < 4) Sounds?.Play("swing", Shoulder, -4f, _swing == 3 ? 1.2f : 1.05f);
            if (_swing < 4) { _combo = _swing; _comboTimer = 0.9f; Slashed?.Invoke(_swing); }
        }
    }

    // --- aiming

    private void FindAim()
    {
        if (AimOverride is { } at)
        {
            Vector3 to = at - Shoulder;
            AimPoint = at + (to.Cross(Vector3.Up).Normalized() * Sway.X + Vector3.Up * Sway.Y) * to.Length();
            return;
        }
        Vector3 from = Camera.GlobalPosition, way = -Camera.GlobalBasis.Z;
        from += way * Mathf.Max(0f, (Shoulder - from).Dot(way)); // skip what is between the camera and the player
        AimPoint = Cast(from, from + way * Range, out Vector3 point, out _, out _) ? point : from + way * Range;
        if (AimPoint.DistanceTo(Shoulder) < 0.8f) AimPoint = Shoulder + way * 0.8f;
    }

    // Share of a run, 1 in the air. Hanging from something counts as standing
    private float Pace => Motor.Body.IsOnFloor() || Motor.IsGripping ? Mathf.Clamp(Motor.Body.Velocity.Length() / 5f, 0f, 1f) : 1f;

    private float WantedSpread()
    {
        if (Item == null || Familiarity == null || (IsPinpoint && Unsteady * Loose <= 1f)) return 0f;
        return Familiarity.Spread(Item.Id) * (1f + MovingSpread * Pace) * (Motor.IsProne ? ProneSpread : Motor.IsCrouching ? CrouchSpread : 1f) * Unsteady * Loose;
    }

    // Anywhere in the circle, every spot as likely
    private Vector3 Scatter(Vector3 way)
    {
        if (Spread <= 0f) return way;
        float far = Mathf.Tan(Mathf.DegToRad(Spread)) * Mathf.Sqrt(Rng.Randf()), turn = Rng.Randf() * Mathf.Tau;
        Vector3 side = way.Cross(Mathf.Abs(way.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized();
        return (way + (side * Mathf.Cos(turn) + side.Cross(way) * Mathf.Sin(turn)) * far).Normalized();
    }

    // The cone starts at the shoulder and the camera sees it from elsewhere, so the size on screen allows for both
    private void ShowCircle()
    {
        // Only while aiming, and clearer the steadier the hand
        _circle.Visible = Current != Weapon.None && (IsAiming || AimOverride != null);
        if (!_circle.Visible) return;
        _circle.Modulate = new Color(1f, 1f, 1f, Mathf.Lerp(1f, 0.15f, Mathf.Clamp((Spread - 0.4f) / 2.6f, 0f, 1f)));
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        float depth = -(Camera.GlobalTransform.AffineInverse() * AimPoint).Z, radius = 0f;
        bool flies = Current == Weapon.Pistol || (Current == Weapon.Knife && (IsAiming || _swing == 4 || AimOverride != null)); // blows go where the arm does
        if (flies && depth > 0.1f)
            radius = Mathf.Tan(Mathf.DegToRad(Spread)) * AimPoint.DistanceTo(Shoulder) / depth * screen.Y * 0.5f / Mathf.Tan(Mathf.DegToRad(Camera.Fov) * 0.5f);
        _circle.Set(AimOverride != null && depth > 0.1f ? Camera.UnprojectPosition(AimPoint) : screen * 0.5f, radius < 2f ? 0f : radius);
    }

    public bool CircleShown => _circle.Visible;
    public float CircleRadius => _circle.Radius;        // pixels

    // The animation's, and what bends the back over it afterwards
    private Vector3 Shoulder => Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_upperArm).Origin + Lean;
    public Vector3 Lean { get; set; }      // set by the host

    internal bool Cast(Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal, out GodotObject what)
    {
        _ray ??= new PhysicsRayQueryParameters3D { Exclude = [Motor.Body.GetRid(), .. _friends] };
        (_ray.From, _ray.To, _ray.CollisionMask) = (from, to, Motor.WorldMask | TargetLayers | HitPart.Layer);
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        (point, normal, what) = (default, default, null);
        if (hit.Count == 0) return false;
        (point, normal, what) = (hit[RayHit.Position].AsVector3(), hit[RayHit.Normal].AsVector3(), hit[RayHit.Collider].AsGodotObject());
        if (what is HitPart part) what = part.Whose;
        return true;
    }

    private PhysicsRayQueryParameters3D _ray;
    private readonly HashSet<Rid> _friends = new();

    // Shots and thrown knives go past this body, or no longer
    public void Ignore(Rid body, bool on) { if (on) _friends.Add(body); else _friends.Remove(body); _ray = null; }

    public override void _Process(double delta)
    {
        if (_pistol == null) return;
        float dt = (float)delta;
        bool shown = IsShown;
        _pistol.Visible = shown && Current == Weapon.Pistol;
        var made = Item?.Made;
        bool inHand = !FliesIn(dt, shown) && shown && !(_swing == 4 && _released);
        _knife.Visible = inHand && made == null && Current == Weapon.Knife;
        _hammer.Visible = shown && made == null && Current == Weapon.Hammer;
        if (_made.Visible = inHand && made != null) (_made.Mesh, _made.Transform) = (made.Mesh, Current == Weapon.Knife ? _knife.Transform : _knifeGrip);
        ShowCircle();

        bool up = shown && _reload <= 0f && (IsAiming || (Current == Weapon.Pistol && _hot > 0f));
        _raise = Mathf.MoveToward(_raise, up ? 1f : 0f, dt * RaiseRate);
        // A spring: back past the middle a little, and settled in about 0.3 s
        _kickSpeed += (-KickSpring * KickSpring * _kick - 1.2f * KickSpring * _kickSpeed) * Mathf.Min(dt, 0.033f);
        _kick += _kickSpeed * Mathf.Min(dt, 0.033f);
        bool tossing = Current == Weapon.Knife && (_swing == 4 || (_swing == 0 && up));
        _cocked = Mathf.MoveToward(_cocked, tossing ? 1f : 0f, dt * 8f);
        _pinch = tossing ? Mathf.MoveToward(_pinch, 1f, dt * 8f) : _swing > 0 ? 0f : Mathf.MoveToward(_pinch, 0f, dt * 8f);
        // Crouched, lying or leaning on a wall, the weapon is held ready in front rather than hanging down behind the knee
        bool low = shown && !up && _swing == 0 && (Motor.IsCrouching || Motor.IsTakingCover) && !Motor.IsSliding && !(Motor.IsCrawling && Motor.Body.Velocity.LengthSquared() > 0.1f);
        _low = Mathf.MoveToward(_low, low ? 1f : 0f, dt * 6f);
        Hands.RightHandBusy = shown && (IsRaised || _low > 0f || IsCatching);
        Motor.OneHanded = Hands.RightHandBusy && (Motor.IsHanging || Motor.IsOnZip || Motor.IsOnPipe);
        Motor.FreeRightHand = !shown;
        if (Motor.Ragdoll != null) Motor.Ragdoll.AimAt = Motor.IsRagdolling && shown && IsRaised ? AimPoint : null;
        if (IsCatching) MeetIt();
        if (Motor.IsRagdolling || !shown || (!IsRaised && _low <= 0f)) return;

        bool upright = Skeleton.GlobalBasis.Y.Normalized().Y > 0.7f && !Motor.IsFlipping && !Motor.IsRolling;
        _view = Mathf.MoveToward(_view, upright ? 1f : 0f, dt * 7f);
        float held = _view * FirstPerson;
        Transform3D eyes = Camera.GlobalTransform.Orthonormalized();
        Vector3 shoulder = Shoulder.Lerp(eyes * new Vector3(0.2f, -0.22f, 0f), held), wrist, blade, thumb = Vector3.Up.Lerp(eyes.Basis.Y, held).Normalized();
        float weight = _raise;
        Vector3 aim = (AimPoint - shoulder).Normalized();
        if (_swing > 0) { weight = Mathf.Max(_raise, Mathf.SmoothStep(0f, 0.2f, _swingTime / _swingLength) * (1f - Mathf.SmoothStep(0.8f, 1f, _swingTime / _swingLength))); SwingPose(shoulder, out wrist, out blade); }
        else
        {
            wrist = shoulder + (Motor.IsSupine ? (aim + Vector3.Up * 0.6f).Normalized() : aim) * _arm * (Current == Weapon.Knife ? 0.7f : 0.93f);    // on the back, over the knees
            // Aiming on purpose brings the sights up to the eye, when the body is the right way up
            bool sights = IsAiming && Current == Weapon.Pistol && (Skeleton.GlobalBasis.Y.Normalized().Y > 0.7f) && !Motor.IsFlipping && !Motor.IsRolling && !Motor.IsCrawling && !Motor.IsSliding;
            _sights = Mathf.MoveToward(_sights, sights ? 1f : 0f, dt * 7f);
            Vector3 eye = Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_head).Origin + Lean + Vector3.Up * 0.03f;
            wrist = wrist.Lerp(eye + aim * _arm * 0.95f + aim.Cross(Vector3.Up).Normalized() * 0.02f, _sights);
            blade = (AimPoint - wrist).Normalized();
            if (Current == Weapon.Knife) Cock(aim, out wrist, out blade);
            if (held > 0f)
            {
                // Fixed in the view: sights just under the middle, or lower and to the side from the hip
                Vector3 ahead = -eyes.Basis.Z, hand = Current == Weapon.Knife ? new Vector3(0.24f, -0.1f, -0.38f) : new Vector3(0.1f, -0.16f, -0.4f).Lerp(new Vector3(0f, -0.083f, -0.42f), _sights);
                wrist = wrist.Lerp(eyes * hand - ahead * 0.09f, held);
                blade = blade.Lerp(Current == Weapon.Knife ? (Vector3.Up * 0.9f - ahead * 0.25f).Normalized() : ahead, held).Normalized();
            }
            wrist -= aim * _kick * 0.05f;
            blade = (blade + Vector3.Up * _kick * 0.12f).Normalized();
            if (_low > 0f)
            {
                Vector3 front = (Motor.IsSupine ? -eyes.Basis.Z with { Y = 0f } : Skeleton.GlobalBasis.Z).Normalized().Lerp(-eyes.Basis.Z, held).Normalized(), right = front.Cross(Vector3.Up).Normalized();
                Vector3 ready = Shoulder + front * _arm * 0.72f - right * 0.06f + Vector3.Down * (Motor.IsSupine ? 0f : Motor.IsProne ? 0.06f : 0.16f);
                float raised = _raise / Mathf.Max(_raise, _low);
                wrist = ready.Lerp(eyes * new Vector3(0.12f, -0.13f, -0.4f), held).Lerp(wrist, raised);
                blade = (front * 0.9f + (Current == Weapon.Knife ? Vector3.Up * 0.6f : Vector3.Down * 0.25f * (1f - held)) - right * 0.15f).Normalized().Lerp(blade, raised).Normalized();
                weight = Mathf.Max(_raise, _low);
            }
        }

        // Blend from wherever the hand already was (on a ledge, or just swinging along)
        var was = Ik.Right;
        Ik.Right = new HandIK.Hand
        {
            Target = was.Weight > 0.01f ? was.Target.Lerp(wrist, weight) : wrist, Weight = Mathf.Max(was.Weight, weight),
            Aim = blade, Up = thumb, AimWeight = weight, Reach = 0.35f * held,
            Joint = _cocked > 0f ? aim * 0.55f + aim.Cross(Vector3.Up).Normalized() * 0.75f - Vector3.Up * 0.15f : Vector3.Zero, // the elbow leads the throw
        };
        // The knife is thrown by its blade: the hand turns it round as it goes up beside the ear
        _knife.Transform = _knifeGrip * new Transform3D(new Basis(Vector3.Right, Mathf.Pi * _pinch), new Vector3(0f, 0f, -0.13f * _pinch));
        // The free arm points the way, and balances the throw
        if (Current == Weapon.Knife && _cocked > 0f && Ik.Left.Weight < 0.01f && !Motor.IsRolling && !Motor.IsFlipping && !Motor.IsVaulting)
        {
            Vector3 other = Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_leftArm).Origin;
            float along = _swing == 4 ? Mathf.SmoothStep(0.25f, 0.7f, _swingTime / _swingLength) : 0f;    // pulled in as the other comes over
            Ik.Left = new HandIK.Hand
            {
                Target = other + (aim * Mathf.Lerp(0.86f, 0.35f, along) - Vector3.Up * Mathf.Lerp(0.04f, 0.45f, along)) * _arm, Weight = _cocked * (1f - held),
                Aim = aim, Up = Vector3.Up, AimWeight = _cocked * (1f - held),
            };
        }
        // The other hand steadies the pistol when it has nothing else to do
        bool free = Ik.Left.Weight < 0.01f && Current == Weapon.Pistol && _swing == 0 && Motor.Body.IsOnFloor()
            && !(Motor.IsRolling || Motor.IsFlipping || Motor.IsBalancing || Motor.IsVaulting || Motor.IsSliding);
        _steady = Mathf.MoveToward(_steady, free && IsAiming ? 1f : 0f, dt * 4f);
        if (_steady > 0f && Ik.Left.Weight < 0.01f)
            Ik.Left = new HandIK.Hand { Target = wrist - blade.Cross(Vector3.Up).Normalized() * 0.07f - Vector3.Up * 0.04f + blade * 0.02f, Weight = _steady, Reach = 0.35f * held };
    }

    private float _low, _sights, _steady, _view, _cocked, _pinch;
    private Transform3D _knifeGrip;
    private int _leftArm;

    // Drawn back to throw: the hand up beside the ear, the elbow ahead of it, the handle of the knife up and back
    private void Cock(Vector3 aim, out Vector3 wrist, out Vector3 blade)
    {
        Vector3 head = Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_head).Origin, side = aim.Cross(Vector3.Up).Normalized();
        wrist = head + side * 0.24f - aim * 0.04f + Vector3.Up * 0.06f;
        blade = (Vector3.Up - aim * 0.45f).Normalized();
    }

    // --- pistol

    public bool Drowned { get; set; }           // under water: powder doesn't burn

    private void Fire()
    {
        _queued = false;
        if (Drowned) { _cooldown = ShotInterval; Sounds?.Play("reload", Shoulder, -6f, 1.8f); return; }
        if (Ammo <= 0) { Sounds?.Play("reload", Shoulder, -6f, 1.8f); Reload(); return; }      // only a click
        _cooldown = _every > 0f ? _every : ShotInterval;
        _every = 0f;
        _hot = 0.7f;
        (_kick, _kickSpeed) = (1f, 0f);
        Vector3 muzzle = _pistol.GlobalTransform * WeaponModels.Muzzle, from = Shoulder, way = (AimPoint - from).Normalized();
        // Limp, the arm may not get there: the shot goes where the pistol points
        Vector3 barrel = -_pistol.GlobalBasis.Z.Normalized();
        if (Motor.IsRagdolling && barrel.Dot(way) < 0.9f) (from, way) = (muzzle, barrel);
        way = Scatter(way);

        Vector3 end = from + way * Range;
        bool hurt = false;
        if (Cast(from, end, out Vector3 point, out Vector3 normal, out GodotObject what))
        {
            end = point;
            hurt = Strike(what, ShotDamage, point, way);
            Mark(point, normal, what is CharacterBody3D);
            Sounds?.Meet(Weapon.Pistol, what, point, ShotDamage);
        }
        Shot?.Invoke(from, end);
        Tracer(muzzle, end);
        _flash.GlobalPosition = _bang.GlobalPosition = muzzle;
        _flash.Visible = true;
        CreateTween().TweenCallback(Callable.From(() => _flash.Visible = false)).SetDelay(0.05);
        if (Sounds?.Has("shot") == true) Sounds.Play("shot", muzzle, 1f); else _bang.Play();
        if (--Ammo <= 0) Reload();
        Familiarity?.Earn(IdInHand, ShotXp, hurt);
        Fired?.Invoke();
    }

    // True if it hurt someone
    private bool Strike(GodotObject what, float damage, Vector3 point, Vector3 way)
    {
        float dealt = 0f;
        if (what is IDamageable target) dealt = Current == Weapon.Hammer ? target.TakeBlow(damage, point, way) : Current == Weapon.Knife && _swing is 1 or 2
            ? target.TakeCut(damage, point, way, way.Cross(Vector3.Up) * (_swing == 1 ? -1f : 1f) + Vector3.Down * 0.4f) : target.TakePierce(damage, point, way, Current == Weapon.Knife ? 0.15f : 1f);
        else if (what is RigidBody3D body) body.ApplyImpulse(way * damage * 0.1f, point - body.GlobalPosition);
        Hit?.Invoke(what, damage);
        HitAt?.Invoke(what, point, damage);
        return dealt > 0f;
    }

    private void Tracer(Vector3 from, Vector3 to)
    {
        float length = from.DistanceTo(to);
        if (length < 0.3f) return;
        var glow = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1f, 0.9f, 0.6f, 0.7f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
        Vector3 way = (to - from) / length;
        var line = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.012f, 0.012f, length), Material = glow }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(line);
        line.LookAtFromPosition((from + to) * 0.5f, to, Mathf.Abs(way.Y) > 0.95f ? Vector3.Right : Vector3.Up);
        var tween = line.CreateTween();
        tween.TweenProperty(glow, "albedo_color:a", 0f, 0.08);
        tween.TweenCallback(Callable.From(line.QueueFree));
    }

    // A small scar with a puff of chips
    private void Mark(Vector3 point, Vector3 normal, bool someone)
    {
        var scar = new MeshInstance3D
        {
            Mesh = someone ? null : new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.03f, Height = 0.004f, RadialSegments = 8, Rings = 1, Material = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.08f) } },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(scar);
        scar.GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, normal.IsEqualApprox(Vector3.Down) ? new Vector3(0f, -1f, 0.001f).Normalized() : normal)), point);
        scar.AddChild(new CpuParticles3D
        {
            Amount = 10, OneShot = true, Explosiveness = 1f, Lifetime = 0.35f, Emitting = true, Direction = Vector3.Up, Spread = 50f,
            InitialVelocityMin = 1.5f, InitialVelocityMax = 4f, Mesh = new BoxMesh { Size = Vector3.One * 0.015f, Material = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.75f, 0.65f) } },
        });
        scar.CreateTween().TweenCallback(Callable.From(scar.QueueFree)).SetDelay(15.0);
    }

    // --- knife

    // In the view's directions: a slash sweeps across, a stab goes straight in, a throw comes over the shoulder
    private void SwingPose(Vector3 shoulder, out Vector3 wrist, out Vector3 blade)
    {
        float t = _swingTime / _swingLength;
        Vector3 ahead = -Camera.GlobalBasis.Z, right = Camera.GlobalBasis.X, up = Camera.GlobalBasis.Y;
        float s = Mathf.SmoothStep(0.15f, 0.75f, t);
        if (_swing == 3)
        {
            wrist = shoulder + ahead * _arm * Mathf.Lerp(0.35f, 1f, s) - up * 0.12f - right * 0.1f * s;
            blade = ahead;
        }
        else if (_swing == 4)
        {
            // From beside the ear: the elbow comes through, the forearm whips over it, and the arm follows on down
            float turn = Mathf.Lerp(1.9f, -0.35f, Mathf.SmoothStep(0.25f, 0.85f, t)), far = Mathf.Lerp(0.5f, 0.95f, Mathf.SmoothStep(0.25f, 0.6f, t));
            Cock((AimPoint - shoulder).Normalized(), out Vector3 from, out Vector3 back);
            float gone = Mathf.SmoothStep(0.05f, 0.4f, t);
            wrist = from.Lerp(shoulder + (ahead * Mathf.Cos(turn) + up * Mathf.Sin(turn)) * _arm * far + right * 0.05f, gone);
            blade = back.Slerp((ahead * Mathf.Cos(turn - 0.2f) + up * Mathf.Sin(turn - 0.2f)).Normalized(), gone).Normalized();
        }
        else
        {
            Vector3 way = SlashWay(s, ahead, right, up);
            wrist = shoulder + way * _arm * 0.92f;
            blade = (way + ahead * 0.5f).Normalized();
        }
    }

    private Vector3 SlashWay(float s, Vector3 ahead, Vector3 right, Vector3 up)
    {
        float side = _swing == 1 ? Mathf.Lerp(1.2f, -1f, s) : Mathf.Lerp(-1f, 1.2f, s);
        return (ahead * Mathf.Cos(side) + right * Mathf.Sin(side) + up * Mathf.Lerp(0.25f, -0.3f, s)).Normalized();
    }

    private void Swing(float dt)
    {
        _swingTime += dt;
        float t = _swingTime / _swingLength;
        if (_swing == 4) { if (!_released && t > 0.6f) Throw(); }
        else if (t is > 0.25f and < 0.75f)
        {
            Vector3 ahead = -Camera.GlobalBasis.Z, from = Shoulder;
            Vector3 way = _swing == 3 ? ahead : SlashWay(Mathf.SmoothStep(0.15f, 0.75f, t), ahead, Camera.GlobalBasis.X, Camera.GlobalBasis.Y);
            var made = Item?.Made;
            if (Cast(from, from + way * (made?.Reach ?? (Current == Weapon.Hammer ? HammerReach : KnifeReach)), out Vector3 point, out Vector3 normal, out GodotObject what) && (what is not IStructure || t > 0.44f) && _struck.Add(what))     // a wall is hit where they look, not at the start of the arc
            {
                float damage = Current == Weapon.Hammer ? made?.Swing ?? HammerDamage : _swing == 3 ? made?.Stab ?? StabDamage : made?.Swing ?? SlashDamage;
                if (Strike(what, damage * Power, point, way)) Teach(true);
                made?.Struck?.Invoke(what);
                Mark(point, normal, what is CharacterBody3D);
                Thunk(point, what, Current == Weapon.Hammer ? HammerDamage : SlashDamage);
            }
        }
        if (t < 1f) return;
        if (_swing != 4) Teach(false);
        _swing = 0;
        if (Current == Weapon.Knife && Knives == 0) Draw(Weapon.Knife); // another, or none
    }

    // Once a swing: as soon as it hurts someone, or at its end
    private void Teach(bool hurt)
    {
        if (_taught) return;
        _taught = true;
        Familiarity?.Earn(IdInHand, Current == Weapon.Hammer ? HammerXp : _swing == 3 ? StabXp : SlashXp, hurt);
    }

    private bool _taught;

    private void Throw()
    {
        _released = true;
        if (!InfiniteKnives) Item.Count--;
        else if (_thrown.Count >= MostKnivesOut && _thrown.Find(k => IsInstanceValid(k) && (k.Hold == null || k.Hold != Motor.HeldHandhold)) is { } oldest) Lost(oldest);
        Vector3 from = Shoulder + (AimPoint - Shoulder).Normalized() * 0.35f, way = AimPoint - from;
        way = Scatter(way.Normalized()) * way.Length();
        float time = Mathf.Min(way.Length() / ThrowSpeed, 1f);
        var knife = new ThrownKnife
        {
            Owner_ = this, Item = Item, Damage = (Item.Made?.Throw ?? ThrowDamage) * Power,
            // Lobbed just enough to land where it is aimed
            Velocity = way.Normalized() * ThrowSpeed + Vector3.Up * 0.5f * ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle() * time,
        };
        _thrown.Add(knife);
        knife.Position = from;
        Motor.Body.GetParent().AddChild(knife);
        Sounds?.Play("swing", from, -3f, 1.25f);
        KnifeThrown?.Invoke();
    }

    internal void KnifeHit(GodotObject what, Vector3 at, float damage) { Hit?.Invoke(what, damage); HitAt?.Invoke(what, at, damage); }

    internal void KnifeLanded(ThrownKnife knife, GodotObject what)
    {
        if (knife.IsStuck || Sounds?.Has("knife_drop") != true) Thunk(knife.GlobalPosition, what, ThrowDamage, true);
        else Sounds.Play("knife_drop", knife.GlobalPosition);
        if (!knife.IsStuck) return;
        KnifeStuck?.Invoke();
        knife.Item?.Made?.Struck?.Invoke(what);
    }

    private void GainKnife(WeaponItem item) => item.Count = Mathf.Min(item.Count + 1, MostOf(item));

    internal void Lost(ThrownKnife knife)
    {
        _thrown.Remove(knife);
        GainKnife(knife.Item);
        knife.Take();
    }

    private void Take(ThrownKnife knife)
    {
        Lost(knife);
        Sounds?.Play("knife_draw", knife.GlobalPosition, -5f);
        KnifeTaken?.Invoke();
    }

    // Out of the air, someone else's: whoever threw it is without it. With no room for another it is let drop out of the game
    public void Catch(ThrownKnife knife)
    {
        knife.Owner_._thrown.Remove(knife);
        knife.RemoveFromGroup(ThrownKnife.Group);
        var (at, speed) = (knife.GlobalTransform.Orthonormalized(), knife.Velocity.Length());
        knife.Take();
        if (Items.Find(i => i.Slot == Weapon.Knife && i.Made == null && !i.Taken) is { } own) GainKnife(own);
        Sounds?.Play("knife_draw", Shoulder, -5f);
        KnifeTaken?.Invoke();
        if (Current == Weapon.None) Draw(Weapon.Knife);
        if (Current != Weapon.Knife || _pistol == null) return;
        EndCatch();
        _incoming = new Node3D { TopLevel = true, Name = "Caught" };
        _incoming.AddChild(ThrownKnife.Look(knife.Item));
        AddChild(_incoming);
        _incoming.GlobalTransform = _cameFrom = at;
        (_catch, _flight) = (0f, Mathf.Clamp(at.Origin.DistanceTo(Shoulder) / Mathf.Max(speed, 1f), 0.1f, 0.3f));
    }

    // --- the catch, only for show: it is theirs from the press. The knife flies on into a hand held out to it, which gives with it and comes home

    public bool IsCatching => _catch >= 0f;
    public Node3D FlyingIn => _incoming;
    private const float Gives = 0.1f, Settles = 0.35f;      // seconds after it is in the hand
    private Node3D _incoming;
    private Transform3D _cameFrom;
    private float _catch = -1f, _flight;

    // Whether it is still on its way
    private bool FliesIn(float dt, bool shown)
    {
        if (!IsCatching) return false;
        _catch += dt;
        if (!shown || Current != Weapon.Knife || _swing > 0 || Motor.IsRagdolling || _catch >= _flight + Settles) EndCatch();
        else if (_catch >= _flight) DropLook();
        else
        {
            float t = _catch / _flight;
            Transform3D hand = _knife.GlobalTransform.Orthonormalized();
            _incoming.GlobalTransform = new Transform3D(_cameFrom.Basis.Slerp(hand.Basis, Mathf.SmoothStep(0f, 1f, t)), _cameFrom.Origin.Lerp(hand.Origin, t));
        }
        return _incoming != null;
    }

    private void MeetIt()
    {
        Vector3 shoulder = Shoulder.Lerp(Camera.GlobalTransform.Orthonormalized() * new Vector3(0.2f, -0.22f, 0f), FirstPerson), way = (_cameFrom.Origin - shoulder).Normalized();
        float after = _catch - _flight, weight = Mathf.SmoothStep(0f, _flight * 0.9f, _catch) * (1f - Mathf.SmoothStep(Gives, Settles, after));
        Ik.Right = new HandIK.Hand
        {
            Target = shoulder + way * _arm * Mathf.Lerp(0.88f, 0.55f, Mathf.SmoothStep(0f, Gives, after)), Weight = weight,
            Aim = (way + Vector3.Up * 0.8f).Normalized(), Up = Vector3.Up, AimWeight = weight, Reach = 0.35f * FirstPerson,
        };
    }

    private void DropLook() { _incoming?.QueueFree(); _incoming = null; }
    private void EndCatch() { DropLook(); _catch = -1f; }

    // Attacking beside a stuck knife pulls it out: the one being hung from, or the nearest in reach.
    private bool PullOut()
    {
        Vector3 chest = Motor.Body.GlobalPosition + Vector3.Up * 1.3f;
        ThrownKnife best = null;
        foreach (var knife in _thrown)
        {
            if (!knife.IsStuck) continue;
            if (knife.Hold != null && knife.Hold == Motor.HeldHandhold) { best = knife; break; }
            if (Motor.IsOnLedge || knife.GlobalPosition.DistanceTo(chest) > 1.2f) continue;
            if (best == null || knife.GlobalPosition.DistanceTo(chest) < best.GlobalPosition.DistanceTo(chest)) best = knife;
        }
        if (best == null) return false;
        Take(best);
        if (Current == Weapon.None) Draw(Weapon.Knife);
        return true;
    }

    // Knives lying about, or stuck in the floor, are gathered by walking over them.
    private void PickUp()
    {
        for (int i = _thrown.Count - 1; i >= 0; i--)
        {
            var knife = _thrown[i];
            if (!IsInstanceValid(knife)) { _thrown.RemoveAt(i); GainKnife(knife.Item); continue; }
            if ((knife.IsLying || (knife.IsStuck && knife.Hold == null)) && knife.GlobalPosition.DistanceTo(Motor.Body.GlobalPosition) < 0.9f) Take(knife);
        }
    }

    private void Thunk(Vector3 at, GodotObject what, float damage, bool thrown = false)
    {
        if (Sounds?.Has("stick_stone") == true) { Sounds.Meet(thrown ? Weapon.Knife : Current, what, at, damage, thrown); return; }
        _thunk.GlobalPosition = at;
        _thunk.Play();
    }
}
