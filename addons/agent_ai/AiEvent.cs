using System.Text.Json.Nodes;

namespace AgentAi;

// What a group has to tell the game, in the order it happened
public abstract record AiEvent
{
    public abstract JsonObject ToJson();

    // Null for a damaged one
    internal static AiEvent From(JsonNode d) => Data.Text(d, "type") switch
    {
        "bark" => new BarkEvent(Data.Text(d, "event"), Data.Text(d, "speaker"), Data.Text(d, "text"), Data.Number(d, "priority")),
        "unlock" => new UnlockEvent(Data.Text(d, "id")),
        "sense" => new SenseEvent(Data.Text(d, "agent"), Data.Text(d, "subject"), Data.Text(d, "state"), Data.Text(d, "was"), Data.Copy(d["place"])),
        "alert" => new AlertEvent(Data.Text(d, "level"), Data.Text(d, "was")),
        _ => null,
    };
}

// Show it, voice it, or ignore it
public sealed record BarkEvent(string Event, string Speaker, string Text, double Priority) : AiEvent
{
    public override JsonObject ToJson() => new() { ["type"] = "bark", ["event"] = Event, ["speaker"] = Speaker, ["text"] = Text, ["priority"] = Data.Num(Priority) };
}

// A behavior just opened
public sealed record UnlockEvent(string Id) : AiEvent
{
    public override JsonObject ToJson() => new() { ["type"] = "unlock", ["id"] = Id };
}

// It got curious, sure, or lost track
public sealed record SenseEvent(string Agent, string Subject, string State, string Was, JsonNode Place) : AiEvent
{
    public override JsonObject ToJson() => new() { ["type"] = "sense", ["agent"] = Agent, ["subject"] = Subject, ["state"] = State, ["was"] = Was, ["place"] = Data.Copy(Place) };
}

// The shared alert level changed
public sealed record AlertEvent(string Level, string Was) : AiEvent
{
    public override JsonObject ToJson() => new() { ["type"] = "alert", ["level"] = Level, ["was"] = Was };
}
