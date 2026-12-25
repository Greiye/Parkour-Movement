using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Run: godot --headless --fixed-fps 60 --path . res://tests/feel_test.tscn
// Getting hurt, going limp, lying face up, limb climbing, pushing, wrestling, the knife, sway and button names.
public partial class FeelSmokeTest : Node
{
    private DemoPlayer _player;
    private Node3D _scene;
    private int _failures;

    private ParkourMotor Motor => _player.Motor;
    private ClassController Classes => _player.Classes;
    private Combatant Self => _player.Classes.Self;
    private static readonly Vector3 Open = new(54f, 0.1f, 34f);

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _player.UseFamiliarity = false; // tested on its own
        try
        {
            await Enemies();
            _player.Enemies = false;
            Motor.ClumsyMovement = false;
            await Hurting();
            await Limp();
            await KneesInMoves();
            await Joined();
            await Flinches();
            await FaceUp();
            await Tucked();
            await Wall();
            await LimbClimb();
            await Cover();
            await Spacing();
            await Pushing();
            await Wrestling();
            await Knife();
            await Sway();
            await Buttons();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Enemies()
    {
        var foes = _scene.GetChildren().OfType<CombatDummy>().ToArray();
        Check("Enemies are there without a class", foes.Length == 5 && Classes.Kit == null, $"{foes.Length}");
        static MeshInstance3D Piece(Node of, string name) => of.FindChildren(name, "MeshInstance3D", true, false).OfType<MeshInstance3D>().FirstOrDefault();
        MeshInstance3D mine = Piece(_player.Visual, "KORI"), theirs = Piece(foes[0], "body_Cube");
        static Color? Coat(MeshInstance3D of) => of.GetSurfaceOverrideMaterial(0) is StandardMaterial3D { DetailEnabled: true } paint ? paint.DetailAlbedo.GetImage().GetPixel(0, 0) : null;
        var red = (theirs?.GetSurfaceOverrideMaterial(0) as StandardMaterial3D)?.AlbedoColor ?? Colors.Black;
        Check("The player is KORI, and they are soldiers in red shirts", mine != null && Coat(mine) == null && foes.All(f => Piece(f, "KORI") == null && Piece(f, "body_Cube") != null) && red.R > 3f * red.G && red.R > 3f * red.B, $"{red}");
        Check("A soldier's own pants, face and boots", new[] { "leg_hi_l*", "head_*", "foot_l*" }.All(n => Piece(foes[0], n).GetSurfaceOverrideMaterial(0) == null), "undyed");
        var worn = new List<(string Name, Color Shirt)> { ("Enemy", red) };
        foreach (string name in DemoPlayer.ClassNames.Skip(1)) { _player.UseClass(name); worn.Add((name, Coat(mine) ?? red)); }
        static float Apart(Color a, Color b) => new Vector3(a.R - b.R, a.G - b.G, a.B - b.B).Length();
        var alike = (from a in worn from b in worn where a.Name != b.Name orderby Apart(a.Shirt, b.Shirt) select (a.Name, b.Name, Gap: Apart(a.Shirt, b.Shirt))).First();
        Check("Every class has a coat of its own", alike.Gap > 0.2f, $"closest: {alike}");
        var cloth = ((StandardMaterial3D)mine.GetSurfaceOverrideMaterial(0)).AlbedoTexture.GetImage().GetPixel(230, 440);
        Check("The dye goes on bleached cloth", cloth.S < 0.02f && cloth.V > 0.75f, $"{cloth}");
        var dyed = _player.Visual.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Where(m => m.GetSurfaceOverrideMaterialCount() > 0 && m.GetSurfaceOverrideMaterial(0) == mine.GetSurfaceOverrideMaterial(0));
        Check("What KORI holds keeps its own look", dyed.All(m => m.Name.ToString().StartsWith("KORI")), string.Join(", ", dyed.Select(m => m.Name)));
        _player.UseClass("None");
        Check("Without a class it is KORI's own coat again", Coat(mine) == null && mine.GetActiveMaterial(0) is StandardMaterial3D { DetailEnabled: false }, "");
        var roamer = foes.Single(f => f.Mode == DummyMode.Roam);
        Vector3 home = roamer.GlobalPosition;
        float far = 0f, still = 0f;
        var idler = foes.Single(f => f.Mode == DummyMode.Idle);
        Vector3 spot = idler.GlobalPosition;
        for (int i = 0; i < 360; i++) { await Frames(1); far = Mathf.Max(far, Flat(roamer.GlobalPosition - home)); still = Mathf.Max(still, Flat(idler.GlobalPosition - spot)); }
        Check("One walks about", far is > 1f and < 5f && still < 0.05f, $"up to {far:0.0} m from home");
        Check("One has a knife", foes.Count(f => f.Combatant.Armed) == 1 && foes.Single(f => f.Combatant.Armed).Mode == DummyMode.Knife, "armed");
    }

    private async Task Hurting()
    {
        float hurt = 0f;
        Action<float, string> onHurt = (amount, _) => hurt += amount;
        Motor.Hurt += onHurt;
        async Task<float> Drop(float height, int rating, bool roll = false)
        {
            await Place(Open);
            Self.Restore();
            Motor.Agility.Rating = rating;
            hurt = 0f;
            _player.GlobalPosition = Open + Vector3.Up * height;
            if (roll) _player.Velocity = new Vector3(0f, 0f, -5f);
            if (roll) Input.ActionPress("forward");
            await Frames(30);
            for (int i = 0; i < 300 && (!_player.IsOnFloor() || Motor.IsRagdolling || Motor.IsFallen); i++) await Frames(1);
            await Frames(5);
            Input.ActionRelease("forward");
            return hurt;
        }
        float low = await Drop(1.5f, 8), middle = await Drop(5f, 8), high = await Drop(8f, 8), rolled = await Drop(5f, 10, true);
        Check("A longer drop hurts more", low == 0f && middle > 3f && high > middle * 1.5f, $"1.5 m {low:0}, 5 m {middle:0}, 8 m {high:0}");
        Check("A roll saves most of it", rolled < middle * 0.6f, $"{rolled:0} instead of {middle:0}");
        await Drop(5f, 8);
        Check("It comes off the player's health", Mathf.IsEqualApprox(Self.Health, Self.MaxHealth - hurt), $"{Self.Health:0} left");
        float left = Self.Health;
        _player.HealsTo = 1f;
        await Frames(60 * 8);
        _player.HealsTo = 1f / 3f;
        Check("Health comes back with rest", Self.Health > left + 5f, $"{left:0} to {Self.Health:0}");
        Motor.FallDamage = false;
        Check("Fall damage can be switched off", await Drop(5f, 8) == 0f, "none");
        Motor.FallDamage = true;
        Motor.Hurt -= onHurt;
    }

    private async Task Limp()
    {
        var ragdoll = Motor.Ragdoll;
        async Task Tumble(Vector3 from, Vector3 velocity, Vector3 spin, int frames)
        {
            await Place(from);
            Motor.StayDown = true;
            _player.Velocity = velocity;
            Motor.StartRagdoll(spin);
            await Frames(frames);
        }
        // The knees as drawn: 0 is straight, below that is bent backward
        var skeleton = _player.Weapons.Skeleton;
        int Bone(string ending) { for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(ending)) return i; return -1; }
        Quaternion Turn(int bone) => skeleton.GetBoneGlobalPose(bone).Basis.GetRotationQuaternion() * skeleton.GetBoneGlobalRest(bone).Basis.GetRotationQuaternion().Inverse();
        float least = 0f, most = 0f;
        void Knees()
        {
            if (!Motor.IsRagdolling) return;
            foreach (string side in new[] { "Left", "Right" })
            {
                Quaternion knee = Turn(Bone(side + "UpLeg")).Inverse() * Turn(Bone(side + "Leg"));
                float bend = Mathf.RadToDeg(Mathf.Wrap(2f * Mathf.Atan2(knee.X, knee.W), -Mathf.Pi, Mathf.Pi));
                (least, most) = (Mathf.Min(least, bend), Mathf.Max(most, bend));
            }
        }
        skeleton.SkeletonUpdated += Knees;
        for (int i = 0; i < 4; i++) await Tumble(Open + Vector3.Up * 4f, new Vector3(i - 2f, 0f, -5f), new Vector3(8f * (i % 2 * 2 - 1), 3f * i, 6f), 150);
        skeleton.SkeletonUpdated -= Knees;
        Check("Knees only bend the way knees do", least > -5f && most is > 30f and < 142f, $"{least:0} to {most:0} degrees");

        // Let go: onto the front if on the back, a moment prone, then up
        Self.Restore();
        await Tumble(Open, new Vector3(0f, 0f, 3f), Vector3.Right * 5f, 120);
        Motor.StayDown = false;
        bool prone = false, fell = false;
        Action<bool> onFell = front => fell = front;
        Motor.Fell += onFell;
        for (int i = 0; i < 480 && (Motor.IsRagdolling || Motor.IsFallen); i++) { await Frames(1); prone |= Motor.IsPronedOut; }
        Motor.Fell -= onFell;
        Check("Gets up from the front, by way of prone", prone && fell && !Motor.IsRagdolling && !Motor.IsFallen, "face down first");

        // A hand reaches when its button is held, and closes on what it meets
        await Tumble(Open, Vector3.Zero, Vector3.Zero, 90);
        var foe = Foe(ragdoll.Center + new Vector3(0f, -ragdoll.Center.Y, -0.75f));
        await Frames(5);
        GodotObject held = null;
        Action<GodotObject, int> onGrab = (what, _) => held = what;
        ragdoll.Grabbed += onGrab;
        Input.ActionPress("limb_right_hand");
        Input.ActionPress("limb_left_hand");
        for (int i = 0; i < 180 && held == null; i++) await Frames(1);
        bool holding = ragdoll.IsHolding(0) || ragdoll.IsHolding(1);
        Input.ActionRelease("limb_right_hand");
        Input.ActionRelease("limb_left_hand");
        await Frames(10);
        Check("A limp hand grabs, and opens again", held != null && holding && !ragdoll.IsHolding(0) && !ragdoll.IsHolding(1), $"{(held as Node)?.Name}");
        held = null;
        ragdoll.CanGrab = false;
        Input.ActionPress("limb_right_hand");
        await Frames(90);
        Input.ActionRelease("limb_right_hand");
        Check("Grabbing can be switched off", held == null, "nothing held");
        ragdoll.CanGrab = true;
        ragdoll.Grabbed -= onGrab;
        foe.QueueFree();
        Motor.StayDown = false;
    }

