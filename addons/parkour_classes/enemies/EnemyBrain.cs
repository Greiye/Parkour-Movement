using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

// Decides what an enemy with a class does, and does it with that class's own buttons. Its body calls Tick every physics frame, before
// ClassController.Tick, and then goes the way of Wish and turns to Face.
public sealed partial class EnemyBrain
{
    public Vector3 Wish { get; private set; }           // which way to walk, along the ground. Its length is the share of full speed
    public bool Run { get; private set; }
    public Vector3 Face { get; private set; }
    public bool Hop { get; private set; }               // over what is in the way, this frame
    public string Doing { get; private set; } = "";     // in a word or two, for the screen
    public Combatant Foe { get; private set; }
    public bool Fighting => Foe != null && _unseen <= 0.5f;
    public bool HasTurn { get; internal set; }          // one of those who may attack now. The squad hands these out
    public Combatant Self => _host.Self;

    private readonly ClassController _host;
    private readonly EnemySquad _squad;
    private readonly EnemyPlaybook _book;
    private readonly PadScript _hands;
    private readonly Behavior _tree;
    private readonly Dictionary<EnemyMove, float> _used = new();
    private readonly float _side;                       // which way round it prefers to circle

    private Vector3 _home, _facing, _lastSeen, _way;
    private EnemyMove _next;
    private float _clock, _look, _unseen, _rest, _tryFor, _circle, _stuck, _search, _steer, _react = -1f, _guard, _calm;
    private int _turn = 1, _blows;
    private bool _blowSeen, _stepping;
    private Vector3 _was;

    private const float StepAhead = 0.12f;      // seconds
    private const float Fetch = 5f;             // metres it goes for a prop

    private EnemyTuning Tuning => _squad.Tuning;
    private Vector3 Here => Self.Body.GlobalPosition;

    public EnemyBrain(ClassController host, EnemySquad squad, Vector3 home, Vector3 facing)
    {
        (_host, _squad, _home, _facing) = (host, squad, home, facing);
        _book = EnemyPlaybook.For(host.Kit.Definition.Name);
        _hands = new PadScript(host.Pad, () => host.CanAct);
        _look = GD.Randf() * 0.1f;      // so they don't all look round on the same frame
        _side = GD.Randf() < 0.5f ? -1f : 1f;
        Face = facing;
        Self.Struck += (hit, _, _) => { if (hit.Source is { } source && source.Team != Self.Team && Self.IsAlive) Notice(source); };
        _tree = Behavior.Select(
            Behavior.When(() => !Able, Behavior.Do(_ => { Doing = Self.IsAlive ? "reeling" : ""; _hands.Stop(); })),
            Behavior.When(() => Fighting && Lame, Behavior.Do(FightLow)),
            Behavior.When(() => _guard > 0f, Behavior.Do(Defend)),
            Behavior.When(() => _hands.Playing, Behavior.Do(Attack)),
            Behavior.When(() => Fighting && HasTurn && Tuning.Attack && _rest <= 0f, Behavior.Do(Approach)),
            Behavior.When(() => Fighting, Behavior.Do(Circle)),
            Behavior.When(() => Foe != null, Behavior.Do(Search)),
            Behavior.Do(GoHome));
    }

    // Down on the floor or with no arm to hit with, unless it can still shoot
    private bool Lame => Self.LimpArms == 2 || (Self.Crawling && !_book.KeepsAway);

    private bool Able => Self.IsAlive && Self.Stunned <= 0f && Self.HeldBy == null && !Self.Carried && Self.Yielded <= 0f && Self.Floored <= 0f;

    public void Tick(float dt)
    {
        (Wish, Run, Hop) = (Vector3.Zero, false, false);
        _clock += dt;
        _rest -= dt;
        if ((_look -= dt) <= 0f) { _look = 0.1f; Perceive(0.1f); }
        if (Foe != null) Watch(dt);
        _tree.Tick(dt);
        if (_host.Sword.Drawn) Fence(dt);
        _hands.Tick(dt);
        if (Wish != Vector3.Zero) Go(dt); else _stuck = 0f;
        _was = Here;
    }

