using System;
using Godot;
using Bone = ParkourClasses.BodyChart.Bone;

namespace ParkourClasses;

// What has happened to a body, as it looks: blows that go from pink to near black the more of them land in one place, cuts that deepen
// and tear the cloth, blood that soaks out and runs down, mud from lying on bare earth, water up to where it reached, and the folds of its
// clothes as it moves. All of it is painted on one small map of the body (BodyChart), so a hundred hits cost no more to draw than one.
// Wounds fade as their part heals, blows through yellow and green. For Mixamo-style humanoids.
[GlobalClass]
public partial class WoundMarks : Node
{
    public static bool Enabled { get; set; } = true;            // wounds, for everyone
    public static bool Mud { get; set; } = true;
    public static bool Folds { get; set; } = true;
    public static float FoldsSeen { get; set; } = 14f;          // metres from the camera. Further off they are too small to see

    // What a blow adds to the darkest spot, of 1, which six of 15 damage fill. A cut of 15 opens the cloth, a second there goes deep
    public static float BlowBase { get; set; } = 0.08f;
    public static float BlowEach { get; set; } = 0.006f;
    public static float Dust { get; set; } = 0.25f;             // dirt off a floor that isn't earth, against earth
    public static float Settles { get; set; } = 1f;             // seconds of picking up dirt after it goes down, moving or not
    public static float OnHead { get; set; } = 0.6f;            // times the size of a mark there, so that one doesn't cover the face
    public static float KickWider { get; set; } = 1.4f;
    public static float CutBase { get; set; } = 0.42f;
    public static float CutEach { get; set; } = 0.012f;

    public Combatant Fighter { get; init; }
    public Skeleton3D Skeleton { get; init; }

    // For whoever needs the marks themselves, such as a piece cut off: four bytes a pixel, blows, cuts, blood, mud, and where each pixel is on the body
    public byte[] Painted { get; private set; }
    public BodyChart.Map Map { get; private set; }

    private const int Size = BodyChart.Size, Blows = 0, Cuts = 1, Blood = 2, Dirt = 3, Cell = 32;
    private const int Gash = 10, Hole = 11, Blow = 12, Soak = 13, Clod = 14, Tear = 15;
    private static readonly Random Dice = new(7);      // its own, so that how a mark looks never changes what an enemy does
    private const float Tick = 0.125f, LongestRun = 0.34f;
    private static byte[] _stamps;                              // the R of body_marks.png

    private sealed class Run { public int At, From; public float Ran, Spread; public BodyZone Zone; }

    private readonly System.Collections.Generic.List<Run> _runs = new();
    private readonly float[] _peak = new float[Wounds.Count], _fade = [1f, 1f, 1f, 1f, 1f, 1f], _fresh = new float[Wounds.Count];
    private readonly bool[] _marked = new bool[Wounds.Count];
    private BodyLook _look;
    private Transform3D[] _binds;
    private int[] _bones;
    private Image _image;
    private ImageTexture _texture;
    private readonly float[] _eyes = new float[2];
    private bool _changed, _muddy, _bloody, _water;
    private float _next, _dress;

    // Call it before anything is put in their hands
    public static WoundMarks On(Combatant fighter, Skeleton3D skeleton)
    {
        fighter.Follow(skeleton);
        var marks = new WoundMarks { Fighter = fighter, Skeleton = skeleton, Name = "WoundMarks" };
        fighter.AddChild(marks);
        return marks;
    }

    public override void _Ready()
    {
        _look = new BodyLook(Skeleton);
        _look.Dress();
        Measure();
        if (_binds == null) { SetProcess(false); return; }
        _bones = new int[BodyChart.Names.Length];
        for (int i = 0; i < Skeleton.GetBoneCount(); i++)
        {
            string name = Skeleton.GetBoneName(i);
            for (int n = 0; n < _bones.Length; n++) if (name.EndsWith(BodyChart.Names[n]) && (name.Length == BodyChart.Names[n].Length || !char.IsLetter(name[^(BodyChart.Names[n].Length + 1)]))) _bones[n] = i;
        }
        _next = Dice.NextSingle() * Tick;
        Fighter.ShowsWet = true;
        Fighter.Wounds.Hurt += Add;
        Fighter.Raised += Clean;
        Skeleton.SkeletonUpdated += Fold;
    }