    // However the body lies, a heel folds to the back of the thigh, never over the front of it
    private async Task KneesInMoves()
    {
        var skeleton = _player.Weapons.Skeleton;
        int Bone(string ending) { for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(ending)) return i; return -1; }
        float least = 0f, aside = 0f;
        void Knees()
        {
            foreach (string side in new[] { "Left", "Right" })
            {
                int thigh = Bone(side + "UpLeg");
                Transform3D upper = skeleton.GetBoneGlobalPose(thigh);
                Vector3 knee = skeleton.GetBoneGlobalPose(Bone(side + "Leg")).Origin, along = (knee - upper.Origin).Normalized();
                Vector3 shin = (skeleton.GetBoneGlobalPose(Bone(side + "Foot")).Origin - knee).Normalized();
                Vector3 front = upper.Basis.Orthonormalized() * skeleton.GetBoneGlobalRest(thigh).Basis.Orthonormalized().Inverse() * Vector3.Back;
                front = (front - along * front.Dot(along)).Normalized();
                least = Mathf.Min(least, Mathf.RadToDeg(Mathf.Atan2(-shin.Dot(front), shin.Dot(along))));
                aside = Mathf.Max(aside, Mathf.RadToDeg(Mathf.Asin(Mathf.Min(1f, Mathf.Abs(shin.Dot(along.Cross(front)))))));
            }
        }
        async Task Watch(string move, int rating, Func<Task> act)
        {
            await Place(Open);
            Motor.Agility.Rating = rating;
            await Frames(12);
            least = aside = 0f;
            skeleton.SkeletonUpdated += Knees;
            await act();
            skeleton.SkeletonUpdated -= Knees;
            Check($"Knees bend the right way: {move}", least > -6f, $"{least:0} degrees at worst");
        }
        async Task Sprint(int frames) { Input.ActionPress("forward"); Input.ActionPress("sprint"); await Frames(frames); }

