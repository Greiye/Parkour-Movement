using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

// Skills of several classes on one pad. Each class with a skill here runs as a whole, with its own mana, ammunition, stance and weapon, but hears only the buttons it was given.
// What a skill opens up (a drawn bow's arrow, a hold's throws, a list to pick from) comes with it, and has the buttons it needs for as long as it lasts.
public sealed class MixKit : ClassKit
{
    private static readonly PadSlot[] All = Enum.GetValues<PadSlot>();

    private sealed class Part
    {
        public ClassKit Kit;
        public readonly Dictionary<PadSlot, PadSlot> Picked = new();    // from the class's own button to the one it is on
        public readonly Dictionary<PadSlot, PadSlot> Spot = new();      // the same for the rest of its buttons, when it takes over
        public (bool Guarding, bool Hidden, float Armour) Own;
        public PadSlot[] Homes;
    }

    private readonly List<Part> _parts = new();
    private readonly ClassKit _body;
    private Dictionary<PadSlot, (Part Part, PadSlot Home)> _now = new();
    private readonly HashSet<string> _stale = new();
    private Part _lead;

    public MixKit(ClassKit body, IReadOnlyDictionary<PadSlot, Skill> on, Func<string, ClassKit> make)
    {
        _body = body;
        foreach (var (slot, skill) in on.OrderBy(o => o.Key))
        {
            var part = _parts.Find(p => p.Kit.Definition.Name == skill.Class);
            if (part == null)
            {
                part = new Part { Kit = skill.Class == body.Definition.Name ? body : make(skill.Class) };
                part.Kit.Mix = this;
                _parts.Add(part);
            }
            part.Picked[skill.Home] = slot;
        }
        if (_parts.Count == 0) { body.Mix = this; _parts.Add(new Part { Kit = body }); }      // an empty pad
        foreach (var part in _parts)
        {
            part.Homes = part.Kit.Actions.Select(a => a.Slot).Distinct().ToArray();
            var free = All.Where(s => !part.Picked.ContainsValue(s)).ToList();
            var rest = part.Homes.Where(h => !part.Picked.ContainsKey(h)).ToList();
            foreach (var home in rest.Where(free.Contains).ToList()) { part.Spot[home] = home; free.Remove(home); rest.Remove(home); }
            foreach (var home in rest) { part.Spot[home] = free[0]; free.RemoveAt(0); }
        }
        Front = (_parts.Find(p => p.Kit == body) ?? _parts[0]).Kit;
        // All of them, as one without a skill can still be lent to whoever takes over. L3 is the host's sprint until it has one
        Actions = [.. All.Where(k => k != PadSlot.L3 || on.ContainsKey(k)).Select(k => new KitAction($"mix_{k.ToString().ToLower()}", k))];
        var learns = new Dictionary<ParkourWeapons.WeaponFamily, float>();
        var kinds = new Dictionary<string, float>();
        foreach (var kit in Kits.Append(body))
        {
            foreach (var (family, speed) in kit.Definition.Learns) learns[family] = Mathf.Max(speed, learns.GetValueOrDefault(family));
            foreach (var (kind, speed) in kit.Definition.LearnsKind) kinds[kind] = Mathf.Max(speed, kinds.GetValueOrDefault(kind));
        }
        Definition = body.Definition with { Learns = learns, LearnsKind = kinds };
        Deal();
    }

    public override ClassDefinition Definition { get; }     // the body's, so it keeps that class's name, shirt, speed and moves
    public override KitAction[] Actions { get; }
    public override string Title => $"{Definition.Name} mix";
    public IEnumerable<ClassKit> Kits => _parts.Select(p => p.Kit);
    public ClassKit Front { get; private set; }             // whoever acted last. Its weapon is in the hands
    public override ClassKit InHand => Front;

    public override T As<T>() where T : class => _parts.Select(p => p.Kit.As<T>()).FirstOrDefault(k => k != null);
    public override bool Includes(ClassKit kit) => kit == this || _parts.Exists(p => p.Kit == kit);

    // --- buttons