    private void Measure() { foreach (var mesh in _look.Meshes) if (BodyChart.Binds(mesh.Skin, Skeleton) is { } binds) { _binds = binds; return; } }

    public override void _ExitTree()
    {
        if (_binds == null) return;
        Fighter.Wounds.Hurt -= Add;
        Fighter.Raised -= Clean;
        if (IsInstanceValid(Skeleton)) Skeleton.SkeletonUpdated -= Fold;
        _look.Undress();
    }

    // The most there is of each on a part, 0 to 1, as it shows now
    public (float Blows, float Cuts, float Blood, float Mud) On(BodyZone zone)
    {
        if (Painted == null) return default;
        Span<byte> most = stackalloc byte[4];
        foreach (int n in Map.Used)
            if (Map.Zone[n] == (int)zone) for (int k = 0; k < 4; k++) if (k != Cuts || Map.Bare[n] || Painted[n * 4 + k] > OldWound) most[k] = Math.Max(most[k], Painted[n * 4 + k]);
        float fade = _fade[(int)zone] / 255f;
        return (most[0] * fade, most[1] * fade, most[2] * fade, most[3] / 255f);
    }

    public void Clean()
    {
        _runs.Clear();
        Array.Clear(_marked);
        (_muddy, _bloody) = (false, false);
        if (Painted == null) return;
        // The player's scars stay with them
        for (int n = 0; n < Size * Size; n++)
        {
            byte scar = Fighter.IsPlayer && Map.Bare[n] ? Scarred(n) : (byte)0;
            (Painted[n * 4], Painted[n * 4 + 1], Painted[n * 4 + 2], Painted[n * 4 + 3]) = (0, scar, 0, 0);
        }
        Array.Clear(_eyes);
        Show();
        _changed = true;
    }

    // What a cut heals to: a pale line, on skin
    private const byte Scar = 30;
    // In the cuts of cloth: its frayed edge, the skin in the hole, a scar on that. What is above is the wound. The wound heals and the hole stays, until they get up again or dress
    private const byte Frayed = 40, Open = 80, OldWound = 100;
    public int Torn { get { int n = 0; if (Painted != null) foreach (int at in Map.Used) if (!Map.Bare[at] && Painted[at * 4 + Cuts] >= Open) n++; return n; } }
    private byte Scarred(int n) => !Map.Bare[n] ? Painted[n * 4 + Cuts] switch { > 180 or OldWound => OldWound, >= Open => Open, >= Frayed => Frayed, _ => (byte)0 } : (Painted[n * 4 + Cuts] >= 115 || Painted[n * 4 + Cuts] == Scar) ? Scar : (byte)0;

    public int Scars { get { int n = 0; if (Painted != null) foreach (int at in Map.Used) if (Painted[at * 4 + Cuts] == Scar) n++; return n; } }
    public (float Left, float Right) Squint => (Mathf.Min(1f, _eyes[0]) * _fade[0], Mathf.Min(1f, _eyes[1]) * _fade[0]);

    // --- wounds

