using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

public enum Suit { Spades, Diamonds, Hearts, Clubs }
public readonly record struct Card(int Rank, Suit Suit)      // 2 to 14, ace high
{
    public override string ToString() => $"{(Rank switch { 11 => "J", 12 => "Q", 13 => "K", 14 => "A", _ => Rank.ToString() })}{Suit.ToString()[0]}";
}

// Plays from a real deck. The suit says what a card does, its rank how much. Court cards step out and fight, and the right cards together make a hand.
public class CartomancerKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Cartomancer", 10, 1f, MoveSet.All, [], 95f, 0.95f) { Shirt = new(0.72f, 0.52f, 0.1f) };

    public override KitAction[] Actions { get; } =
    [
        new("cards_cut", PadSlot.X), new("cards_hold", PadSlot.Y), new("cards_hand", PadSlot.B), new("cards_dodge", PadSlot.RB),
        new("cards_next", PadSlot.LB), new("cards_trick", PadSlot.LT), new("cards_play", PadSlot.RT),
    ];

    private const int HandSize = 5, MostAllies = 3;
    private const float DrawEvery = 3f, TrickWait = 1f, RunReach = 10f;
    private static readonly Color[] Paints = [CombatFx.Steel, CombatFx.Frost, CombatFx.Life, CombatFx.Gold];
    private static readonly Strike Cut = new(1.6f, 1.7f, 8f, 0.09f, 0.2f) { Poise = 6f, Blade = true };
    private static readonly string[] Does = ["arrows", "spikes", "healing", "a heavy blow"], Courts = ["Archer", "Mage", "Medic", "Knight"], Ranks = ["Jack", "Queen", "King"];

    private readonly List<Card> _deck = new(), _spent = new(), _hand = new();
    private readonly List<Ally> _allies = new();
    private readonly Random _random = new();
    private int _picked;
    private float _draw;

    public IReadOnlyList<Card> Hand => _hand;
    public Card? Aside { get; private set; }
    public int DeckLeft => _deck.Count;
    public Card? Now => _hand.Count > 0 ? _hand[Mathf.Min(_picked, _hand.Count - 1)] : null;

    public override bool TriggersInMotion => true;
    public override KitProp Prop => KitProp.Cards;

    public override string Label(PadSlot slot) => slot switch
    {
        _ when Choosing => Array.IndexOf(Choices, slot) is >= 0 and var i && i < _hand.Count ? _hand[i].ToString() : "",
        PadSlot.X => "Card cut",
        PadSlot.Y => Aside is { } card ? $"Swap for {card}" : "Hold a card",
        PadSlot.B => Best() is var (name, _) && name != "" ? $"Play the hand: {name}" : "Play the hand",
        PadSlot.RB => "Dodge",
        PadSlot.LB => "Next card",
        PadSlot.LT => "Trick: throw and draw",
        PadSlot.RT => Now is { } now ? $"Play: {now}, {(now.Rank is > 10 and < 14 ? Courts[(int)now.Suit].ToLower() : Does[(int)now.Suit])}" : "Play:",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "Card cut"), (PadSlot.Y, "Hold a card: keep one aside, or swap it back"), (PadSlot.B, "Play the hand: pair, run of three, flush of three"), (PadSlot.RB, "Dodge"),
            (PadSlot.LB, "Next card: tap. Hold to pick"), (PadSlot.LT, "Trick: throw and draw"), (PadSlot.RT, "Play: the picked card")),
        PadLayer.Of("+LB", "while LB is held", (PadSlot.X, "Card 1"), (PadSlot.Y, "Card 2"), (PadSlot.B, "Card 3"), (PadSlot.RB, "Card 4"), (PadSlot.LT, "Card 5")),
    ];
    public override string SheetNote => "Spades: arrows. Diamonds: spikes. Hearts: healing. Clubs: heavy blows. Jacks, queens and kings fight beside you.";
    public override string Status => $"{string.Join("  ", _hand.Select((c, i) => i == Mathf.Min(_picked, _hand.Count - 1) ? $"[{c}]" : $"{c}"))}   Aside {Aside?.ToString() ?? "-"}   Deck {_deck.Count}";

    public override void Equip()
    {
        _deck.Clear(); _spent.Clear(); _hand.Clear();
        Aside = null;
        foreach (var suit in Enum.GetValues<Suit>()) for (int rank = 2; rank <= 14; rank++) _spent.Add(new Card(rank, suit));
        for (int i = 0; i < HandSize; i++) Draw();
    }

    public override void Unequip()
    {
        foreach (var ally in _allies) if (GodotObject.IsInstanceValid(ally)) ally.QueueFree();
        foreach (var spike in Placed.Of(Self).ToList()) spike.QueueFree();
    }

    // For tests, and anyone who marks their cards
    public void Stack(params Card[] cards)
    {
        foreach (var card in cards) { _deck.Remove(card); _spent.Remove(card); _hand.Remove(card); if (Aside == card) Aside = null; }
        _spent.AddRange(_hand);
        _hand.Clear();
        _hand.AddRange(cards);
        _picked = 0;
    }

    private void Draw()
    {
        if (_hand.Count >= HandSize) return;
        if (_deck.Count == 0)
        {
            _deck.AddRange(_spent.OrderBy(_ => _random.Next()));
            _spent.Clear();
            if (_deck.Count == 0) return;
        }
        _hand.Add(_deck[^1]);
        _deck.RemoveAt(_deck.Count - 1);
    }

    private Card Take(int index)
    {
        var card = _hand[index];
        _hand.RemoveAt(index);
        _spent.Add(card);
        _picked = Mathf.Clamp(_picked, 0, Mathf.Max(0, _hand.Count - 1));
        return card;
    }

    protected override string WhyNot(string action) => action switch
    {
        "cards_trick" => Wait("Trick", "trick"),
        "cards_play" or "cards_hold" when Now == null => "No cards in hand yet",
        "cards_hand" when Best().Name == "" => "No pair, run or flush in hand",
        _ => "",
    };

    public override void Tick(float dt, Vector3 wishDir)
    {
        _picked = Choose("cards_next", _picked, Mathf.Max(1, _hand.Count), dt);
        if (_hand.Count >= HandSize) _draw = 0f;
        else if ((_draw += dt) >= DrawEvery) { _draw = 0f; Draw(); }
        if (Choosing) return;
        if (Dodge("cards_dodge", wishDir, d => Host.Motor.TryDodgeRoll(d, 3f), 0.22f)) return;
        if (!CanActAnywhere) return;
        if (Now != null && Pressed("cards_play")) { Play(Take(Mathf.Min(_picked, _hand.Count - 1)), 1f); Host.Recover(0.3f); return; }
        if (Ready("trick") && Pressed("cards_trick")) { Trick(); return; }
        if (!Host.CanAct) return;
        if (Pressed("cards_cut")) { if (Self.Spend(6f)) Striker.Begin(Cut); }
        else if (Now != null && Pressed("cards_hold"))
        {
            int at = Mathf.Min(_picked, _hand.Count - 1);
            var card = _hand[at];
            if (Aside is { } back) _hand[at] = back; else _hand.RemoveAt(at);
            Aside = card;
            Host.Recover(0.1f);
        }
        else if (Best() is var (name, cards) && name != "" && Pressed("cards_hand")) PlayHand(name, cards);
    }

    protected override string BlastSound => "spell_burst";

    private void Trick()
    {
        Cool("trick", TrickWait);
        Host.Recover(0.18f);
        Host.Sound("card_flick", Host.Chest);
        Shoot(new HitInfo { Damage = 4f, Poise = 3f, Cuts = true }, 30f, CombatFx.Steel, 0.06f, look: Face(CombatFx.Steel));
        Draw();
    }

    private void Play(Card card, float mult)
    {
        var color = Paints[(int)card.Suit];
        CombatFx.Burst(Self.Body.GetParent(), Host.Chest + Self.Facing * 0.5f, color, 20, 2.5f);
        Host.Sound("card_play", Host.Chest, 0f, 0.88f + card.Rank * 0.02f);
        Host.StayInCombat();
        if (card.Rank is > 10 and < 14) { Summon(card); return; }
        bool ace = card.Rank == 14;
        int rank = Mathf.Min(card.Rank, 11);
        switch (card.Suit)
        {
            case Suit.Spades:
                int arrows = Mathf.Min(8, ace ? 8 : 1 + rank * 7 / 10);
                for (int i = 0; i < arrows; i++) Shoot(new HitInfo { Damage = 4f * mult, Poise = 3f, Cuts = true }, 32f, color, 0.06f, 4f, look: RangerKit.Look(color), aside: (i - (arrows - 1) * 0.5f) * (arrows > 4 ? 2.5f : 1.5f));
                break;
            case Suit.Diamonds: Spikes(rank, ace, mult); break;
            case Suit.Hearts:
                CombatFx.Ring(Self.Body.GetParent(), Self.Body.GlobalPosition + Vector3.Up * 0.1f, 5f, color, 0.6f);
                foreach (var friend in Area.Within(Self, Host.Chest, 5f, true)) { friend.Heal(3f * rank * mult); if (ace) friend.Shield = Mathf.Max(friend.Shield, 25f); CombatFx.Burst(Self.Body.GetParent(), Area.Middle(friend), color, 16, 2f); }
                break;
            default:
                Blast(Host.Chest, ace ? 4.5f : 2.6f, new HitInfo { Damage = (6f + 1.8f * rank) * mult, Poise = 8f + 3f * rank, Knockback = rank, Floor = rank >= 9 ? 1.3f : 0f }, color, ace ? 7f : 1.8f);
                break;
        }
    }

    // Low ones are a row that stays in the ground, high ones a wave that runs along it
    private void Spikes(int rank, bool ace, float mult)
    {
        bool wave = rank > 5;
        int rows = wave ? (ace ? 8 : 3 + rank / 2) : 2;
        Vector3 way = Host.LookFlat, from = Self.Body.GlobalPosition;
        for (int i = 0; i < rows; i++)
        {
            Vector3 at = Area.Floor(Self, from + way * (1.4f + i * 1.3f));
            var hit = new HitInfo { Source = Self, Damage = (wave ? 1.6f * rank : 4f + rank) * mult, Poise = 6f + rank, Direction = Vector3.Up, Slow = 1f, Root = wave ? 0f : 0.7f };
            Placed.Put(new Placed
            {
                Source = Self, Kind = "spikes", Radius = 0.9f, ArmTime = wave ? 0.08f * i : 0f, Life = wave ? 0.08f * i + 0.35f : 10f, Hum = !wave, Color = CombatFx.Frost,
                Sprung = (_, who) => { if (who.Take(hit) == HitResult.Hit) { Host.Sound("spell_frost", Area.Middle(who), -2f); CombatFx.Burst(Self.Body.GetParent(), Area.Middle(who), CombatFx.Frost, 16); } },
            }, at, Crystals(wave ? 0.08f * i : 0f));
        }
    }

    private static Node3D Crystals(float after)
    {
        var look = new Node3D { Scale = new Vector3(1f, 0.02f, 1f) };
        for (int i = 0; i < 5; i++)
        {
            float turn = i * Mathf.Tau / 5f, tall = 0.5f + 0.15f * (i % 3);
            look.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0f, BottomRadius = 0.1f, Height = tall, RadialSegments = 4 }, CombatFx.Glow(new Color(CombatFx.Frost, 0.85f)), new Vector3(Mathf.Cos(turn) * 0.35f, tall * 0.5f, Mathf.Sin(turn) * 0.35f), new Vector3(Mathf.Sin(turn) * 18f, 0f, -Mathf.Cos(turn) * 18f)));
        }
        look.Ready += () => { var tween = look.CreateTween(); tween.TweenInterval(after + 0.001f); tween.TweenProperty(look, "scale", Vector3.One, 0.08f); };
        return look;
    }

    private void Summon(Card card)
    {
        float size = 0.85f + 0.12f * (card.Rank - 10), more = 1f + 0.25f * (card.Rank - 11);
        string name = $"{Ranks[card.Rank - 11]}: {Courts[(int)card.Suit]}";
        var stats = card.Suit switch
        {
            Suit.Spades => new AllyStats(name, 45f * more, 8f * more, 12f, 1.3f, 4f, CombatFx.Steel) { Shoots = true },
            Suit.Diamonds => new AllyStats(name, 40f * more, 6f * more, 9f, 1.6f, 3.6f, CombatFx.Frost) { Shoots = true, Slow = 1.5f, Poise = 12f },
            Suit.Hearts => new AllyStats(name, 55f * more, 0f, 5f, 2f, 4.2f, CombatFx.Life) { Heals = 4f * more },
            _ => new AllyStats(name, 85f * more, 11f * more, 1.9f, 1.4f, 3.8f, CombatFx.Gold) { Weight = 1.5f, Knockback = 5f, Poise = 18f },
        };
        _allies.RemoveAll(a => !GodotObject.IsInstanceValid(a) || a.IsQueuedForDeletion());
        if (_allies.Count >= MostAllies) { _allies[0].QueueFree(); _allies.RemoveAt(0); }
        _allies.Add(Ally.Call(Self, stats with { Size = size }, Self.Body.GlobalPosition + Self.Facing * 1.5f + Vector3.Up * 0.1f));
    }

    // The best hand among the cards held, the one aside included. A flush beats a run, and a run beats a pair.
    private (string Name, Card[] Cards) Best()
    {
        var all = Aside is { } aside ? [.. _hand, aside] : _hand;
        if (all.GroupBy(c => c.Suit).FirstOrDefault(g => g.Count() >= 3) is { } flush) return ("flush", [.. flush.OrderByDescending(c => c.Rank).Take(3)]);
        foreach (var low in all)
            if (all.FirstOrDefault(c => c.Rank == low.Rank + 1) is { Rank: > 0 } second && all.FirstOrDefault(c => c.Rank == low.Rank + 2) is { Rank: > 0 } third) return ("run", [low, second, third]);
        if (all.GroupBy(c => c.Rank).FirstOrDefault(g => g.Count() >= 2) is { } pair) return ("pair", [.. pair.Take(2)]);
        return ("", []);
    }

    private void PlayHand(string name, Card[] cards)
    {
        foreach (var card in cards)
        {
            if (Aside == card) { Aside = null; _spent.Add(card); }
            else Take(_hand.IndexOf(card));
        }
        Host.Recover(0.45f);
        Host.Sound("card_hand", Host.Chest, 2f);
        CombatFx.Ring(Self.Body.GetParent(), Self.Body.GlobalPosition + Vector3.Up * 0.1f, 3f, CombatFx.Gold, 0.5f);
        if (name == "run")
        {
            float damage = 6f + cards.Max(c => Mathf.Min(c.Rank, 11));
            var foes = Area.Within(Self, Host.Chest, RunReach);
            for (int i = -1; i <= 1 && foes.Count == 0; i++) CombatFx.Beam(Self.Body.GetParent(), Host.Chest, Host.Chest + Host.LookFlat.Rotated(Vector3.Up, 0.35f * i) * RunReach, CombatFx.Arcane, 0.5f);
            foreach (var foe in foes)
            {
                CombatFx.Beam(Self.Body.GetParent(), Host.Chest, Area.Middle(foe), CombatFx.Arcane, 0.5f);
                foe.Take(new HitInfo { Source = Self, Damage = damage, Poise = 20f, Slow = 2f, Ranged = true, Direction = (foe.Body.GlobalPosition - Self.Body.GlobalPosition).Normalized(), Knockback = 3f });
            }
            return;
        }
        for (int i = 0; i < cards.Length; i++)
        {
            var card = cards[i];
            float mult = name == "flush" ? 1.5f : 1.25f;
            if (i == 0) Play(card, mult);
            else Self.GetTree().CreateTimer(0.18 * i, false).Timeout += () => { if (GodotObject.IsInstanceValid(Self) && Host.Kit?.Includes(this) == true) Play(card, mult); };
        }
    }

    private static Node3D Face(Color color)
    {
        var card = new Node3D();
        card.AddChild(CombatFx.Shape(new BoxMesh { Size = new Vector3(0.12f, 0.008f, 0.18f) }, CombatFx.Matt(Colors.White)));
        card.AddChild(CombatFx.Shape(new BoxMesh { Size = new Vector3(0.05f, 0.01f, 0.05f) }, CombatFx.Glow(color), default, new Vector3(0f, 45f, 0f)));
        return card;
    }
}
