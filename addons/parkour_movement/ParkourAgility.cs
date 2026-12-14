using Godot;

namespace ParkourMovement;

// Resource holding a character's agility rating (1..20, 8 = normal).
[GlobalClass]
public partial class ParkourAgility : Resource
{
    [Export(PropertyHint.Range, "1,20,1")] public int Rating { get; set; } = AgilityTable.Normal;

    public AgilityRow Row => AgilityTable.Get(Rating);
}
