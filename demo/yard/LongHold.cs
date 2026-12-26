using Godot;
using ParkourClasses;

// Pure depth math. The depth dial previews the dungeon: the deeper you dial, the less stamina
// you are allowed to have. CapFraction(depth) = 1 - 0.12*depth, floored at 0.4, so depth 5
// leaves you two fifths of a tank. A hang lasts 10 s at normal Endurance on the surface,
// scaled by HoldTime and by the cap.
public static class DepthRules
{
    public const int MaxDepth = 5;

    public static float CapFraction(int depth) => Mathf.Max(0.4f, 1f - 0.12f * Mathf.Clamp(depth, 0, MaxDepth));

    public static float HoldSeconds(CharacterStats stats, int depth)
        => 10f * stats.HoldTime * CapFraction(depth);
}

// The Long Hold, the Endurance station: a hang bar and a depth dial. Dialing depth caps the
// motor's stamina ceiling while you are in the yard; hanging drains stamina at the rate the
// prediction implies, so your breathing tells you how it is going. The sign keeps the ruler:
// predicted, last, and best. The hang is scripted (feet stay planted); what is measured is
// Endurance, not grip.
public partial class LongHold : Node3D
{
    private DemoPlayer _player;
    private Label3D _sign;
    private int _depth;
    private bool _hanging;
    private float _elapsed, _predicted, _last = -1f, _best = -1f;
    private bool _lastFull;

    public int Depth => _depth;
    public bool Hanging => _hanging;
    public Vector3 BarGlobal => ToGlobal(new Vector3(-1.2f, 0f, 0f));
    public Vector3 DialGlobal => ToGlobal(new Vector3(2.4f, 0f, 0f));

    private CharacterStats Stats => _player?.Classes?.Self?.Stats;

    public void Build(DemoPlayer player)
    {
        _player = player;
        YardSign.Sign(this, new Vector3(0f, 3.6f, 0f),
            "The Long Hold — Endurance\nAttack at the bar hangs, attack at the dial turns depth, aim+attack resets depth",
            40, YardSign.Paint);

        // Hang bar: two posts and a brass bar at 2.4 m.
        YardSign.Post(this, new Vector3(-2.4f, 0f, 0f), 2.5f);
        YardSign.Post(this, new Vector3(0f, 0f, 0f), 2.5f);
        YardSign.Cylinder(this, new Vector3(-1.2f, 2.4f, 0f), 0.045f, 2.6f, YardSign.Brass,
            collide: true, rotation: new Vector3(0f, 0f, Mathf.Pi / 2f));
        YardSign.StandMark(this, new Vector3(-1.2f, 0f, -1.2f));

        // Depth dial pedestal, with a stepped marker post: one notch per depth.
        YardSign.Pedestal(this, new Vector3(2.4f, 0f, 0f), 1f);
        YardSign.Cylinder(this, new Vector3(2.4f, 1.16f, 0f), 0.26f, 0.1f, YardSign.StoneDark);
        for (int d = 0; d <= DepthRules.MaxDepth; d++)
            YardSign.Box(this, new Vector3(3.3f, 0.25f + d * 0.32f, 0f), new Vector3(0.5f, 0.07f, 0.2f),
                d == 0 ? YardSign.Pass : YardSign.Stone);
        YardSign.Post(this, new Vector3(3.3f, 0f, 0f), 2.1f);
        YardSign.StandMark(this, new Vector3(2.4f, 0f, -1.6f));

        _sign = YardSign.Sign(this, new Vector3(0.4f, 2.15f, 0f), "", 42);
        Refresh();
    }

    // Turns the dial one step deeper, wrapping past the bottom back to the surface. Applies the
    // stamina cap immediately; TestYard lifts it when the player leaves.
    public void CycleDepth()
    {
        _depth = (_depth + 1) % (DepthRules.MaxDepth + 1);
        ApplyCap();
        _player?.Flash(_depth == 0 ? "Depth 0: full stamina" : $"Depth {_depth}: stamina capped at {DepthRules.CapFraction(_depth) * 100f:0}%");
        Refresh();
    }

    public void ResetDepth()
    {
        _depth = 0;
        ApplyCap();
        Refresh();
    }

    private void ApplyCap()
    {
        if (_player?.Motor != null) _player.Motor.StaminaCeiling = DepthRules.CapFraction(_depth);
    }

    // Starts or ends a hang. Ending early by hand still records the time; running out of
    // stamina or reaching the prediction ends it for you.
    public void ToggleHang()
    {
        if (_hanging) EndHang(full: false);
        else if (Stats != null)
        {
            _hanging = true;
            _elapsed = 0f;
            _predicted = DepthRules.HoldSeconds(Stats, _depth);
            _player.Flash($"Hanging: predicted {_predicted:0.0} s at depth {_depth}");
            Refresh();
        }
    }

    private void EndHang(bool full)
    {
        _hanging = false;
        _last = _elapsed;
        _lastFull = full;
        if (_elapsed > _best) _best = _elapsed;
        _player?.Flash(full ? $"Held the full {_elapsed:0.0} s" : $"Let go at {_elapsed:0.0} s");
        Refresh();
    }

    // Leaves the station as found: no hang, surface depth, full ceiling.
    public void Reset()
    {
        _hanging = false;
        ResetDepth();
    }

    public void Refresh()
    {
        if (_sign == null) return;
        var stats = Stats;
        string predicted = stats == null ? "?" : $"{DepthRules.HoldSeconds(stats, _depth):0.0} s";
        string last = _last < 0f ? "—" : $"{_last:0.0} s{(_lastFull ? " ✓" : "")}";
        string best = _best < 0f ? "—" : $"{_best:0.0} s";
        string hanging = _hanging ? $"\nHanging… {_elapsed:0.0} / {_predicted:0.0} s" : "";
        _sign.Text = $"Depth {_depth} · stamina cap {DepthRules.CapFraction(_depth) * 100f:0}%\n" +
                     $"Predicted {predicted} · last {last} · best {best}{hanging}";
    }

    // Advanced only while the player is in the yard. Drain is set so a full capped tank empties
    // right at the prediction; calling Tire every tick also holds off stamina recovery.
    public void Tick(float dt)
    {
        if (!_hanging) return;
        _elapsed += dt;
        float drain = DepthRules.CapFraction(_depth) / Mathf.Max(_predicted, 0.01f);
        _player.Motor.Tire(drain * dt);
        if (_elapsed >= _predicted) EndHang(full: true);
        else if (_player.Motor.Stamina <= 0.01f) EndHang(full: false);
        else Refresh();
    }
}