    internal bool Picked(ClassKit kit, PadSlot home) => _parts.Find(p => p.Kit == kit).Picked.ContainsKey(home);
    internal PadSlot? ButtonOf(ClassKit kit, PadSlot home)
    {
        foreach (var (slot, owner) in _now) if (owner.Part.Kit == kit && owner.Home == home) return slot;
        return null;
    }
    // Held since before the button changed hands, which is no press of the new owner's
    internal bool IsStale(string input) => _stale.Contains(input);

    // Whose each button is this frame
    private void Deal()
    {
        bool Busy(Part part) => Array.Exists(part.Homes, part.Kit.TakesOver);
        if (Host != null && (_lead == null || !Busy(_lead))) _lead = _parts.Where(Busy).OrderBy(p => p.Kit != Front).FirstOrDefault();
        if (_lead != null) Bring(_lead.Kit);
        var now = new Dictionary<PadSlot, (Part, PadSlot)>();
        foreach (var part in _parts) foreach (var (home, slot) in part.Picked) now[slot] = (part, home);
        if (_lead != null) foreach (var (home, slot) in _lead.Spot) if (Actions.Any(a => a.Slot == slot) && _lead.Kit.TakesOver(home)) now[slot] = (_lead, home);
        if (Host != null)
            foreach (var action in Actions)
            {
                if (!Host.IsHeld(action.Name) || Host.IsJustPressed(action.Name)) _stale.Remove(action.Name);
                else if (_now.GetValueOrDefault(action.Slot) != now.GetValueOrDefault(action.Slot)) _stale.Add(action.Name);
            }
        _now = now;
    }

    internal void Acted(ClassKit kit) => Bring(kit);
    private void Bring(ClassKit kit)
    {
        if (Front == kit) return;
        var was = Front;
        Front = kit;
        if (Host.Weapons is { IsRaised: false } weapons) weapons.Draw(ParkourWeapons.Weapon.None);
        if (kit.Fences) Host.WearSword(true); else if (was.Fences) Host.WearSword(false);
    }

    internal override void Forget(PadSlot slot) { if (_now.TryGetValue(slot, out var owner)) owner.Part.Kit.Forget(owner.Home); }
    internal override void ForgetPresses() { foreach (var kit in Kits) kit.ForgetPresses(); }
    internal override void Advance(float dt)
    {
        Deal();
        foreach (var kit in Kits) kit.Advance(dt);
        if (Host.TriggersLive && !Host.KitHasButtons)
            foreach (var slot in Triggers) if (_now.TryGetValue(slot, out var owner) && !Works(owner.Part.Kit, owner.Home) && Host.IsJustPressed(ActionOn(slot))) Host.Say("Not in the middle of a move");
    }

    private static readonly PadSlot[] Triggers = [PadSlot.LT, PadSlot.RT];
    private bool Works(ClassKit kit, PadSlot home) => Host.KitHasButtons || kit.KeepsButtons || Host.Motor.FreeToAct || (kit.TriggersInMotion && home is PadSlot.LT or PadSlot.RT);
    public override bool TriggersInMotion => _now.Any(n => n.Key is PadSlot.LT or PadSlot.RT && n.Value.Part.Kit.TriggersInMotion && n.Value.Home is PadSlot.LT or PadSlot.RT);

    public override string Label(PadSlot slot) => TextFor(slot);
    public override string TextFor(PadSlot slot) => _now.TryGetValue(slot, out var owner) && Works(owner.Part.Kit, owner.Home) ? owner.Part.Kit.TextFor(owner.Home) : "";
    public override PadLayer[] Sheet => [PadLayer.Of("", "In combat", [.. _parts.SelectMany(p => p.Picked.Select(o => (o.Value, p.Kit.Sheet.FirstOrDefault()?.TextOf(o.Key) ?? ""))).OrderBy(l => l.Value)])];
    public override bool ClaimsSprintToggle => ActionOn(PadSlot.L3) != null;

    // Whoever acted last has the first say
    public override ContextMove ContextFor(Situation now, Combatant foe)
    {
        foreach (var kit in Kits.OrderBy(k => k != Front))
            if (kit.ContextFor(now, foe) is { } move) return move with { Do = () => { Bring(kit); move.Do(); } };
        return null;
    }
    public override Strike FinishingBlow => Front.FinishingBlow;

