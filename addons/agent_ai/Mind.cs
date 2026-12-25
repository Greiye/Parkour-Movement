using System.Text.Json.Nodes;

namespace AgentAi;

// What the parts ask about an agent before they act on its behalf. AgentGroup connects this to switches, traits and conditions.
// A part used by itself gets these neutral answers.
public class Mind
{
    public static readonly Mind Neutral = new();

    public virtual bool On(string feature, string agent = "") => true;      // for this agent or, without one, for the whole game
    public virtual bool Any(string feature) => true;                        // for the game or for at least one agent
    public virtual double Level(string agent, string name) => 1;            // how good it is at something: 1 is normal, 0 not at all
    public virtual double Factor(string agent, string ability) => 1;        // how well an ability works right now
    public virtual JsonObject Type(string agent) => Data.Empty;             // the agent's type from the config
}