    // Whoever it hears of from now on, wherever they are
    public void Notice(Combatant foe)
    {
        if (Foe == foe) { (_unseen, _lastSeen) = (0f, foe.Body.GlobalPosition); return; }
        bool first = Foe == null;
        (Foe, _unseen, _lastSeen, _next) = (foe, 0f, foe.Body.GlobalPosition, null);
        _host.Engage(foe);
        if (!first) return;
        _rest = Tuning.Reaction + Tuning.Rest * 0.5f;
        _squad.Alert(this, foe);
    }

    // Somewhere to look into, such as a noise
    public void HeadFor(Vector3 place)
    {
        Vector3 to = Flat(place - Here);
        if (!Able || to.Length() < 0.8f) return;
        (Doing, Face, Wish) = ("looking into a noise", to, Steer(to.Normalized()) * 0.8f);
    }

    private void Forget()
    {
        (Foe, _next, HasTurn, _guard) = (null, null, false, 0f);
        _hands.Stop();
        _host.StandDown();
    }

    private void Perceive(float dt)
    {
        if (!Self.IsAlive) { if (Foe != null) Forget(); return; }
        if (Foe != null && (!GodotObject.IsInstanceValid(Foe) || Foe.IsQueuedForDeletion() || !Foe.IsAlive)) Forget();
        if (Foe != null && _home.DistanceTo(Foe.Body.GlobalPosition) > EnemyTuning.Leash && Far(Foe) > _book.Stand + EnemyTuning.Nearby) { Forget(); return; }     // never in the middle of trading blows
        if (Foe != null)
        {
            if (Sees(Foe, true)) { (_unseen, _lastSeen, _search) = (0f, Foe.Body.GlobalPosition, 0f); _host.Engage(Foe); }
            else _unseen += dt;
            // Someone else, much nearer
            foreach (var other in _host.Foes(EnemyTuning.Nearby)) if (other != Foe && Far(other) < Far(Foe) - 3f && Sees(other, true)) { Notice(other); break; }
            return;
        }
        Combatant best = null;
        foreach (var foe in _host.Foes(Tuning.Sight))
            if (_home.DistanceTo(foe.Body.GlobalPosition) < EnemyTuning.Leash && (best == null || Far(foe) < Far(best)) && Sees(foe, false)) best = foe;
        // The further off, the longer before it is sure
        _calm = best == null ? 0f : _calm + dt;
        if (best != null && _calm > Tuning.Reaction * (0.5f + Far(best) / 8f)) { _calm = 0f; Notice(best); }
    }

    private bool Sees(Combatant foe, bool alert)
    {
        float far = Far(foe);
        if (far > (foe.Hidden ? EnemyTuning.HiddenSight : Tuning.Sight * (alert ? 1.3f : 1f))) return false;
        bool ahead = Self.Facing.AngleTo(Flat(foe.Body.GlobalPosition - Here)) < Mathf.DegToRad(EnemyTuning.Cone);
        return (alert || ahead || far < EnemyTuning.Nearby) && _host.Striker.CanSee(foe);
    }