    private void Add(Injury hurt)
    {
        if (!Enabled || !IsInsideTree() || hurt.Damage < 2f || !Ready()) return;
        int zone = (int)hurt.Zone;
        float lost = 1f - Fighter.Wounds.Health(hurt.Zone);
        // What is there already is as faded as it looks, and only the new one is new
        if (_marked[zone] && _fade[zone] < 0.99f)
        {
            foreach (int n in Map.Used)
            {
                if (Map.Zone[n] != zone) continue;
                (Painted[n * 4 + Blows], Painted[n * 4 + Blood]) = ((byte)(Painted[n * 4 + Blows] * _fade[zone]), (byte)(Painted[n * 4 + Blood] * _fade[zone]));
                if (_fade[zone] < 0.5f) Painted[n * 4 + Cuts] = Scarred(n);
            }
            if (zone == 0) (_eyes[0], _eyes[1]) = (_eyes[0] * _fade[0], _eyes[1] * _fade[0]);
        }
        (_peak[zone], _fade[zone], _marked[zone]) = (Mathf.Max(lost, 0.01f), 1f, true);

        var (spot, way) = Find(hurt.Zone);
        if (spot < 0) return;
        if (!hurt.Cut || hurt.Broke)
        {
            // A foot is larger than a fist
            float wide = hurt.Broke ? 0.3f : Mathf.Clamp(0.13f + hurt.Damage * 0.004f, 0.13f, 0.24f) * (Fighter.Blow?.Kick == true ? KickWider : 1f);
            Stamp(Blows, Blow, spot, way, wide, wide * 0.85f, hurt.Broke ? 0.6f : BlowBase + hurt.Damage * BlowEach);
        }
        if (!hurt.Cut) { _changed = true; return; }
        float deep = CutBase + hurt.Damage * CutEach;
        bool slash = Fighter.Blow?.Along != null;
        Stamp(Cuts, Tear, spot, way, slash ? Mathf.Clamp(0.22f + hurt.Damage * 0.0065f, 0.22f, 0.44f) : 0.1f, slash ? 0.15f : 0.09f, 1f);
        if (slash) Stamp(Cuts, Gash, spot, way, Mathf.Clamp(0.17f + hurt.Damage * 0.005f, 0.17f, 0.34f), 0.07f, deep);
        else Stamp(Cuts, Hole, spot, way, 0.06f, 0.06f, deep);
        Stamp(Blood, Soak, spot, way, slash ? 0.14f : 0.09f, 0.07f, 0.8f);
        _bloody = true;
        if (hurt.Bled > 0) { _runs.RemoveAll(r => r.Zone == hurt.Zone && r.Ran >= LongestRun); if (_runs.Count < 8) _runs.Add(new Run { At = spot, From = spot, Zone = hurt.Zone }); }
        _changed = true;
    }

    private bool Ready()
    {
        if (_binds == null) return false;
        if (Painted != null) return true;
        if (_look.Dress()) Measure();      // the clothes may have been changed this very moment
        var worn = new System.Collections.Generic.List<(ArrayMesh, Skin)>();
        foreach (var mesh in _look.Meshes) if (mesh.Mesh is ArrayMesh m) worn.Add((m, mesh.Skin));
        if (worn.Count == 0) return false;
        Map = BodyChart.Draw(worn, Skeleton);
        Painted = new byte[Size * Size * 4];
        _image = Image.CreateFromData(Size, Size, false, Image.Format.Rgba8, Painted);
        _look.Paint(_texture = ImageTexture.CreateFromImage(_image));
        return true;
    }

