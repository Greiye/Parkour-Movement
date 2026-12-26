using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

// Decides what an enemy or an ally with a class does, and does it with that class's own buttons. Its body calls Tick every physics frame, before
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
    public string Kind => _host.Kit.Definition.Name;
    public EnemyType Type { get; init; }                // null for one who is only its class
    private readonly Repeats _repeats = new();
    private bool _again, _fleeing;
    public string Said => Mind?.Said(this) ?? "";       // out loud, for the screen

    private readonly ClassController _host;
    private readonly EnemySquad _squad;
    private readonly EnemyPlaybook _book;
    private readonly PadScript _hands;
    private readonly Behavior _tree;
    private readonly Dictionary<EnemyMove, float> _used = new();
    private readonly float _side;                       // which way round it prefers to circle

    private Vector3? _doubt;                            // where it thinks someone is
    private float _doubting;
    private Vector3 _home, _facing, _lastSeen, _way;
    private EnemyMove _next;
    private float _clock, _look, _unseen, _rest, _tryFor, _circle, _stuck, _search, _steer, _react = -1f, _guard, _calm, _known = 1f;
    private int _turn = 1, _blows;
    private bool _blowSeen, _stepping, _moving;
    private Vector3 _was;
    private Vector3? _planted;                         // how far it pushes the stick to dodge on the spot

    private const float StepAhead = 0.12f;      // seconds
    private const float Fetch = 5f;             // metres it goes for a prop

    private EnemyTuning Tuning => _squad.Tuning;
    private EnemyMind Mind => _squad.Mind;                                                  // null for allies, and switched off
    private Vector3 Here => Self.Body.GlobalPosition;
    private AllyTuning Orders => _squad.Orders;                                             // null without a leader
    private bool Follows => Orders is { Follow: true };
    private Vector3 Home => Follows ? _squad.Leader.Body.GlobalPosition : _home;           // where it goes back to
    private float Leash => Orders?.Range ?? EnemyTuning.Leash;
    private float Slack => Follows ? Orders.Distance : 0f;                                  // how far from there still counts as there

    public EnemyBrain(ClassController host, EnemySquad squad, Vector3 home, Vector3 facing)
    {
        (_host, _squad, _home, _facing) = (host, squad, home, facing);
        _book = EnemyPlaybook.For(host.Kit.Definition.Name);
        _hands = new PadScript(host.Pad, () => host.CanAct);
        _look = GD.Randf() * 0.1f;      // so they don't all look round on the same frame
        _side = GD.Randf() < 0.5f ? -1f : 1f;
        Face = facing;
        Self.Struck += (hit, _, _) => { if (hit.Source is { } source && source.Team != Self.Team && Self.IsAlive) { _squad.Met.Add(source); Mind?.HurtBy(this, source); if (_squad.Minds(source)) Notice(source); } };
        _tree = Behavior.Select(
            Behavior.When(() => !Able, Behavior.Do(_ => { Doing = Self.IsAlive ? "reeling" : ""; _hands.Stop(); })),
            Behavior.When(() => Fighting && Lame, Behavior.Do(FightLow)),
            Behavior.When(() => _guard > 0f, Behavior.Do(Defend)),
            Behavior.When(() => _hands.Playing, Behavior.Do(Attack)),
            Behavior.When(() => Heals, Behavior.Do(PatchUp)),
            Behavior.When(() => Lagging, Behavior.Do(GoHome)),
            Behavior.When(() => Fighting && HasTurn && Tuning.Attack && _rest <= 0f, Behavior.Do(Approach)),
            Behavior.When(() => Fighting, Behavior.Do(Circle)),
            Behavior.When(() => Foe != null, Behavior.Do(Search)),
            Behavior.When(() => _doubt != null, Behavior.Do(LookInto)),
            Behavior.Do(GoHome));
    }

    // Badly hurt, one in so many has a kit and means to use it: it gets away from everyone first. The dice are rolled once
    public HealthKits Kits { get; init; }
    public bool WantsKit { get; private set; }
    private bool _rolled;
    private const float BadlyHurt = 0.35f, KitRoom = 4f, KitPatience = 12f;
    private float _healing;

    private bool Heals
    {
        get
        {
            if (Kits == null || _squad.Leader != null) return false;
            if (Self.Health > Self.MaxHealth * BadlyHurt && !Kits.IsUsing) { if (Self.Health >= Self.MaxHealth) _rolled = false; return WantsKit = false; }
            if (!_rolled) (_rolled, WantsKit, _healing) = (true, Self.IsAlive && GD.Randf() < Tuning.HealChance, 0f);
            if (Withdraws) HasTurn = false;
            return Withdraws && Foe != null && !_squad.Brains.Exists(b => b != this && b.Kits is { IsUsing: true });
        }
    }

    // Out of the fight for as long as that takes, so it neither has nor keeps a turn
    public bool Withdraws => WantsKit && Kits.Count > 0;

    private void PatchUp(float dt)
    {
        _hands.Stop();
        (Doing, _next) = (Kits.IsUsing ? "patching up" : "getting away to patch up", null);
        if ((_healing += dt) > KitPatience && !Kits.IsUsing) { WantsKit = false; return; }      // nowhere to go
        Vector3 away = Vector3.Zero;
        foreach (var foe in _host.Foes(KitRoom)) away -= Flat(foe.Body.GlobalPosition - Here).Normalized();
        Face = ToFoe;
        if (away != Vector3.Zero && !Kits.IsUsing) { (Wish, Run, Face) = (away.Normalized(), true, away); return; }
        if (away != Vector3.Zero) Wish = away.Normalized() * 0.8f;
        if (!Kits.IsUsing && Kits.WhyNot() == "") Kits.TryUse();
    }

    // Down on the floor or with no arm to hit with, unless it can still shoot
    private bool Lame => Self.LimpArms == 2 || (Self.Crawling && !_book.KeepsAway);

    private bool Able => Self.IsAlive && Self.Stunned <= 0f && Self.HeldBy == null && !Self.Carried && Self.Yielded <= 0f && Self.Floored <= 0f;

    // Its leader has gone on without it
    private bool Lagging => Follows && Far(_squad.Leader) > (Tuning.Chase ? Leash + 2f : Slack + 3f);

    // Stays here from now on, or as soon as it isn't following anyone
    public void Hold(Vector3 place, Vector3 facing) => (_home, _facing) = (place, facing);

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
        if (Wish == Vector3.Zero && Able && !_hands.Playing && OutOfTheWay() is var aside && aside != Vector3.Zero) { Wish = aside; if (Foe == null) Doing = "making way"; }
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
        Mind?.Noticed(this, foe);
        _squad.Alert(this, foe);
    }

    // Somewhere to look into, such as a noise
    public void HeadFor(Vector3 place)
    {
        Vector3 to = Flat(place - Here);
        if (!Able || to.Length() < 0.8f) return;
        (Doing, Face, Wish) = ("looking into a noise", to, Steer(to.Normalized()) * 0.8f);
    }

    private void Forget(bool escaped = false)
    {
        if (Foe != null) Mind?.Lost(this, Foe, escaped);
        (Foe, _next, HasTurn, _guard) = (null, null, false, 0f);
        _hands.Stop();
        _host.StandDown();
    }

    private void Perceive(float dt)
    {
        if (!Self.IsAlive) { if (Foe != null) Forget(); return; }
        if (Foe != null && (!GodotObject.IsInstanceValid(Foe) || Foe.IsQueuedForDeletion() || !Foe.IsAlive)) Forget();
        if (Foe != null && !_squad.Minds(Foe)) { Forget(); return; }
        bool alone = _squad.Leader == null;
        if (Foe != null && Home.DistanceTo(Foe.Body.GlobalPosition) > Leash * (alone ? 1f : 1.25f) && (!alone || Far(Foe) > _book.Stand + EnemyTuning.Nearby)) { Forget(); return; }     // an enemy never in the middle of trading blows
        if (!alone) { Choose(dt); return; }
        if (Self.Stunned > 0f) Mind?.Daze(this, Self.Stunned + 0.5f);
        if (Foe != null)
        {
            bool seen = Sees(Foe, true);
            Mind?.Sense(this, Foe, seen, Far(Foe));
            if (seen) { (_unseen, _lastSeen, _search) = (0f, Foe.Body.GlobalPosition, 0f); _host.Engage(Foe); }
            else _unseen += dt;
            // Someone else, much nearer
            foreach (var other in _host.Foes(EnemyTuning.Nearby)) if (other != Foe && _squad.Minds(other) && Far(other) - Pull(other) < Far(Foe) - Pull(Foe) - 3f && Sees(other, true)) { Notice(other); break; }
            return;
        }
        _doubt = null;
        if (Mind is { } mind)
        {
            foreach (var foe in _host.Foes(Tuning.Sight)) if (_squad.Minds(foe) && Home.DistanceTo(foe.Body.GlobalPosition) < Leash) mind.Sense(this, foe, Sees(foe, false), Far(foe));
            if (mind.Sure(this) is { } sure && GodotObject.IsInstanceValid(sure) && sure.IsAlive && _squad.Minds(sure)) Notice(sure);
            else _doubt = mind.Suspects(this);
            if (_doubt == null) _doubting = 0f;
            return;
        }
        Combatant best = null;
        foreach (var foe in _host.Foes(Tuning.Sight))
            if (_squad.Minds(foe) && Home.DistanceTo(foe.Body.GlobalPosition) < Leash && (best == null || Far(foe) < Far(best)) && Sees(foe, false)) best = foe;
        // The further off, the longer before it is sure
        _calm = best == null ? 0f : _calm + dt;
        if (best != null && _calm > Tuning.Reaction * (0.5f + Far(best) / 8f)) { _calm = 0f; Notice(best); }
    }

    // An ally looks every way, and weighs up everyone within reach of its leader each time. It keeps to the one it has unless another
    // is a good deal better, and rather takes one that no other ally is on.
    private void Choose(float dt)
    {
        Combatant best = null, lead = _squad.Focus?.Invoke();
        float least = float.MaxValue;
        foreach (var foe in _host.Foes(Tuning.Sight * 1.3f))
        {
            if (!_squad.Minds(foe) || Home.DistanceTo(foe.Body.GlobalPosition) > Leash || !Sees(foe, true)) continue;
            float near = Far(foe), score = Orders.Target == AllyTarget.NearThem ? near : near * 0.3f + _squad.Leader.GlobalPosition.DistanceTo(foe.GlobalPosition);
            if (Orders.Target == AllyTarget.Yours && foe == lead) score -= 12f;
            foreach (var mate in _squad.Brains) if (mate != this && mate.Foe == foe) score += 2f;
            if (foe == Foe) score -= 2.5f;
            if (score < least) (best, least) = (foe, score);
        }
        if (best != null) { _calm = 0f; Notice(best); _search = 0f; _host.Engage(best); }
        else if (Foe != null && (_unseen += dt) > EnemyTuning.Forget) Forget();
    }

    private bool Sees(Combatant foe, bool alert)
    {
        float far = Far(foe);
        if (far > (foe.Hidden ? EnemyTuning.HiddenSight : Tuning.Sight * (alert ? 1.3f : 1f))) return false;
        bool ahead = Self.Facing.AngleTo(Flat(foe.Body.GlobalPosition - Here)) < Mathf.DegToRad(EnemyTuning.Cone);
        return (alert || ahead || far < EnemyTuning.Nearby) && _host.Striker.CanSee(foe);
    }

    private float Pull(Combatant foe) => Mind?.Pull(this, foe) ?? 0f;
    private float Far(Combatant foe) => Here.DistanceTo(foe.Body.GlobalPosition);
    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };
    private Vector3 ToFoe => Flat(Foe.Body.GlobalPosition - Here);

    // One roll of the dice for each blow it sees coming, some time after it starts. Several in a row and it covers up.
    private void Watch(float dt)
    {
        bool coming = Foe.BlowIn > 0f && ToFoe.Length() < 3.4f && Foe.Facing.Dot(-ToFoe.Normalized()) > 0.5f;
        if (coming && !_blowSeen) { _blows++; _known = Mind?.Reads(this, Foe) ?? 1f; _again = _repeats.See(Foe, EnemyMind.BlowOf(Foe), _clock); if (_react < 0f) _react = Tuning.Reaction; }
        _blowSeen = coming;
        if ((_calm += dt) > 2f) (_calm, _blows) = (0f, 0);
        if (_react < 0f || (_react -= dt) > 0f) return;
        _react = -1f;
        if (_stepping) { _stepping = false; if (Able && coming && _host.CanDodge) Step(); return; }
        if (!Able || Lame || _guard > 0f || Self.Fooled > 0f || GD.Randf() > ChanceToStop) return;
        bool dodge = Tuning.Dodge && _book.Dodge != null && _host.CanDodge && (!Tuning.Block || _book.Guard == null || GD.Randf() < 0.35f);
        // Only just before it lands: any sooner and the step is over by then
        if (dodge && Foe.BlowIn > StepAhead) (_stepping, _react) = (true, Foe.BlowIn - StepAhead);
        else if (dodge) Step();
        else if (Tuning.Block && _book.Guard != null && _host.CanAct) { _hands.Play(_book.Guard); _guard = _book.Guard.Contains('*') ? 0.7f : 0.2f; }
    }

    private float ChanceToStop
    {
        get
        {
            if (Tuning.BlockChance <= 0f) return 0f;
            if (Type is { Close: > 0f } archer && Far(Foe) < archer.Close) return 0f;
            float chance = (Type == null ? null : _again ? Type.Stops : Type.StopsNew ?? Type.Stops) ?? Tuning.BlockChance * Mathf.Max(_known, _blows >= 3 ? 1.6f : 1f);
            float more = Tuning.LearnRepeats ? _repeats.Extra(Foe, _clock) : 0f;
            return more > 0f ? Mathf.Max(chance, Mathf.Min(chance + more, Repeats.Most)) : chance;
        }
    }

    private void Step()
    {
        _hands.Play(_book.Dodge);
        _guard = 0.15f;
        _planted = null;
        // Half the time without giving ground, and then mostly out of the way of what is coming
        if (_host.Kit.Plants && !_book.KeepsAway && GD.Randf() < 0.5f)
        {
            var (height, round) = Foe.Coming;
            Vector3 ahead = ToFoe.Normalized();
            _planted = GD.Randf() < 0.25f ? ahead * 0.4f : height == StrikeHeight.Low ? ahead * 0.4f : round || height == StrikeHeight.High ? Vector3.Zero : ahead.Rotated(Vector3.Up, Mathf.Pi * 0.5f * _turn) * 0.4f;
            _steer = 0f;
        }
        _turn = -_turn;
    }

    private void Defend(float dt)
    {
        _guard -= dt;
        Doing = _hands.Playing && _host.Pad.IsHeld(PadSlot.LT) || Self.Guarding ? "blocking" : "dodging";
        Face = ToFoe;
        if (Doing == "dodging") Wish = _planted ?? (_book.KeepsAway ? -ToFoe.Normalized() : ToFoe.Normalized().Rotated(Vector3.Up, Mathf.DegToRad(100f) * _turn)) * 0.9f;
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
            if (!Tuning.Chase && Here.DistanceTo(Home) > 3f + Slack) { Circle(dt); return; }
            Doing = "closing in";
            Wish = ToFoe.Normalized();
            Run = far > _next.To + 2f;
            return;
        }
        // An archer turns and runs for it. Only someone faster keeps up
        if (Type is { Close: > 0f } && _next.From > Type.Close && far < _next.From + (_fleeing ? 2f : 0f) && Tuning.Chase)
        {
            (Doing, _fleeing, Run, Wish, Face) = ("running for it", true, true, -ToFoe.Normalized(), -ToFoe);
            return;
        }
        _fleeing = false;
        if (far < _next.From) { Doing = "backing off"; Wish = -ToFoe.Normalized() * 0.8f; return; }
        Doing = "lining up";
        if (!_host.CanAct || (Self.Facing.AngleTo(ToFoe) > 0.3f && !_next.Prop)) return;
        if (_book.KeepsAway && _next.To > 3f && !_host.Striker.CanSee(Foe)) { Wish = Sideways(); return; }
        _used[_next] = _clock;
        _hands.Play(_next.Buttons);
        _squad.Began(this);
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
    private readonly List<EnemyMove> _able = new();   // reused by Pick, so picking allocates nothing

    private EnemyMove Pick(float far)
    {
        var able = _able;
        able.Clear();
        foreach (var m in _book.Moves)
            if ((!_used.TryGetValue(m, out float when) || _clock - when > m.Every)
                && (!m.Prop || _host.Props is { Held: null } hands && hands.Nearest(Fetch) != null)) able.Add(m);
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
            if (!Tuning.Chase && Here.DistanceTo(Home) > 1f + Slack) return;
            if (!Tuning.Chase) { Doing = "waiting"; return; }
            Wish = ToFoe.Normalized();
            Run = far > stand + 3f;
        }
        else if (far < stand - 0.6f) Wish = (-ToFoe.Normalized() + Sideways() * 0.5f).Normalized() * (_book.KeepsAway && far < 3f ? 1f : 0.75f);
        else Wish = Sideways() * 0.55f;
    }

    // Someone else has begun on the same foe. When to join in is its own business: now and then almost at once, mostly not
    internal void SeeBegin() { if (!_hands.Playing) _rest = Mathf.Max(_rest, (float)GD.RandRange(0.3, 2.5)); }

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
        if (_search > EnemyTuning.Forget) { _search = 0f; Forget(true); }
    }

    // Turns to it, then goes and has a look
    private void LookInto(float dt)
    {
        Doing = "looking into it";
        Vector3 to = Flat(_doubt.Value - Here);
        if ((_doubting += dt) > 8f || to.Length() < 1f) { Mind?.Dismiss(this); (_doubt, _doubting) = (null, 0f); return; }
        Face = to;
        if (Tuning.Chase && _doubting > 0.8f) Wish = to.Normalized() * 0.7f;
    }

    private void GoHome(float dt)
    {
        if (Follows) { Follow(); return; }
        Vector3 to = Flat(_home - Here);
        if (to.Length() < 0.6f) { Doing = "waiting"; Face = _facing; return; }
        Doing = "going back";
        Wish = to.Normalized() * 0.7f;
        Face = to;
    }

    // Near its leader, on whatever side it happens to be, so that turning round doesn't send it running
    private void Follow()
    {
        Vector3 to = Flat(Home - Here);
        float far = to.Length();
        if (far < Slack || (!_moving && far < Slack + 1.2f)) { (_moving, Doing, Face) = (false, "beside you", _squad.Leader.Facing); return; }
        (_moving, Doing, Face) = (true, "following", to);
        Run = far > Slack + 1.5f;
        Wish = to.Normalized() * (Run ? Mathf.Clamp(far / 4f, 1f, 1.6f) : 1f);      // faster than anyone's sprint once well behind
    }

    // Away from being right on top of its leader, and from between them and the one they fight or the way they walk
    private Vector3 OutOfTheWay()
    {
        if (Orders is not { MakeWay: true }) return Vector3.Zero;
        var leader = _squad.Leader;
        Vector3 gap = Flat(Here - leader.Body.GlobalPosition), pace = Flat(leader.Body.Velocity);
        float far = gap.Length();
        if (far is > 0.01f and < 1f) return gap / far;
        Vector3 lane = _squad.Focus?.Invoke() is { } foe && foe != Foe ? Flat(foe.Body.GlobalPosition - leader.Body.GlobalPosition) : pace.Length() > 1f ? pace.Normalized() * 3f : Vector3.Zero;
        float along = lane == Vector3.Zero ? -1f : gap.Dot(lane.Normalized());
        Vector3 off = gap - lane.Normalized() * along;
        if (along < 0f || along > lane.Length() || off.Length() > 0.9f) return Vector3.Zero;
        return off.Length() > 0.05f ? off.Normalized() : lane.Normalized().Rotated(Vector3.Up, Mathf.Pi * 0.5f) * _side;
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
        Vector3 aside = _hands.Playing ? Vector3.Zero : OutOfTheWay();
        // Round its leader, not up against them
        if (aside.Dot(wish) < 0f && (aside -= wish * aside.Dot(wish)).Length() is var left) aside = left > 0.3f ? aside / left : wish.Rotated(Vector3.Up, Mathf.Pi * 0.5f) * _side;
        apart += aside;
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

    // Allies have someone to follow
    public Combatant Leader { get; init; }
    public AllyTuning Orders => Leader == null ? null : Tuning as AllyTuning;
    public System.Func<Combatant> Focus { get; init; }              // whom the leader is fighting, if anyone
    public System.Func<Combatant, bool> Spares { get; init; }       // those it leaves alone
    internal HashSet<Combatant> Met { get; } = new();               // who has hit one of them

    // What they notice and learn. Allies do without: they watch over their leader
    public EnemyMind Mind => Leader == null && Tuning.Mind ? _mind ??= new(this) : null;
    private EnemyMind _mind;

    // Someone who has hit their leader
    public void Heed(Combatant foe) => Met.Add(foe);

    // Whether this one is any of its business. Allies leave alone who has given up, and who is in their leader's hands
    public bool Minds(Combatant foe)
    {
        if (Spares?.Invoke(foe) == true) return false;
        if (Leader == null) return true;
        return foe.Yielded <= 0f && (foe.HeldBy == null || foe.HeldBy != Leader) && (Orders.StartFights || foe.Health < foe.MaxHealth || foe.BlowIn > 0f || Met.Contains(foe));
    }

    public void Began(EnemyBrain one)
    {
        if (Tuning.TakeTurns) foreach (var mate in Brains) if (mate != one && mate.HasTurn && mate.Foe == one.Foe) mate.SeeBegin();
    }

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
        Mind?.Tick(dt);
        foreach (var brain in Brains) _since[brain] = brain.HasTurn ? _since.GetValueOrDefault(brain) + dt : 0f;
        if ((_wait -= dt) > 0f) return;
        _wait = 0.25f;
        foreach (var group in Brains.Where(b => b.Self.IsAlive && b.Fighting && !b.Withdraws).GroupBy(b => b.Foe))
        {
            float Score(EnemyBrain b) => b.Self.GlobalPosition.DistanceTo(group.Key.GlobalPosition) + (b.HasTurn ? _since[b] > Longest ? 4f : -Holding : 0f) + (b.Self.Stunned > 0f ? 3f : 0f);
            int at = 0;
            foreach (var brain in group.OrderBy(Score).ToList()) brain.HasTurn = !Tuning.TakeTurns || at++ < Tuning.AttackAtOnce;
        }
    }
}