    private float Far(Combatant foe) => Here.DistanceTo(foe.Body.GlobalPosition);
    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };
    private Vector3 ToFoe => Flat(Foe.Body.GlobalPosition - Here);

    // One roll of the dice for each blow it sees coming, some time after it starts. Several in a row and it covers up.
    private void Watch(float dt)
    {
        bool coming = Foe.BlowIn > 0f && ToFoe.Length() < 3.4f && Foe.Facing.Dot(-ToFoe.Normalized()) > 0.5f;
        if (coming && !_blowSeen) { _blows++; if (_react < 0f) _react = Tuning.Reaction; }
        _blowSeen = coming;
        if ((_calm += dt) > 2f) (_calm, _blows) = (0f, 0);
        if (_react < 0f || (_react -= dt) > 0f) return;
        _react = -1f;
        if (_stepping) { _stepping = false; if (Able && coming && _host.CanDodge) Step(); return; }
        if (!Able || Lame || _guard > 0f || GD.Randf() > Tuning.BlockChance * (_blows >= 3 ? 1.6f : 1f)) return;
        bool dodge = Tuning.Dodge && _book.Dodge != null && _host.CanDodge && (!Tuning.Block || _book.Guard == null || GD.Randf() < 0.35f);
        // Only just before it lands: any sooner and the step is over by then
        if (dodge && Foe.BlowIn > StepAhead) (_stepping, _react) = (true, Foe.BlowIn - StepAhead);
        else if (dodge) Step();
        else if (Tuning.Block && _book.Guard != null && _host.CanAct) { _hands.Play(_book.Guard); _guard = _book.Guard.Contains('*') ? 0.7f : 0.2f; }
    }

    private void Step()
    {
        _hands.Play(_book.Dodge);
        _guard = 0.15f;
        _turn = -_turn;
    }

    private void Defend(float dt)
    {
        _guard -= dt;
        Doing = _hands.Playing && _host.Pad.IsHeld(PadSlot.LT) || Self.Guarding ? "blocking" : "dodging";
        Face = ToFoe;
        if (Doing == "dodging") Wish = (_book.KeepsAway ? -ToFoe.Normalized() : ToFoe.Normalized().Rotated(Vector3.Up, Mathf.DegToRad(100f) * _turn)) * 0.9f;
        if (_host.Kit.Counter is { } answer) { _hands.Play(answer.ToString()); _guard = 0f; }
        else if (_guard <= 0f) { _hands.Stop(); _rest = Mathf.Min(_rest, 0.1f); }     // and hits back
    }

    // No class moves are left, but there are still ankles to grab. Everyone who crawls may try, whoever's turn it is
    private void FightLow(float dt)
    {
        _hands.Stop();
        (_next, _guard) = (null, 0f);
        Doing = Self.Crawling ? "crawling" : "closing in";
        Face = ToFoe;
        if (_host.Striker.IsBusy) return;
        if (ToFoe.Length() > LowBlow.Close) { if (Tuning.Chase || Here.DistanceTo(_home) < 3f) Wish = ToFoe.Normalized(); return; }
        if (!Tuning.Attack || _rest > 0f || Self.Facing.AngleTo(ToFoe) > 0.5f) return;
        _host.Striker.Begin(LowBlow.For(Self));
        _rest = Tuning.Rest;
    }

    private void Attack(float dt)
    {
        Doing = "attacking";
        if (Foe == null) { _hands.Stop(); return; }
        Face = ToFoe;
        // Keeps up with someone backing off, and closes the last of the gap
        if (_next != null && !_book.KeepsAway && ToFoe.Length() > Mathf.Max(1f, _next.To * 0.75f)) Wish = ToFoe.Normalized();
        if (_hands.Playing) return;
    }

    private void Approach(float dt)
    {
        float far = ToFoe.Length();
        if (_next == null || (_tryFor -= dt) <= 0f) (_next, _tryFor) = (Pick(far), 3f);
        if (_next == null) { Circle(dt); return; }
        if (_next.Prop && FetchProp(far)) return;
        Face = ToFoe;
        if (far > _next.To * 0.92f)
        {
            if (!Tuning.Chase && Here.DistanceTo(_home) > 3f) { Circle(dt); return; }
            Doing = "closing in";
            Wish = ToFoe.Normalized();
            Run = far > _next.To + 2f;
            return;
        }
        if (far < _next.From) { Doing = "backing off"; Wish = -ToFoe.Normalized() * 0.8f; return; }
        Doing = "lining up";
        if (!_host.CanAct || (Self.Facing.AngleTo(ToFoe) > 0.3f && !_next.Prop)) return;
        if (_book.KeepsAway && _next.To > 3f && !_host.Striker.CanSee(Foe)) { Wish = Sideways(); return; }
        _used[_next] = _clock;
        _hands.Play(_next.Buttons);
        _tryFor = 0f;               // something else next time
        _rest = Tuning.Rest;       // runs while it attacks, so a long string is followed by a short rest
    }

    // True while on the way there. With the foe within arm's reach there is no time for it
    private bool FetchProp(float far)
    {
        if (far < 1.5f || _host.Props.Nearest(Fetch) is not { } prop) { (_next, _tryFor) = (null, 0f); Face = ToFoe; return true; }
        if (_host.Props.Near != null) return false;
        (Doing, Face, Run) = ("fetching something", Flat(prop.GlobalPosition - Here), true);
        Wish = Face.Normalized();
        return true;
    }

    // Any it can do from about here is likelier than one it would have to walk for
    private EnemyMove Pick(float far)
    {
        var able = _book.Moves.Where(m => !_used.TryGetValue(m, out float when) || _clock - when > m.Every).Where(m => !m.Prop || _host.Props is { Held: null } hands && hands.Nearest(Fetch) != null).ToList();
        float Weigh(EnemyMove m) => m.Weight * (far >= m.From && far <= m.To ? 3f : _book.KeepsAway && m.To < 3.6f ? 0f : 1f);
        float roll = GD.Randf() * able.Sum(Weigh);
        foreach (var move in able) if ((roll -= Weigh(move)) <= 0f && Weigh(move) > 0f) return move;
        return null;
    }

    // Between attacks, and while others have their turn: round the foe, at arm's length and a bit
    private void Circle(float dt)
    {
        Doing = _book.KeepsAway ? "keeping away" : "circling";
        Face = ToFoe;
        float far = ToFoe.Length(), stand = _book.Stand + (HasTurn || _book.KeepsAway ? 0f : 1.6f);
        if ((_circle -= dt) <= 0f) { _circle = (float)GD.RandRange(1.2, 3.0); if (GD.Randf() < 0.4f) _turn = -_turn; }
        if (far > stand + 0.8f)
        {
            if (!Tuning.Chase && Here.DistanceTo(_home) > 1f) return;
            if (!Tuning.Chase) { Doing = "waiting"; return; }
            Wish = ToFoe.Normalized();
            Run = far > stand + 3f;
        }
        else if (far < stand - 0.6f) Wish = (-ToFoe.Normalized() + Sideways() * 0.5f).Normalized() * (_book.KeepsAway && far < 3f ? 1f : 0.75f);
        else Wish = Sideways() * 0.55f;
    }

    private Vector3 Sideways() => ToFoe.Normalized().Rotated(Vector3.Up, Mathf.Pi * 0.5f) * _side * _turn;

    // To where they were last seen, then a look round
    private void Search(float dt)
    {
        Doing = "searching";
        _hands.Stop();
        HasTurn = false;
        Vector3 to = Flat(_lastSeen - Here);
        if (Tuning.Chase && to.Length() > 0.8f && _search == 0f && _unseen < EnemyTuning.Forget * 2f) { Wish = to.Normalized(); Run = to.Length() > 3f; Face = to; return; }
        _search += dt;
        Face = Self.Facing.Rotated(Vector3.Up, Mathf.Sin(_search * 2.2f) * 1.2f);
        if (_search > EnemyTuning.Forget) { _search = 0f; Forget(); }
    }

    private void GoHome(float dt)
    {
        Vector3 to = Flat(_home - Here);
        if (to.Length() < 0.6f) { Doing = "waiting"; Face = _facing; return; }
        Doing = "going back";
        Wish = to.Normalized() * 0.7f;
        Face = to;
    }

    // Round walls and one another, never off an edge, and over what is low enough
    private void Go(float dt)
    {
        float share = Wish.Length();
        if ((_steer -= dt) <= 0f || _way == Vector3.Zero) { _steer = 0.1f; _way = Steer(Wish / share); }
        // Fresh wishes count between looks, unless something was in the way
        Wish = _way * share;
        if (Here.DistanceTo(_was) < 0.4f * dt && Self.Body.IsOnFloor() && !_host.Striker.IsBusy) _stuck += dt; else _stuck = Mathf.Max(0f, _stuck - dt * 2f);
        if (_stuck > 0.35f) { _stuck = -0.4f; Hop = !Self.Crawling; _turn = -_turn; }
    }

    private Vector3 Steer(Vector3 wish)
    {
        Vector3 apart = Vector3.Zero;
        foreach (var mate in _squad.Brains)
            if (mate != this && mate.Self.IsAlive && Flat(Here - mate.Here) is var gap && gap.Length() is > 0.01f and < 1.5f) apart += gap.Normalized() * (1.5f - gap.Length());
        wish = Flat(wish + apart * 1.2f).Normalized();
        foreach (float turn in new[] { 0f, 35f * _turn, -35f * _turn, 75f * _turn, -75f * _turn, 115f * _turn, -115f * _turn })
        {
            Vector3 way = wish.Rotated(Vector3.Up, Mathf.DegToRad(turn));
            if (Clear(way)) return way;
        }
        return Vector3.Zero;
    }

    private bool Clear(Vector3 way)
    {
        Vector3 feet = Here;
        float chest = Self.Crawling ? 0.4f : 1.25f;
        // At the chest: what is lower can be hopped over
        if (Area.Ray(Self, feet + Vector3.Up * chest, feet + Vector3.Up * chest + way * 1.3f, out _, out _, out _)) return false;
        bool drop = !Area.Ray(Self, feet + way * 0.9f + Vector3.Up * 1.25f, feet + way * 0.9f + Vector3.Down * 1.6f, out _, out _, out _);
        return !drop || (Foe != null && Foe.Body.GlobalPosition.Y < feet.Y - 1.6f);
    }
}