        await Watch("skid", 8, async () => { await Sprint(40); Input.ActionRelease("forward"); Input.ActionRelease("sprint"); await Frames(40); });
        Check("The thigh turns with the foot in a skid", aside < 15f, $"shin {aside:0} degrees out of line at worst");
        await Watch("ragdoll into prone", 8, async () =>
        {
            Motor.StayDown = true;
            await Sprint(35);
            Motor.StartRagdoll(Vector3.Zero);
            await Frames(110);
            Motor.StayDown = false;
            for (int i = 0; i < 300 && (Motor.IsRagdolling || Motor.IsFallen); i++) await Frames(1);
        });
        bool climbed = false;
        float gap = 9f, knee = 9f;
        int palms = 0, looks = 0;
        await Watch("run up a wall", 16, async () =>
        {
            await Place(new Vector3(-16f, 0.05f, -21f), Mathf.Pi);
            Input.ActionPress("forward");
            for (int i = 0; i < 90 && _player.GlobalPosition.Z < -17f; i++) await Frames(1);
            await Tap("jump");
            for (int i = 0; i < 90; i++)
            {
                await Frames(1);
                if (!Motor.IsWallClimbing) { if (climbed) break; continue; }
                climbed = true;
                if (!_player.IsOnWall()) continue;
                Vector3 wall = Motor.WallNormal, body = _player.GlobalPosition;
                gap = float.MaxValue;
                foreach (string side in new[] { "LeftHand", "RightHand" })
                    gap = Mathf.Min(gap, (skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(Bone(side)).Origin - body).Dot(wall) + 0.35f);
                foreach (string side in new[] { "LeftLeg", "RightLeg" })
                    knee = Mathf.Min(knee, (skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(Bone(side)).Origin - body).Dot(wall) + 0.35f);
                looks++;
                if (gap < 0.2f) palms++;
            }
        });
        Check("A palm is on the wall while running up it", climbed && looks > 5 && palms > looks * 0.7f, $"{palms} of {looks} ticks, last {gap:0.00} m off");
        Check("The knees stay out of the wall", climbed && knee > 0.05f, $"{knee:0.00} m off at the nearest");
        bool slid = false;
        await Watch("slide into prone", 12, async () => { await Sprint(40); await Tap("slide"); await Frames(3); slid = Motor.IsSliding; await Frames(110); });
        Check("It did slide", slid, "sprinting");
        foreach (var (name, way) in new[] { ("back roll", Vector3.Back), ("forward roll", Vector3.Forward), ("side roll", Vector3.Right) })
            await Watch(name, 9, async () => { Motor.FaceView = true; Motor.TryDodgeRoll(way, 3.5f); await Frames(50); });
        await Watch("jump", 8, async () => { await Tap("jump"); await Frames(70); });
        Motor.Agility.Rating = 8;
        await Place(Open);
    }

    private static int BoneOf(Skeleton3D skeleton, string ending) { for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(ending)) return i; return -1; }

    // One clip runs into the next: no hand, foot or knee changes speed too much in a single tick. And feet stay above the floor.
    private async Task Joined()
    {
        var skeleton = _player.Weapons.Skeleton;
        int[] bones = Array.ConvertAll(new[] { "Head", "LeftHand", "RightHand", "LeftLeg", "RightLeg", "LeftFoot", "RightFoot" }, b => BoneOf(skeleton, b));
        var at = new Vector3[bones.Length];
        var speed = new Vector3[bones.Length];
        float worst = 0f, lowest = 9f;
        int seen = 0;
        void Watch()
        {
            float jolt = 0f;
            for (int i = 0; i < bones.Length; i++)
            {
                Vector3 now = skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(bones[i]).Origin;
                if (i >= 5) lowest = Mathf.Min(lowest, now.Y);
                now -= _player.GlobalPosition;
                Vector3 v = (now - at[i]) * 60f;
                if (seen > 1) jolt = Mathf.Max(jolt, (v - speed[i]).Length());
                (at[i], speed[i]) = (now, v);
            }
            seen++;
            worst = Mathf.Max(worst, jolt);
        }
        async Task During(Func<Task> act)
        {
            (worst, lowest, seen) = (0f, 9f, 0);
            skeleton.SkeletonUpdated += Watch;
            await act();
            skeleton.SkeletonUpdated -= Watch;
        }
        async Task Run(string name, Vector3 from, int rating, int lead, bool sprint, string button)
        {
            await Place(from);
            Motor.Agility.Rating = rating;
            await Frames(12);
            Input.ActionPress("forward");
            if (sprint) Input.ActionPress("sprint");
            await Frames(lead);
            await During(async () => { await Tap(button); await Frames(45); });
            Check($"Runs smoothly into and out of a {name}", worst < 26f, $"{worst:0} m/s in a tick at worst");
        }
        await Run("dash", Open, 12, 36, false, "dash");
        await Run("slide", Open, 12, 40, true, "slide");
        await Run("mantle", new Vector3(-4f, 0.05f, -6.3f), 8, 3, false, "jump");

        await Place(Open);
        Motor.Agility.Rating = 8;
        foreach (string clip in new[] { "takeover", "suplex", "dropkick" })
        {
            await Frames(30);
            await During(async () => { _player.Animator.Wrestle(clip, 1.1f); await Frames(75); });
            Check($"Feet stay on the floor: {clip}", lowest > 0.04f, $"ankle {lowest:0.00} m up at the lowest");
        }
    }

    // Being hit shows, and shows where from
    private async Task Flinches()
    {
        await Place(Open);
        foreach (var (name, damage, way, clip) in new[] { ("in the head", 20f, 1f, "flinch_head"), ("in the body", 9f, 1f, "flinch_body"), ("from behind", 9f, -1f, "flinch_back") })
        {
            var foe = Foe(Open + new Vector3(0f, 0f, -4f));
            await Frames(20);
            var skeleton = (Skeleton3D)foe.FindChildren("*", "Skeleton3D", true, false)[0];
            Vector3 Head() => skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(BoneOf(skeleton, "Head")).Origin;
            Vector3 rest = Vector3.Zero;
            float moved = 0f, lowest = 9f;
            bool started = false;
            void Watch()
            {
                if (!started) (rest, started) = (Head(), true);
                moved = Mathf.Max(moved, Head().DistanceTo(rest));
                foreach (string foot in new[] { "LeftFoot", "RightFoot" }) lowest = Mathf.Min(lowest, (skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(BoneOf(skeleton, foot)).Origin).Y);
            }
            skeleton.SkeletonUpdated += Watch;
            await Frames(2);
            foe.TakeHit(damage, Vector3.Zero, -foe.Combatant.Facing * way);
            string played = foe.Current;
            await Frames(45);
            skeleton.SkeletonUpdated -= Watch;
            Check($"Reels when hit {name}", played == clip && moved > 0.15f && lowest > 0.04f, $"{played}, head moved {moved:0.00} m, ankle {lowest:0.00} m up");
            foe.QueueFree();
            await Frames(2);
        }
    }

    private async Task FaceUp()
    {
        await Place(Open);
        Motor.Agility.Rating = 10;
        await Frames(20);
        await Tap("prone");
        await Frames(40);
        bool prone = Motor.IsProne && !Motor.IsSupine;
        await Tap("dash");
        await Frames(50);
        float chest = Chest().Dot(Vector3.Up);
        Check("Dash while prone turns face up", prone && Motor.IsProne && Motor.IsSupine && !Motor.IsDashing && chest > 0.7f, $"chest up {chest:0.00}");
        Input.ActionPress("knife");
        await Frames(1);
        Input.ActionRelease("knife");
        Input.ActionPress("aim");
        await Frames(30);
        bool thrown = false;
        Action onThrow = () => thrown = true;
        _player.Weapons.KnifeThrown += onThrow;
        await Tap("attack");
        await Frames(40);
        Input.ActionRelease("aim");
        _player.Weapons.KnifeThrown -= onThrow;
        Check("Throws a knife lying face up", thrown && Motor.IsSupine, "thrown");
        await Tap("knife");
        await Tap("dash");
        await Frames(50);
        Check("And turns back", Motor.IsProne && !Motor.IsSupine && Chest().Y < -0.5f, $"chest {Chest().Y:0.00}");
        await Tap("jump");
        await Frames(30);
    }

    // Which way the chest faces
    private Vector3 Chest()
    {
        var skeleton = _player.Weapons.Skeleton;
        Vector3 At(string ending) { for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(ending)) return skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(i).Origin; return Vector3.Zero; }
        return (At("LeftArm") - At("RightArm")).Cross(At("Neck") - At("Hips")).Normalized();
    }

    private async Task Tucked()
    {
        var animator = _player.Animator;
        async Task<string> Aerial(bool slide)
        {
            await Place(Open);
            Motor.Agility.Rating = 16;
            await Frames(5);
            Input.ActionPress("right");
            await Frames(2);
            await Tap("flip");
            if (slide) { while (Motor.FlipProgress < 0.4f) await Frames(1); Input.ActionPress("slide"); }
            await Frames(8);
            string clip = animator.Current;
            Input.ActionRelease("slide");
            Input.ActionRelease("right");
            await Frames(80);
            return clip;
        }
        string plain = await Aerial(false), swapped = await Aerial(true);
        animator.TuckedAerials = true;
        string tucked = await Aerial(false);
        animator.TuckedAerials = false;
        Check("Side aerial tucks by option or button", plain == "side_aerial_right" && swapped == "side_aerial_tuck_right" && tucked == "side_aerial_tuck_right", $"{plain}, {swapped}, {tucked}");
        Check("And lands on the feet either way", _player.IsOnFloor() && !Motor.IsFallen && !Motor.IsRagdolling && _player.Visual.GlobalBasis.Y.Normalized().Y > 0.95f, $"{_player.Visual.GlobalBasis.Y.Normalized().Y:0.00}");
        Check("The view turns with the body from the start", new ParkourCamera().FirstPersonTilt, "on");
        await SlideOnBack();
        await Overhead();
        var cue = _player.GetNode<FlipCue>("FlipCue");
        Check("The ring is white in time and red when not", cue.Color == Colors.White && cue.FailColor.R > 0.7f && cue.FailColor.B < 0.4f, "white, red");
    }

    // Feet first from the slide until up again
    private async Task SlideOnBack()
    {
        await Place(Open);
        var skeleton = _player.Animator.Upper.GetSkeleton();
        Vector3 At(string bone) { for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(bone)) return skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(i).Origin; return default; }
        Input.ActionPress("forward");
        Input.ActionPress("sprint");
        await Frames(40);
        await Tap("slide");
        Input.ActionRelease("sprint");
        await Frames(3);
        Vector3 way = (_player.Velocity with { Y = 0f }).Normalized();
        bool slid = Motor.IsSliding;
        for (int i = 0; i < 120 && Motor.IsSliding; i++) await Frames(1);
        Input.ActionRelease("forward");
        float worst = 1f, chest = 1f;
        for (int i = 0; i < 60; i++)
        {
            await Frames(1);
            Vector3 legs = ((At("LeftFoot") + At("RightFoot")) / 2f - At("Hips")) with { Y = 0f };
            worst = Mathf.Min(worst, legs.Normalized().Dot(way));
            // Up out of the chest: the right side of the body crossed with the way the spine goes
            chest = Mathf.Min(chest, (At("LeftArm") - At("RightArm")).Normalized().Cross((At("Neck") - At("Hips")).Normalized()).Y);
        }
        Check("A slide ends face up, feet still first", slid && Motor.IsProne && Motor.IsSupine && worst > 0.9f && chest > 0.3f, $"legs {worst:0.00}, chest {chest:0.00}, {_player.Animator.Current}");
        await Tap("jump");
        await Frames(3);
        string up = _player.Animator.Current;
        await Frames(120);
        Check("And sits up from it", up == (Motor.HasKipUp ? "kip_up" : "sit_up") && _player.IsOnFloor() && !Motor.IsCrouching, up);
    }

    // The pistol straight up, in each view
    private async Task Overhead()
    {
        string bad = "";
        var box = new StaticBody3D { CollisionLayer = 1 };
        box.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(3f, 0.2f, 3f) } });
        await Place(Open);
        AddChild(box);
        box.GlobalPosition = _player.GlobalPosition + Vector3.Up * 6.6f;
        await Tap("pistol");
        Input.ActionPress("aim");
        foreach (var view in Enum.GetValues<CameraView>())
        {
            _player.Camera.View = view;
            _player.Camera.ResetPitch();
            await Frames(40);
            _player.Camera.AddPitch(3f);
            await Frames(60);
            Vector3 aim = _player.Weapons.AimPoint;
            if (_player.Camera.Pitch < 1.5f || !aim.IsFinite() || Mathf.Abs(aim.Y - box.GlobalPosition.Y) > 0.3f || _player.Camera.Camera.GlobalPosition.Y < 0f) bad += $" {view}: pitch {_player.Camera.Pitch:0.00}, aim {aim}, eye {_player.Camera.Camera.GlobalPosition};";
        }
        Input.ActionRelease("aim");
        await Tap("pistol");
        _player.Camera.ResetPitch();
        _player.Camera.View = CameraView.ThirdPerson;
        box.QueueFree();
        await Frames(30);
        Check("Aims at what is straight overhead in every view", bad == "", bad == "" ? "3 views" : bad);
    }

    private async Task Wall()
    {
        await Place(new Vector3(31.4f, 0.1f, 14f));
        Input.ActionPress("walk");
        Input.ActionPress("forward");
        await Frames(50);
        Input.ActionRelease("forward");
        Input.ActionRelease("walk");
        await Frames(20);
        bool touching = _player.Animator.Hands.IsTouching(0) || _player.Animator.Hands.IsTouching(1);
        await Place(Open);
        await Frames(40);
        bool away = _player.Animator.Hands.IsTouching(0) || _player.Animator.Hands.IsTouching(1);
        Check("A hand goes to a wall close by", touching && !away, "on the wall, not in the open");
    }

    private async Task LimbClimb()
    {
        var at = new Vector3(70f, 0.1f, 24.7f);
        Motor.Agility.Rating = 12;
        async Task Start()
        {
            await Place(at);
            await Frames(10);
            Input.ActionPress("forward");
            await Tap("jump");
            await Frames(15);
            Input.ActionRelease("forward");
        }
        await Start();
        Check("Limb climbing is off by default", !Motor.IsLimbClimbing, "plain jump");
        Motor.LimbClimbing = true;
        await Start();
        bool on = Motor.IsLimbClimbing;
        await Frames(30);
        int hold = Motor.Limbs.Count(l => l.On);
        float y = _player.GlobalPosition.Y;
        await Frames(60);
        Check("Takes hold with all four limbs and stays", on && hold == 4 && Mathf.Abs(_player.GlobalPosition.Y - y) < 0.05f, $"{hold} on");
        Vector3 hand = Motor.Limbs[1].Point;
        Input.ActionPress("limb_right_hand");
        Input.ActionPress("right");
        await Frames(40);
        bool free = Motor.FreeLimb == 1;
        Input.ActionRelease("limb_right_hand");
        await Frames(2);
        Input.ActionRelease("right");
        await Frames(30);
        Check("One limb is placed by hand", free && Motor.Limbs[1].On && Motor.Limbs[1].Point.X > hand.X + 0.08f, $"{Motor.Limbs[1].Point.X - hand.X:0.00} m to the right, {(free ? "" : "not free, ")}hold {Motor.Limbs[1].Quality:0.0}, {Motor.Limbs[1].Moved:0.0}");
        float grip = Motor.Grip, worst = 0f;
        Input.ActionPress("forward");
        for (int i = 0; i < 1200 && Motor.IsLimbClimbing; i++)
        {
            await Frames(1);
            worst = Mathf.Max(worst, Motor.Limbs.Where(l => l.On).Select(l => Mathf.Abs(l.Point.Z - 24f)).DefaultIfEmpty().Max());
        }
        for (int i = 0; i < 150 && _player.GlobalPosition.Y < 5.3f; i++) { if (Motor.IsHanging && i % 20 == 0) await Tap("jump"); await Frames(1); }
        Input.ActionRelease("forward");
        Check("Climbs to the top", _player.GlobalPosition.Y > 5.3f && worst < 0.12f, $"{_player.GlobalPosition.Y:0.0} m up, limbs within {worst * 100f:0} cm of the wall");
        Check("Climbing tires the hands", Motor.LimitedGrip && grip <= 1f, $"{grip:0.00}");
        await Start();
        await Tap("slide");
        await Frames(5);
        Check("Slide lets go of the wall", !Motor.IsLimbClimbing, "down");
        async Task<int> Try(Vector3 from, float yaw)
        {
            await Place(from, yaw);
            await Frames(10);
            await Tap("jump");
            await Frames(40);
            return Motor.IsLimbClimbing ? Motor.Limbs.Count(l => l.On) : 0;
        }
        Check("A bare wall can't be climbed limb by limb", await Try(new Vector3(-16f, 0.1f, -16.6f), Mathf.Pi) == 0, "nothing to hold");
        // The same kind of wall with two small unmarked ledges on it: enough for the hands and feet
        var ledges = new List<StaticBody3D>();
        foreach (float up in new[] { 0.4f, 1.9f })
        {
            var ledge = new StaticBody3D { Position = new Vector3(-16f, up, -15.98f) };
            ledge.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.6f, 0.05f, 0.12f) } });
            AddChild(ledge);
            ledges.Add(ledge);
        }
        await Frames(2);
        int small = await Try(new Vector3(-16f, 0.1f, -16.6f), Mathf.Pi);
        Check("Small ledges are enough to hold", small == 4, $"{small} on");
        foreach (var ledge in ledges) ledge.QueueFree();
        Motor.LimbClimbing = false;
        await Frames(60);
    }

    private CombatDummy Foe(Vector3 at, DummyMode mode = DummyMode.Idle)
    {
        var foe = new CombatDummy { Mode = mode, Position = at, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(foe);
        return foe;
    }

    private async Task Cover()
    {
        Motor.Agility.Rating = 10;
        async Task Walk(Vector3 from, float yaw, int frames)
        {
            await Place(from, yaw);
            await Frames(10);
            Input.ActionPress("walk");
            Input.ActionPress("forward");
            await Frames(frames);
            Input.ActionRelease("forward");
            Input.ActionRelease("walk");
            await Frames(40);
        }
        var wall = new Vector3(-14.5f, 0.1f, -17.4f);
        await Walk(wall, Mathf.Pi, 60);
        Check("Empty-handed there is no leaning", !Motor.IsTakingCover, "stands");
        await Tap("pistol");
        await Walk(wall, Mathf.Pi, 60);
        string lean = _player.Animator.Current;
        float over = Mathf.RadToDeg(_player.Visual.GlobalBasis.Y.AngleTo(Vector3.Up));
        Check("Armed, a wall is leaned on", Motor.IsTakingCover && !Motor.IsLowCover && lean.StartsWith("lean_side") && over is > 5f and < 16f, $"{lean}, {over:0} degrees over");
        string broke = LongPlay(_player.Animator);
        _player.Rotation = new Vector3(0f, 0.6f, 0f);
        await Frames(40);
        Check("Looking away from it, the back is on it", _player.Animator.Current == "lean_back", _player.Animator.Current);
        Input.ActionPress("aim");
        await Frames(30);
        Check("Aiming comes off the wall", !_player.Animator.Current.StartsWith("lean") && _player.Weapons.IsRaised, _player.Animator.Current);
        Input.ActionRelease("aim");
        Input.ActionPress("forward");
        await Frames(30);
        Input.ActionRelease("forward");
        Check("Walking off leaves it", !Motor.IsTakingCover, "away");
        await Frames(30);
        broke ??= LongPlay(_player.Animator);
        over = Mathf.RadToDeg(_player.Visual.GlobalBasis.Y.AngleTo(Vector3.Up));
        Check("A long lean at a high frame rate still lets go", broke == null && over < 2f, broke ?? $"{over:0.0} degrees over");

        var low = new Vector3(-14.6f, 0.1f, 26f);
        await Walk(low, -Mathf.Pi / 2f, 45);
        bool hidden = Motor.IsLowCover && Motor.IsCrouching;
        Input.ActionPress("aim");
        await Frames(30);
        bool up = !Motor.IsCrouching && Motor.IsTakingCover;
        Input.ActionRelease("aim");
        await Frames(40);
        Check("Armed, low cover is crouched behind, and aiming stands up", hidden && up && Motor.IsCrouching, $"hidden {hidden}, up to aim {up}, down again {Motor.IsCrouching}");
        await Tap("slide");
        await Frames(50);
        Check("Standing up by hand holds", !Motor.IsCrouching && !Motor.IsTakingCover, "stays up");
        await Walk(low, -Mathf.Pi / 2f, 45);
        Input.ActionPress("backward");
        await Frames(15);
        Input.ActionRelease("backward");
        await Frames(30);
        Check("Backing away stands up", !Motor.IsCrouching && !Motor.IsTakingCover, $"at {_player.GlobalPosition.X:0.0}, crouched {Motor.IsCrouching}, in cover {Motor.IsTakingCover}");
        Motor.AutoCover = false;
        await Walk(low, -Mathf.Pi / 2f, 45);
        Check("Cover can be turned off", !Motor.IsCrouching && !Motor.IsTakingCover, "stands");
        Motor.AutoCover = true;

        // The weapon has to be seen: in front of the body from outside, in the view from inside
        await Place(Open);
        await Tap("slide");
        await Frames(50);
        var gun = _player.Weapons.Skeleton.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Where(m => m.IsVisibleInTree()).ToArray();
        Vector3 hand = _player.GlobalBasis.Inverse() * (_player.Weapons.Ik.Right.Target - _player.GlobalPosition);
        Check("A crouched character holds the weapon in front", Motor.IsCrouching && gun.Length > 0 && _player.Weapons.IsShown && hand.Z < -0.2f && hand.Y > 0.35f, $"{-hand.Z:0.00} m ahead, {hand.Y:0.00} m up");
        await Tap("slide");
        await Tap("pistol");
        await Frames(20);
    }

    // Stunts need room, and a dash can't be thrown into a ragdoll for speed
    private async Task Spacing()
    {
        async Task<(bool Down, float Far)> Run(Vector3 from, float yaw, int run, string move, int then, string next = null)
        {
            await Place(from, yaw);
            await Frames(10);
            Input.ActionPress("sprint");
            Input.ActionPress("forward");
            await Frames(run);
            Vector3 at = _player.GlobalPosition;
            if (move != null) await Tap(move);
            await Frames(then);
            if (next != null) Input.ActionPress(next);
            bool down = false;
            for (int i = 0; i < 100; i++) { await Frames(1); down |= Motor.IsRagdolling || Motor.IsFallen; if (i == 3) { Input.ActionRelease("forward"); Input.ActionRelease("sprint"); } }
            float far = Flat(Motor.Ragdoll.IsActive ? Motor.Ragdoll.Center - at : _player.GlobalPosition - at);
            if (next != null) Input.ActionRelease(next);
            return (down, far);
        }
        // Wall face at z = -16
        Motor.Agility.Rating = 14;
        var close = await Run(new Vector3(-16f, 0.1f, -23.5f), Mathf.Pi, 38, "flip", 26);
        var roomy = await Run(new Vector3(54f, 0.1f, 34f), 0f, 38, "flip", 26);
        Check("A round-off into a wall ends in a crash, in the open it doesn't", close.Down && !roomy.Down, $"{close.Down}, {roomy.Down}");
        var dashed = await Run(new Vector3(-16f, 0.1f, -21f), Mathf.Pi, 28, "dash", 10);
        Check("Dashing into a wall at a sprint ends in a crash", dashed.Down, $"{dashed.Down}");
        var plain = await Run(Open, 0f, 45, null, 4, "ragdoll");
        var cheat = await Run(Open, 0f, 45, "dash", 3, "ragdoll");
        Check("Going limp in a dash carries no further than from a sprint", cheat.Down && cheat.Far < plain.Far + 1.2f, $"{cheat.Far:0.0} m, {plain.Far:0.0} m from a sprint");
        for (int i = 0; i < 500 && (Motor.IsRagdolling || Motor.IsFallen); i++) await Frames(1);
        Check("Limp on the floor ends up prone", Motor.IsProne, _player.Animator.Current);
        await Tap("jump");
        await Frames(10);
        string rising = _player.Animator.Current;
        for (int i = 0; i < 200 && Motor.IsRising; i++) await Frames(1);
        Check("Gets up with the hands", rising is "push_up" or "sit_up" && !Motor.IsCrouching, rising);
    }

    private async Task Pushing()
    {
        await Place(Open);
        Motor.Agility.Rating = 9;
        Self.Restore();
        var foe = Foe(Open + Vector3.Forward * 5f);
        await Frames(10);
        Vector3 stood = foe.GlobalPosition;
        float energy = Motor.Stamina, stamina = Self.Stamina;
        bool pushed = false;
        Action<Combatant> onShove = _ => { pushed = true; (energy, stamina) = (energy - Motor.Stamina, stamina - Self.Stamina); };
        Classes.Shover.Shoved += onShove;
        Input.ActionPress("forward");
        for (int i = 0; i < 180 && !pushed; i++) await Frames(1);
        Input.ActionRelease("forward");
        float exposed = Self.Exposed;
        await Frames(40);
        Classes.Shover.Shoved -= onShove;
        Check("Running into a foe pushes them", pushed && foe.GlobalPosition.DistanceTo(stood) > 0.7f, $"{foe.GlobalPosition.DistanceTo(stood):0.0} m");
        Check("It costs stamina", stamina > 15f && energy > 0.05f, $"{stamina:0} and {energy * 100f:0}%");
        await Place(Open);
        Self.Restore();
        Self.Take(new HitInfo { Damage = 10f, Direction = Vector3.Back });
        float normal = Self.MaxHealth - Self.Health;
        Self.Restore();
        Self.Exposed = exposed;
        Self.Take(new HitInfo { Damage = 10f, Direction = Vector3.Back });
        Check("A hit just after a push hurts more", exposed > 0.5f && Self.MaxHealth - Self.Health >= normal * 1.4f, $"{Self.MaxHealth - Self.Health:0} instead of {normal:0}");
        Self.Restore();
        foe.QueueFree();
        await Frames(2);
    }

    private async Task<(CombatDummy, GrapplerKit)> Seize(DummyMode mode = DummyMode.Idle)
    {
        Classes.StandDown();
        await Place(Open);
        Self.Restore();
        var foe = Foe(Open + Vector3.Forward * 1.1f, mode);
        await Frames(10);
        await Tap("shared_lock");
        await Frames(20);
        return (foe, (GrapplerKit)Classes.Kit);
    }

    private async Task Wrestling()
    {
        _player.UseClass("Grappler");
        var heard = new HashSet<string>();
        Action<string, Vector3> onSound = (name, _) => heard.Add(name);
        _player.HitSounds.Played += onSound;
        var (foe, kit) = await Seize();
        await Tap("grap_grab");
        await Frames(40);
        bool held = kit.Hold.Victim == foe.Combatant;
        await Tap("grap_suplex");
        await Frames(5);
        bool over = kit.Hold.Move == HoldMove.Suplex;
        float highest = 0f;
        for (int i = 0; i < 40; i++) { await Frames(1); highest = Mathf.Max(highest, foe.Combatant.HeldPose.Origin.Y); }
        Check("Suplex", held && over && kit.Hold.Victim == null && foe.Combatant.Health <= 76f && foe.GlobalPosition.Z > _player.GlobalPosition.Z + 1f && foe.Combatant.Floored > 0f && heard.Contains("slam"), $"{100f - foe.Combatant.Health:0} damage, lands {foe.GlobalPosition.Z - _player.GlobalPosition.Z:0.0} m behind");
        await Frames(200);
        Check("They get up again", foe.Combatant.Floored <= 0f && foe.Current == "idle", foe.Current);
        foe.QueueFree();

        (foe, kit) = await Seize();
        await Tap("grap_grab");
        await Frames(40);
        await Tap("grap_lift");
        await Frames(45);
        float up = foe.Combatant.HeldPose.Origin.Y;
        bool lifted = kit.Hold.IsLifted && kit.Label(PadSlot.X) == "Hurl" && kit.Label(PadSlot.Y) == "Slam down";
        await Tap("grap_throw");
        await Frames(100);
        Check("Lifts overhead and throws", lifted && up > 1.8f && _player.GlobalPosition.Z - foe.GlobalPosition.Z > 3.5f, $"{up:0.0} m up, thrown {_player.GlobalPosition.Z - foe.GlobalPosition.Z:0.0} m");
        foe.QueueFree();

        (foe, kit) = await Seize(DummyMode.Knife);
        bool armed = foe.Combatant.Armed && kit.Label(PadSlot.LB) == "Disarm";
        await Tap("grap_disarm");
        await Frames(30);
        Check("Takes a knife away", armed && !foe.Combatant.Armed && kit.Label(PadSlot.LB) == "Taunt", "disarmed");
        Check("And keeps it", _player.Weapons.Items.Exists(i => i.Taken && i.Slot == Weapon.Knife), $"{_player.Weapons.Items.Count} carried");
        _player.Weapons.DropTaken();
        foe.QueueFree();
        _player.HitSounds.Played -= onSound;
        Classes.StandDown();
        _player.UseClass("None");
        await Frames(5);
    }

    private async Task Knife()
    {
        _player.UseClass("Fighter");
        Classes.StandDown();
        await Place(Open);
        Self.Restore();
        var foe = Foe(Open + Vector3.Forward * 1.1f);
        await Frames(10);
        await Tap("shared_lock");
        await Frames(20);
        var heard = new List<string>();
        Action<string, Vector3> onSound = (name, _) => heard.Add(name);
        _player.HitSounds.Played += onSound;
        bool drawn = _player.Weapons.Current == Weapon.Knife;
        await Tap("fighter_light");
        await Frames(25);
        Check("The Fighter fights with a knife", drawn && heard.Contains("cut") && foe.Combatant.Health < 100f, string.Join(", ", heard));
        float before = foe.Combatant.Health;
        int knives = _player.Weapons.Knives;
        await Frames(40);
        Input.ActionPress("fighter_palette1");
        await Frames(2);
        string label = Classes.Kit.Label(PadSlot.LB);
        await Tap("fighter_throw");
        await Frames(50);
        Input.ActionRelease("fighter_palette1");
        Check("And throws it", label == "Throw knife" && _player.Weapons.Knives == knives - 1 && foe.Combatant.Health < before, $"{before - foe.Combatant.Health:0} damage");
        foe.QueueFree();
        Classes.StandDown();
        _player.UseClass("None");
        await Frames(5);
        Check("Weapons as they were without the class", _player.Weapons.Current == Weapon.None, "put away");

        // Metal rings, by gun or blade
        heard.Clear();
        var target = _scene.GetNode<Target>("Course/Target_1");
        _player.HitSounds.Struck(target, target.GlobalPosition, 20f);
        int rang = heard.Count(h => h == "ring");
        _player.HitSounds.Struck(_scene.GetNode("Course/FloorEast"), Open, 20f);
        Check("Targets ring", rang == 1 && heard.Count == 1, string.Join(", ", heard));
        _player.HitSounds.Played -= onSound;
    }

    private async Task Sway()
    {
        await Place(Open);
        var camera = _player.Camera;
        await Tap("pistol");
        Input.ActionPress("aim");
        var sizes = new List<float>();
        foreach (int rating in new[] { 1, 8, 20 })
        {
            Motor.Agility.Rating = rating;
            await Frames(90);
            float most = 0f;
            for (int i = 0; i < 400; i++) { await Frames(1); most = Mathf.Max(most, camera.Sway.Length()); }
            sizes.Add(Mathf.RadToDeg(most));
        }
        Check("The aim sways less with agility", sizes[0] > 1.5f * sizes[1] && sizes[1] > 2f * sizes[2] && sizes[2] > 0.02f, string.Join(", ", sizes.Select(s => $"{s:0.00}")) + " degrees at 1, 8, 20");
        var views = new List<bool>();
        foreach (CameraView view in Enum.GetValues<CameraView>()) { camera.View = view; await Frames(60); views.Add(camera.Sway != Vector2.Zero); }
        camera.View = CameraView.ThirdPerson;
        camera.AimSway = false;
        await Frames(120);
        Check("In every view, unless switched off", views.All(v => v) && camera.Sway.Length() < 0.0005f, $"{views.Count} views");
        camera.AimSway = true;
        Input.ActionRelease("aim");
        await Tap("pistol");

        var lasts = new[] { 1, 8, 20 }.Select(r => { Motor.Agility.Rating = r; return Motor.SprintLasts; }).ToArray();
        Check("Fitter characters sprint longer", lasts[0] < lasts[1] * 0.6f && lasts[2] > lasts[1] * 2.5f, string.Join(", ", lasts.Select(l => $"{l:0} s")) + " at 1, 8, 20");
    }

    private async Task Buttons()
    {
        Check("Buttons are named as on the YXBA pad", PadButtons.Name(JoyButton.A) == "B" && PadButtons.Name(JoyButton.B) == "A" && PadButtons.Name(JoyButton.X) == "Y" && PadButtons.Name(JoyButton.Y) == "X", "B at the bottom, A on the right");
        var left = TestStations.All.Where(s => MoveList.Fill(s.Hint, true).Contains('{') || MoveList.Fill(s.Hint, true).Contains("not bound") || MoveList.Fill(s.Hint, false).Contains("not bound")).Select(s => s.Title).ToArray();
        Check("Every station names real buttons", left.Length == 0, left.Length == 0 ? $"{TestStations.All.Length} stations" : string.Join(", ", left));
        await Place(Open);
        await Frames(20);
        var pad = _player.Pad;
        string standing = pad.TextFor(PadSlot.B);
        await Tap("prone");
        await Frames(40);
        Check("The panel follows what the player is doing", pad.Visible && standing.StartsWith("Crouch") && pad.TextFor(PadSlot.X) == "Roll onto back" && pad.JumpText() == "Stand up", $"{standing}; {pad.TextFor(PadSlot.X)}");
    }

    // --- helpers

    private static float Flat(Vector3 v) => new Vector2(v.X, v.Z).Length();

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    // Twenty seconds at 240 frames a second in one go. Null, or what a rounding error that adds up broke.
    private static string LongPlay(Node node)
    {
        try { for (int i = 0; i < 4800; i++) node._Process(1 / 240.0); }
        catch (InvalidOperationException e) { return e.Message; }
        return null;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }

    private async Task Place(Vector3 pos, float yaw = 0f)
    {
        foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a);
        _player.Rotation = new Vector3(0f, yaw, 0f);
        _player.GlobalPosition = pos;
        _player.Velocity = Vector3.Zero;
        Motor.StayDown = false;
        Motor.CancelAll();
        await Frames(1);
    }
}
