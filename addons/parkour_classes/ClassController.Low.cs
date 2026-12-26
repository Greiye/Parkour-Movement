using Godot;
using ParkourMovement;

namespace ParkourClasses;

// The two ends of the player's face buttons in a fight. The bottom one gets low. The top one keeps to the class's move, but at a run
// it is a leaping attack for those who have one: never a jump by itself, and a miss costs balance.
public partial class ClassController
{
    public const float LeapMiss = 15f;          // balance, out of 100
    private const float LeapPatience = 1.2f;    // seconds until a leap that hit nobody counts as a miss

    private bool _leapAsked, _leapUp;
    private float _leapLeft;

    // The bottom button has no move of the class's own
    public bool Ducks => Kit != null && (Kit.ActionOn(PadSlot.A) == null || (Kit is MixKit && Kit.TextFor(PadSlot.A) == ""));
    public bool CanLeap => Pad == null && Kit?.LeapSlot != null && KitHasButtons && Running && Self.Body.IsOnFloor() && CanAct;

    // The host asks once a frame, and takes off when it is so
    public bool TakeLeap()
    {
        bool now = _leapAsked;
        _leapAsked = false;
        return now;
    }

    private bool Duck()
    {
        if (Pad != null || !Ducks || !CanDodge || Avoiding != Avoid.None || !Input.IsActionJustPressed(PadLayout.ActionOf(PadSlot.A))) return false;
        return Kit.TryDuck();
    }

    private void Leap(float dt)
    {
        if (_leapLeft > 0f && (_leapLeft -= dt) <= 0f && !Self.Endless) Self.Unbalance(LeapMiss, 0f);
        if (_leapUp && !Self.Body.IsOnFloor())
        {
            // Off the ground: the blow itself. The kit hears it as its own button
            (_leapUp, _leapLeft) = (false, LeapPatience);
            Kit.Hear(Kit.LeapSlot.Value);
            return;
        }
        if (!CanLeap || Kit.ActionOn(PadSlot.Y) is not { } top || !Input.IsActionJustPressed(top)) return;
        Kit.Forget(PadSlot.Y);
        (_leapAsked, _leapUp) = (true, true);
    }
}
