using System;

namespace ParkourClasses;

// A class that takes hold of people. Whoever draws and animates it asks for no more than this.
public interface IHolds
{
    Hold Hold { get; }
    (Combatant Foe, BodyPart Part)? Grabbable { get; }      // who the grab would close on just now
    string NameOf(HoldMove move) => Hold.NameOf(move);
    event Action<string, float> Performed;                  // an animation to play, and for how many seconds
    event Action<Combatant, float> Struck;                  // with someone held, so not by the Striker
}
