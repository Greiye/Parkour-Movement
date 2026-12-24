// Every number of the campaign, for the pause menu. Kept while the game runs, not after.
public sealed class CampaignRules
{
    public int Waves { get; set; } = 3;
    public int FirstWave { get; set; } = 3;             // how many come at first
    public int MoreEachWave { get; set; } = 1;
    public float FoeHealth { get; set; } = 0.5f;        // these multiply the class's own
    public float FoeDamage { get; set; } = 0.4f;
    public float BossHealth { get; set; } = 4f;
    public float BossDamage { get; set; } = 0.7f;
    public int Helpers { get; set; } = 2;               // the boss calls them when half beaten
    public float Clutter { get; set; } = 1f;            // how much there is lying about to fight with
    public int Layout { get; set; }                     // the same number lays the same things out. 0 is new each time
}
