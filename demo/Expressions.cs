using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The face of a model whose eyes, brows and mouth are five flat pieces over one picture of many (soldier_woman_face.png): moving a
// piece's place on the picture changes what it shows. It blinks by itself. What it feels and says is asked for, so it can be anyone's.
public partial class Expressions : Node
{
    public static readonly string[] Slots = ["Eye_L", "Eye_R", "Brow_L", "Brow_R", "Mouth"];
    private const string Sheet = "res://demo/models/soldier_woman.face.json";
    private const float BlinkFor = 0.11f, Syllable = 0.11f;

    public Func<(string Mood, bool Speaks)> Feels { get; set; } = () => ("neutral", false);
    public Func<(float Left, float Right)> Squint { get; set; } = () => default;      // eyes swollen shut, 0 to 1
    public string Mood { get; private set; } = "neutral";
    public static IEnumerable<string> Moods { get { Read(); return Faces.Keys; } }

    private static Dictionary<string, Dictionary<string, Vector3>> _places;             // slot, then what it shows: how far to move the picture
    private static readonly Dictionary<string, Dictionary<string, string>> Faces = new();       // mood, then slot: what it shows
    private static string[] _talk;

    private readonly Dictionary<string, StandardMaterial3D> _worn = new();
    private readonly Dictionary<string, string> _shown = new();
    private float _blink = 2f, _said;
    private int _syllable;

    private static void Read()
    {
        if (_places != null) return;
        var sheet = Json.ParseString(FileAccess.GetFileAsString(Sheet)).AsGodotDictionary();
        _places = new();
        foreach (var (slot, cells) in sheet["slots"].AsGodotDictionary())
            _places[slot.AsString()] = cells.AsGodotDictionary().ToDictionary(c => c.Key.AsString(), c => { var at = c.Value.AsFloat32Array(); return new Vector3(at[0], at[1], 0f); });
        foreach (var (mood, slots) in sheet["expressions"].AsGodotDictionary())
            Faces[mood.AsString()] = slots.AsGodotDictionary().ToDictionary(s => s.Key.AsString(), s => s.Value.AsString());
        _talk = sheet["talk"].AsStringArray();
    }

    // A copy of that material, as each face moves its own. Null for one that isn't a piece of a face
    public StandardMaterial3D Own(Material plain)
    {
        string slot = Array.Find(Slots, s => s.Equals(plain?.ResourceName, StringComparison.OrdinalIgnoreCase));
        if (slot == null || plain is not StandardMaterial3D piece) return null;
        if (!_worn.TryGetValue(slot, out var mine)) _worn[slot] = mine = (StandardMaterial3D)piece.Duplicate();
        return mine;
    }

    public override void _Process(double delta)
    {
        if (_worn.Count == 0) return;
        Read();
        float dt = (float)delta;
        var (mood, speaks) = Feels();
        Mood = Faces.ContainsKey(mood) || mood == "out" ? mood : "neutral";
        if ((_blink -= dt) < -BlinkFor) _blink = (float)GD.RandRange(1.8, 5.5);
        if ((_said -= dt) <= 0f) (_said, _syllable) = (Syllable * (float)GD.RandRange(0.7, 1.5), (int)(GD.Randi() % (uint)(_talk.Length + 1)));
        var (left, right) = Squint();
        var face = Faces[Mood == "out" ? "sleepy" : Mood];
        foreach (string slot in Slots)
        {
            string shows = face[slot];
            if (slot[0] == 'E')
            {
                float swollen = slot == "Eye_L" ? left : right;
                if (Mood == "out" || _blink < 0f || swollen > 0.75f) shows = "closed";
                else if (swollen > 0.35f) shows = "half";
            }
            else if (slot == "Mouth" && speaks && Mood != "out" && _syllable < _talk.Length) shows = _talk[_syllable];
            if (_shown.GetValueOrDefault(slot) == shows || !_worn.TryGetValue(slot, out var mine)) continue;
            _shown[slot] = shows;
            mine.Uv1Offset = _places[slot][shows];
        }
    }

    public string Shows(string slot) => _shown.GetValueOrDefault(slot, "");
}