    // --- several bodies in one

    public override string Status => Front.Status;
    public override string WeaponInHand => Front.WeaponInHand;
    public override KitProp Prop => Front.Prop;
    // A guard or a drawn bow shows whoever's it is. A Bard only plays while the lute is out
    private ClassKit Posing => Front.Pose.Kind != KitPoseKind.None ? Front : Kits.FirstOrDefault(k => k.Pose.Kind is not (KitPoseKind.None or KitPoseKind.Play)) ?? Front;
    public override KitPose Pose => Posing.Pose;
    public override bool Aims => Posing.Aims;
    public override float MoveScale => Kits.Min(k => k.MoveScale);
    public override bool BlocksJump => Kits.Any(k => k.BlocksJump);
    public override bool HandsFull => Kits.Any(k => k.HandsFull);
    public override bool ClaimsFlick => Kits.Any(k => k.ClaimsFlick);
    public override bool Performing => Kits.Any(k => k.Performing);
    public override Godot.Control Overlay => Kits.Select(k => k.Overlay).FirstOrDefault(o => o != null);
    public override Hold Hold => Kits.Select(k => k.Hold).Where(h => h != null).OrderBy(h => h.Victim == null).FirstOrDefault();
    public override KitStance? StandsIn => Front.StandsIn;
    public override float? ReadyHands => Front.ReadyHands;
    public override string StepClip => Front.StepClip;
    public override BodyLean Lean => Kits.Select(k => k.Lean).FirstOrDefault(l => l != default);
    public override bool KeepsButtons => Kits.Any(k => k.KeepsButtons);
    public override bool UsesProps => Kits.Any(k => k.UsesProps);
    public override bool MakesMusic => Kits.Any(k => k.MakesMusic);
    public override PadSlot? Counter => _parts.Select(p => p.Kit.Counter is { } home ? ButtonOf(p.Kit, home) : null).FirstOrDefault(s => s != null);

    // The sword is out for as long as a class that fights with it acted last. Then it has the buttons that class's skills are on, and with the blades locked those it always has
    public override bool Fences => Front.Fences;
    internal protected override PadSlot? SwordOn(PadSlot verb)
    {
        if (_parts.Find(p => p.Kit.Fences) is not { } part) return verb;
        return part.Picked.TryGetValue(verb, out var slot) ? slot : Host.Sword.Other != null ? verb : null;
    }

    public override bool TakesLook => Kits.Any(k => k.TakesLook);
    public override void Swept(Vector2 by) { foreach (var kit in Kits) if (kit.TakesLook) kit.Swept(by); }

    public override void Equip() { foreach (var kit in Kits) { kit.Host = Host; kit.Equip(); } }
    // The last first, as each gives back what it found
    public override void Unequip()
    {
        foreach (var kit in Kits.Reverse()) kit.Unequip();
        if (!Includes(_body)) _body.Discard();
    }
    public override void Enter() { foreach (var kit in Kits.OrderBy(k => k == Front)) kit.Enter(); }
    public override void Exit()
    {
        foreach (var part in _parts) { part.Kit.Exit(); part.Own = default; }
        _lead = null;
        _stale.Clear();
    }

    // Each writes its own guard, cover and armour every frame, so each is given its own back and the player has them all
    public override void Tick(float dt, Vector3 wishDir)
    {
        bool dropped = !Self.Guarding;
        foreach (var part in _parts)
        {
            (Self.Guarding, Self.Hidden, Self.Armour) = (part.Own.Guarding && !dropped, part.Own.Hidden, part.Own.Armour);
            part.Kit.Tick(dt, wishDir);
            part.Own = (Self.Guarding, Self.Hidden, Self.Armour);
        }
        (Self.Guarding, Self.Hidden, Self.Armour) = (_parts.Exists(p => p.Own.Guarding), _parts.Exists(p => p.Own.Hidden), _parts.Max(p => p.Own.Armour));
    }
}
