using Godot;
using ParkourClasses;

// On a broken leg: down on the front, pulling itself along by the arms, and still after whoever is near.
public partial class CombatDummy
{
    public bool IsCrawling { get; private set; }

    private const float CrawlPace = 0.95f, Middle = 0.9f, TurnOver = 0.6f;     // m/s, metres from the feet to the middle of the body, seconds
    private CapsuleShape3D _capsule;
    private CollisionShape3D _collider;
    private float _over, _crawlRest;        // how much of it is still on its back
    private Vector3 _slip;                  // of the model from the body, fading

    protected float CrawlSpeed => CrawlPace * Wounds.Rules.CrawlSpeed;

    private bool Lies => _floored && Combatant.Floored <= 0f && Combatant.HeldPoseWeight <= 0.01f && Combatant.HeldBy == null && !Combatant.Carried;

    // Falls over once the leg goes, and crawls from there instead of getting up. In whoever's arms or in the air it waits
    protected void KeepLow(float dt)
    {
        _over = Mathf.MoveToward(_over, 0f, dt / TurnOver);
        _slip *= Mathf.Exp(-9f * dt);
        if (!Combatant.IsAlive) return;
        if (IsCrawling && (Combatant.HeldBy != null || Combatant.Carried)) { StopCrawling(); return; }
        if (!Combatant.Crawling) { if (IsCrawling) { StopCrawling(); GetUpFrom(true); } return; }
        if (IsCrawling || Combatant.HeldBy != null || Combatant.Carried) return;
        if (Lies) StartCrawling();
        else if (!_floored && IsOnFloor() && Combatant.Floored <= 0f && Combatant.HeldPoseWeight <= 0.01f)
        {
            Striker.Cancel();
            (Combatant.Floored, Combatant.FaceDown) = (1f, true);
            Combatant.Stunned = Mathf.Max(Combatant.Stunned, 1f);
        }
    }

    // Standing, a body is where its feet are. Crawling, it is where its hips are, so it moves up by half its length
    private void StartCrawling()
    {
        IsCrawling = true;
        _floored = false;
        if (!_onFront)
        {
            Rotation += Vector3.Up * Mathf.Pi;
            _over = 1f;
            Combatant.Stunned = Mathf.Max(Combatant.Stunned, TurnOver);     // busy with that
            OneShot("prone_flat", 0f, 1f, TurnOver * 0.7f, 0f);
        }
        Shift(Combatant.Facing * Middle);
        (_capsule.Height, _collider.Position) = (0.7f * Size, Vector3.Up * 0.35f * Size);
    }

    private void StopCrawling()
    {
        IsCrawling = false;
        _over = 0f;
        (_capsule.Height, _collider.Position) = (1.8f * Size, Vector3.Up * 0.9f * Size);
        if (Combatant.HeldBy == null && !Combatant.Carried) Shift(-Combatant.Facing * Middle);
    }

    // As far as there is room for. The model makes up the rest, so that it stays put
    private void Shift(Vector3 by)
    {
        Vector3 from = GlobalPosition;
        MoveAndCollide(by);
        _slip += by - (GlobalPosition - from);
    }

    private void GetUpFrom(bool front)
    {
        (_floored, _onFront) = (false, front);
        if (front) OneShot("fall_front", 3.85f, 1.2f, 1.2f); else OneShot("get_up", 0.2f, 1.54f, 1.1f);
    }

    private void CrawlClip(float speed) { if (speed > 0.1f) Play("crawl", Mathf.Max(speed, 0.5f), 0.35f); else Play("prone_aim", 1f, 0.35f); }

    // The simple dummies: after whoever is near, and at their ankles
    private Vector3 CrawlAbout(float dt)
    {
        if (Mode == DummyMode.Roam) return Roam(dt);
        if (Mode is DummyMode.Idle or DummyMode.Guard || Striker.IsBusy || Watch(dt) is not { } foe) return Vector3.Zero;
        _crawlRest -= dt;
        Vector3 to = (foe.GlobalPosition - GlobalPosition) with { Y = 0f };
        if (to.Length() > LowBlow.Close) return Combatant.Facing * CrawlSpeed;
        if (_crawlRest <= 0f && Combatant.Facing.AngleTo(to) < 0.5f) { _crawlRest = AttackEvery; Striker.Begin(LowBlow.For(Combatant)); }
        return Vector3.Zero;
    }
}