// Those who fight together: they tell each other who is there, and take turns.
public sealed class EnemySquad(EnemyTuning tuning)
{
    public EnemyTuning Tuning { get; } = tuning;
    public List<EnemyBrain> Brains { get; } = new();

    private const float Call = 9f, Holding = 1.5f, Longest = 5f;    // metres heard, metres nearer that someone else must be, seconds one keeps the turn
    private float _wait;
    private readonly Dictionary<EnemyBrain, float> _since = new();

    public void Alert(EnemyBrain from, Combatant foe)
    {
        foreach (var mate in Brains) if (mate != from && mate.Foe == null && mate.Self.IsAlive && mate.Self.GlobalPosition.DistanceTo(from.Self.GlobalPosition) < Call) mate.Notice(foe);
    }

    // The nearest few may attack, whoever has a turn keeps it a while, the rest wait round about
    public void Tick(float dt)
    {
        foreach (var brain in Brains) _since[brain] = brain.HasTurn ? _since.GetValueOrDefault(brain) + dt : 0f;
        if ((_wait -= dt) > 0f) return;
        _wait = 0.25f;
        foreach (var group in Brains.Where(b => b.Self.IsAlive && b.Fighting).GroupBy(b => b.Foe))
        {
            float Score(EnemyBrain b) => b.Self.GlobalPosition.DistanceTo(group.Key.GlobalPosition) + (b.HasTurn ? _since[b] > Longest ? 4f : -Holding : 0f) + (b.Self.Stunned > 0f ? 3f : 0f);
            int at = 0;
            foreach (var brain in group.OrderBy(Score).ToList()) brain.HasTurn = !Tuning.TakeTurns || at++ < Tuning.AttackAtOnce;
        }
    }
}