    // From the body at rest to where that bone has it now
    private Transform3D Now(Bone bone) => Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_bones[(int)bone]) * _binds[(int)bone];

    private static (Bone First, Bone Last) BonesOf(BodyZone zone) => zone switch
    {
        BodyZone.Head => (Bone.Head, Bone.Head), BodyZone.Torso => (Bone.Hips, Bone.Chest), BodyZone.LeftArm => (Bone.LeftArm, Bone.LeftHand),
        BodyZone.RightArm => (Bone.RightArm, Bone.RightHand), BodyZone.LeftLeg => (Bone.LeftUpLeg, Bone.LeftFoot), _ => (Bone.RightUpLeg, Bone.RightFoot),
    };

    // The pixel that the last blow touched on that part, and the way it went through there
    private (int Spot, Vector3 Way) Find(BodyZone zone)
    {
        var hit = Fighter.Blow;
        Vector3 from = -(hit?.Path ?? hit?.Direction ?? -Fighter.Facing);
        var (first, last) = BonesOf(zone);
        Vector3? touched = hit?.At is { } at && at.DistanceTo(Now(first) * (_binds[(int)first].AffineInverse().Origin)) < 1.2f ? at : null;
        var any = (Bone)Dice.Next((int)first, (int)last + 1);
        float least = float.MaxValue, hair = float.MaxValue;
        int spot = -1;
        Transform3D back = default;
        for (var bone = first; bone <= last; bone++)
        {
            var here = Now(bone).AffineInverse();
            Vector3 side = (here.Basis * from).Normalized(), point;
            if (touched is { } where) point = here * where + side * 0.04f * Map.Metre;
            else if (bone != any) continue;
            else
            {
                Vector3 joint = _binds[(int)bone].AffineInverse().Origin;
                point = joint + side * 0.15f * Map.Metre + Vector3.Up * (Dice.NextSingle() * 0.16f - 0.08f) * Map.Metre;
                if (bone == Bone.Head) point.Y += 0.1f * Map.Metre;
            }
            float shy = 0.06f * Map.Metre * Map.Metre;
            foreach (int n in Map.Used)
            {
                if (Map.Near[n] != (int)bone || Map.Zone[n] != (int)zone) continue;
                float far = Map.At[n].DistanceSquaredTo(point) + (Map.Normal[n].Dot(side) < 0.25f ? shy : 0f);
                if (Map.Hair[n]) hair = Mathf.Min(hair, far);
                else if (far < least) (least, spot, back) = (far, n, here);
            }
        }
        if (spot < 0 || Mathf.Sqrt(least) - Mathf.Sqrt(hair) > 0.1f * Map.Metre) return (-1, default);      // only hair there
        Vector3 up = Map.Normal[spot], way = hit?.Along is { } along ? back.Basis * along : up.Cross(Vector3.Up).Rotated(up, Dice.NextSingle() * Mathf.Tau);
        way -= up * way.Dot(up);
        return (spot, way.LengthSquared() > 1e-6f ? way.Normalized() : up.Cross(Mathf.Abs(up.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized());
    }

    // Presses a cell of body_marks.png on to the body, this many metres long and high. It goes by how far each pixel is on the body itself, so it runs on over seams
    private void Stamp(int what, int cell, int spot, Vector3 way, float wide, float high, float much)
    {
        _stamps ??= Stamps();
        Vector3 at = Map.At[spot], up = Map.Normal[spot], across = up.Cross(way);
        float size = Map.Metre * (Map.Zone[spot] == 0 ? OnHead : 1f);
        (wide, high) = (wide * size, high * size);
        float reach = Mathf.Max(wide, high) * 0.5f, reach2 = reach * reach * 1.1f;
        int left = cell % 4 * Cell, top = cell / 4 * Cell;
        Span<float> eyes = stackalloc float[2];
        foreach (int n in Map.Used)
        {
            Vector3 d = Map.At[n] - at;
            if ((Map.Hair[n] && what != Blood) || d.LengthSquared() > reach2 || Map.Normal[n].Dot(up) < -0.1f) continue;
            float x = d.Dot(way) / wide + 0.5f, y = d.Dot(across) / high + 0.5f;
            if (x < 0f || y < 0f || x >= 1f || y >= 1f) continue;
            float press = _stamps[(top + (int)(y * Cell)) * Cell * 4 + left + (int)(x * Cell)] * much;
            // The mark goes behind an eye, which swells for it
            if (what == Blows && Map.Eye[n] is > 0 and var eye) eyes[eye - 1] = Mathf.Max(eyes[eye - 1], press / 255f);
            int i = n * 4 + what;
            if (what == Cuts && (cell == Tear || !Map.Bare[n]))
            {
                // Cloth has a hole first, and the wound is in it
                if (cell == Tear ? !Map.Bare[n] && press > 60f : press > 30f) Painted[i] = Math.Max(Painted[i], cell == Tear ? press > 200f ? Open : Frayed : press > 110f ? (byte)Mathf.Min(255f, 130f + press * 0.5f) : (byte)140);
                continue;
            }
            Painted[i] = (byte)Mathf.Min(255f, what == Blood ? Mathf.Max(Painted[i], press) : Painted[i] + press);
        }
        if (eyes[0] + eyes[1] <= 0f) return;
        (_eyes[0], _eyes[1]) = (Mathf.Min(1f, _eyes[0] + eyes[0] * 1.5f), Mathf.Min(1f, _eyes[1] + eyes[1] * 1.5f));
        Show();
    }

    private static byte[] Stamps()
    {
        var image = BodyLook.Marks.GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps();
        image.Convert(Image.Format.R8);
        return image.GetData();
    }

    // Down the body whichever way up it is, slower the less it bleeds. Cloth drinks it: the patch grows around the wound
    private void Trickle(Run run)
    {
        int bleed = Fighter.Wounds.Bleed(run.Zone);
        if (bleed == 0 || run.Ran >= LongestRun) return;
        float step = (bleed == 2 ? 0.09f : 0.03f) * Tick;
        run.Ran += step;
        var turn = Now((Bone)Map.Near[run.At]).Basis;
        Vector3 down = (turn.Inverse() * Vector3.Down).Normalized(), on = Map.At[run.At] + down * step * 1.6f * Map.Metre;
        if (!Map.Bare[run.At]) { run.Spread += step * 0.5f; Stamp(Blood, Soak, run.From, Map.Normal[run.From].Cross(Vector3.Up).Normalized() is { } way && way.LengthSquared() > 0.5f ? way : Vector3.Right, 0.12f + run.Spread, 0.1f + run.Spread, 0.9f); }
        float least = float.MaxValue, thick = 0.006f * Map.Metre;
        int next = run.At;
        foreach (int n in Map.Used)
        {
            float far = Map.At[n].DistanceSquaredTo(on);
            if (far < least) (least, next) = (far, n);
            if (far < thick * thick) Painted[n * 4 + Blood] = 255;
        }
        Painted[next * 4 + Blood] = 255;
        run.At = next;
        _changed = true;
    }

    // --- as time goes by

    public override void _Process(double delta)
    {
        if ((_dress -= (float)delta) <= 0f)
        {
            _dress = 0.25f;
            if (_look.Dress()) { Measure(); _peakBends = -1f; Changed(); }
        }
        if ((_next -= (float)delta) > 0f) return;
        _next += Tick;
        if (_next < 0f) _next = Tick;
        if (!Enabled || !Wounds.Enabled) { if (Painted != null && Array.Exists(_marked, m => m)) Heal(-1); }
        else
        {
            bool moved = false;
            for (int i = 0; i < Wounds.Count; i++)
            {
                float lost = 1f - Fighter.Wounds.Health((BodyZone)i), fade = _marked[i] ? Mathf.Clamp(lost / _peak[i], 0f, 1f) : 1f;
                float fresh = Mathf.MoveToward(_fresh[i], Fighter.Wounds.Bleed((BodyZone)i) > 0 ? 1f : 0f, _fresh[i] > 0f && Fighter.Wounds.Bleed((BodyZone)i) == 0 ? Tick * 0.1f : 1f);
                if (_marked[i] && lost <= 0f) { Heal(i); fade = 1f; }
                moved |= Mathf.Abs(fade - _fade[i]) > 0.004f || fresh != _fresh[i];
                (_fade[i], _fresh[i]) = (fade, fresh);
            }
            if (moved) Show();
            foreach (var run in _runs) Trickle(run);
            _runs.RemoveAll(r => r.Ran >= LongestRun || Fighter.Wounds.Bleed(r.Zone) == 0);
        }
        Dirty();
        Wash();
        if (!_changed || Painted == null) return;
        _changed = false;
        _image.SetData(Size, Size, false, Image.Format.Rgba8, Painted);
        _texture.Update(_image);
    }

    private void Show()
    {
        _look.Set("fade0", new(_fade[0], _fade[1], _fade[2], _fade[3]));
        _look.Set("fade1", new(_fade[4], _fade[5], 1f, 1f));
        _look.Set("swell", new(Squint.Left, Squint.Right, 0f, 0f));
        _look.Set("fresh0", new(_fresh[0], _fresh[1], _fresh[2], _fresh[3]));
        _look.Set("fresh1", new(_fresh[4], _fresh[5], 0f, 0f));
    }

    // Nothing left to see of that part's wounds, or of any. The mud stays
    private void Heal(int zone)
    {
        foreach (int n in Map.Used)
            if (zone < 0 || Map.Zone[n] == zone) (Painted[n * 4 + Blows], Painted[n * 4 + Cuts], Painted[n * 4 + Blood]) = (0, zone < 0 ? (byte)0 : Scarred(n), 0);
        if (zone <= 0) { Array.Clear(_eyes); Show(); }
        if (zone < 0) { Array.Clear(_marked); _runs.Clear(); } else { _marked[zone] = false; _runs.RemoveAll(r => r.Zone == (BodyZone)zone); }
        _changed = true;
    }

    // Other clothes: the same body under them, so what was on it goes on those
    private void Changed()
    {
        if (Painted == null) { Show(); return; }
        var (old, was) = (Painted, Map);
        Painted = null;
        if (!Ready()) return;
        if (was != Map) foreach (int n in Map.Used) if (Map.Zone[n] == was.Zone[n]) { Array.Copy(old, n * 4, Painted, n * 4, 4); if (!Map.Bare[n] || !was.Bare[n]) Painted[n * 4 + Cuts] = 0; }
        if (was == Map) Painted = old;
        _changed = true;
        Show();
    }

    // --- mud and water

    private PhysicsRayQueryParameters3D _ray;

    // Bare earth sticks to whatever touches it, more to the wet, and other floors leave some dust on who rolls, crawls or falls there: the soles of someone who stands, the whole side of someone who lies there
    private void Dirty()
    {
        if (!Mud || Fighter.Body is not { } who || Fighter.Carried) return;
        bool low = Fighter.Height < 1.2f || Fighter.Floored > 0f || !Fighter.IsAlive || Fighter.Crawling;
        float speed = new Vector2(_was.X - who.GlobalPosition.X, _was.Z - who.GlobalPosition.Z).Length() / Tick;
        _down = low ? _down + Tick : 0f;
        _was = who.GlobalPosition;
        bool landed = low && _down < Settles;
        if (speed < 0.3f && !landed) return;
        _ray ??= new PhysicsRayQueryParameters3D { CollisionMask = 1 };
        if (who is CollisionObject3D solid) _ray.Exclude = [solid.GetRid()];
        (_ray.From, _ray.To) = (who.GlobalPosition + Vector3.Up * 0.4f, who.GlobalPosition + Vector3.Down * 0.5f);
        using var under = who.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        if (under.Count == 0) return;
        float much = Earth(under["collider"].AsGodotObject() as Node) ? 1f : low ? Dust : 0f;
        if (much > 0f) Muddy(under["position"].AsVector3().Y, much * (low ? 0.16f : 0.05f), low ? 0.1f : 0.05f + Mathf.Min(speed, 8f) * 0.025f);
    }
    private Vector3 _was;
    private float _down;      // seconds it has been low

    // Anything in the "ground" group, or whose footsteps are those of earth or grass
    public static bool Earth(Node on)
    {
        for (; on != null; on = on.GetParent())
        {
            if (on.IsInGroup("ground")) return true;
            if (on.HasMeta("surface")) return on.GetMeta("surface").AsString() is "grass" or "dirt" or "earth" or "mud";
        }
        return false;
    }

    // Everything of the body within so many metres of a floor at this height
    public void Muddy(float floor, float much, float reach)
    {
        if (!Mud || !Ready()) return;
        _stamps ??= Stamps();
        much *= 0.5f + 0.5f * Fighter.Wet;
        int cell = Clod / 4 * Cell * Cell * 4 + Clod % 4 * Cell;
        Span<Vector4> up = stackalloc Vector4[BodyChart.Names.Length];      // the height of a point on each bone in the world
        for (int b = 0; b < up.Length; b++) { var now = Now((Bone)b); up[b] = new(now.Basis.X.Y, now.Basis.Y.Y, now.Basis.Z.Y, now.Origin.Y - floor); }
        foreach (int n in Map.Used)
        {
            Vector4 to = up[Map.Near[n]];
            Vector3 p = Map.At[n], face = Map.Normal[n];
            float high = to.X * p.X + to.Y * p.Y + to.Z * p.Z + to.W;
            if (high > reach || (high > 0.04f && to.X * face.X + to.Y * face.Y + to.Z * face.Z > 0.35f * Map.Metre)) continue;
            float clings = _stamps[cell + n / Size % Cell * Cell * 4 + n % Cell] / 255f - Mathf.Max(0f, high) / reach * 0.6f;
            if (clings <= 0f) continue;
            Painted[n * 4 + Dirt] = (byte)Mathf.Min(235f, Painted[n * 4 + Dirt] + clings * much * 255f);
            _muddy = _changed = true;
        }
    }

    // In water, blood and mud come off as far up as it goes
    private void Wash()
    {
        float wet = Mathf.Min(1f, Fighter.Wet);
        if (wet > 0f || _water) _look.Set("water", new(wet, Fighter.WetTo, 0f, 0f));
        _water = wet > 0f;
        if (wet < 0.98f || Painted == null || !(_muddy || _bloody)) return;
        int left = 0;
        foreach (int n in Map.Used)
        {
            int dirt = Painted[n * 4 + Dirt], blood = Painted[n * 4 + Blood];
            if (dirt + blood == 0) continue;
            if (Map.At[n].Y > Fighter.WetTo * Map.Metre) { left++; continue; }
            (Painted[n * 4 + Dirt], Painted[n * 4 + Blood]) = ((byte)(dirt * 7 / 8), (byte)(blood * 7 / 8));
            left++;
        }
        if (left == 0) (_muddy, _bloody) = (false, false);
        _changed = true;
    }

    // --- folds

    private readonly float[] _bends = new float[20];
    private float _peakBends = -1f;

    // How far each joint is bent, 0 to 1, once everything that poses the body has had its say
    private void Fold()
    {
        if (!Folds) { if (_peakBends != 0f) Bend(0f); return; }
        if (GetViewport()?.GetCamera3D() is not { } eye || !Skeleton.IsVisibleInTree()) return;
        Vector3 to = Skeleton.GlobalPosition - eye.GlobalPosition;
        if (to.LengthSquared() > FoldsSeen * FoldsSeen) { if (_peakBends != 0f) Bend(0f); return; }
        if (to.Dot(-eye.GlobalBasis.Z) < -2f) return;

        Transform3D hips = Skeleton.GetBoneGlobalPose(_bones[(int)Bone.Hips]), chest = Skeleton.GetBoneGlobalPose(_bones[(int)Bone.Chest]);
        Basis trunk = (hips.Basis * _binds[(int)Bone.Hips].Basis).Orthonormalized(), top = (chest.Basis * _binds[(int)Bone.Chest].Basis).Orthonormalized();
        Basis fromHips = trunk.Transposed(), fromChest = top.Transposed();
        Vector3 At(int bone) => Skeleton.GetBoneGlobalPose(_bones[bone]).Origin;
        static float Of(float angle, float from, float to) => Mathf.Clamp((Mathf.RadToDeg(angle) - from) / (to - from), 0f, 1f);
        for (int i = 0; i < 2; i++)
        {
            int arm = (int)(i == 0 ? Bone.LeftArm : Bone.RightArm), leg = (int)(i == 0 ? Bone.LeftUpLeg : Bone.RightUpLeg);
            Vector3 a = At(arm), b = At(arm + 1), c = At(arm + 2), p = At(leg), q = At(leg + 1), r = At(leg + 2);
            _bends[i * 2] = _bends[i * 2 + 1] = Of((b - a).AngleTo(c - b), 10f, 110f);
            _bends[4 + i * 2] = _bends[5 + i * 2] = Of((q - p).AngleTo(r - q), 8f, 105f);
            Vector3 thigh = fromHips * (q - p), upper = fromChest * (b - a);
            float swing = Mathf.Atan2(thigh.Z, -thigh.Y);
            (_bends[8 + i * 2], _bends[9 + i * 2]) = (Of(swing, 8f, 85f), Of(-swing, 2f, 35f));
            _bends[12 + i * 2] = _bends[13 + i * 2] = Of(upper.AngleTo(Vector3.Down), 35f, 120f);
        }
        _bends[16] = _bends[17] = Of((fromHips * top).GetRotationQuaternion().GetAngle(), 14f, 70f);
        _peakBends = 1f;
        for (int v = 0; v < 5; v++) _look.Set(Bends[v], new(_bends[v * 4], _bends[v * 4 + 1], _bends[v * 4 + 2], _bends[v * 4 + 3]));
    }
    private static readonly StringName[] Bends = ["bend0", "bend1", "bend2", "bend3", "bend4"];

    private void Bend(float all)
    {
        _peakBends = all;
        foreach (var bend in Bends) _look.Set(bend, Vector4.One * all);
    }
}
