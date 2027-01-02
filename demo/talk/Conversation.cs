using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using DialogueManagerRuntime;
using ParkourDialogue;

// A talk face to face in the world, the way Telltale's games have them: the camera cuts between those talking, they move their heads and
// hands with the words, and everything around them goes on. Lines come from a .dialogue file. A line may carry tags:
//   [#mood=angry]        how it is said: TalkMotion.Moods
//   [#show=longsword]    the camera goes to a thing instead. Things tells where that is
//   [#tongue=orcish]     said in that language (demo/language/Tongue.cs). It is written in plain English, and the player hears the language and
//                        reads the words they know in English and the others as they are said. What may be answered to it can hang on
//                        State.KnowsLore("Orcish: Warnings"), which is there for every group of words that is known
// Speakers are matched by the name in front of the line; whoever has nobody standing there is heard off camera.
public partial class Conversation : Node
{
    public DemoPlayer Player { get; init; }
    public Func<string, (Vector3 At, float Size)?> Things { get; init; }
    public Func<string, string, Section, bool> Knows { get; set; }   // the language, the group of words, and whether as a word, in writing or by ear. What the player has learned, unless it is set
    public Heard Heard { get; private set; }                // the line that is on, when it is in another language
    public LanguageVoice Voice { get; private set; }

    public bool IsActive => Service.IsActive;
    public static bool AnyOn => All.Exists(static talk => talk.IsActive);
    public static Conversation Now => All.Find(static talk => talk.IsActive);
    private static readonly List<Conversation> All = new();
    public override void _EnterTree() => All.Add(this);
    public DialogueBalloon Balloon => Service.Balloon;
    public TalkCamera Camera { get; private set; }
    public DialogueService Service { get; private set; }
    public string Shows { get; private set; }               // the thing in view, or null
    public IReadOnlyDictionary<string, TalkMotion> People => _people;
    public TalkMotion Hero { get; private set; }

    private readonly Dictionary<string, TalkMotion> _people = new(StringComparer.OrdinalIgnoreCase);
    private TalkMotion _speaker, _with;
    private Stillness _still;
    private float _turn;

    public override void _Ready()
    {
        Name = "Conversation";
        ProcessMode = ProcessModeEnum.Always;
        AddChild(Service = new DialogueService { WorldRuns = true });
        AddChild(Voice = new LanguageVoice());
        Knows ??= (tongue, group, section) => Player?.Learning?.Knows(group, tongue, section) ?? true;
        Service.Marks = Translate;
        Service.LineShown += Film;
        Service.Spoke += letter => _speaker?.Beat(letter);
        Service.Hushed += () => _speaker?.Rest();
    }

    // One talk and gone
    public static Conversation Start(Node host, DemoPlayer player, string file, string cue, DialogueState state, Action then, params (string Name, Node3D Who)[] people)
    {
        var talk = new Conversation { Player = player };
        host.AddChild(talk);
        talk.Talk(file, cue, state, () => { talk.QueueFree(); then?.Invoke(); }, people);
        return talk;
    }

    // people: the names their lines go by and where they stand, facing -Z
    public async void Talk(string file, string cue, DialogueState state, Action then, params (string Name, Node3D Who)[] people)
    {
        if (IsActive) return;
        DialogueBalloon.TextScale = Chapter1Rules.TextScale;
        _still = Stillness.Of(Player);
        Hero = On(Player);
        foreach (var (name, who) in people) if (IsInstanceValid(who)) _people[name] = On(who);
        _with = _people.Values.FirstOrDefault();
        var ignore = new Godot.Collections.Array<Rid> { Player.GetRid() };
        foreach (var (_, who) in people)
            if (IsInstanceValid(who))
                foreach (var body in who.FindChildren("*", "CollisionObject3D", true, false)) ignore.Add(((CollisionObject3D)body).GetRid());
        if (_with != null)
        {
            Vector3 way = _with.Person.GlobalPosition - Player.GlobalPosition;
            _turn = Mathf.Atan2(-way.X, -way.Z);
            AddChild(Camera = new TalkCamera { Name = "TalkCamera", Ignore = ignore, Far = Player.Camera.Camera.Far, Environment = Player.Camera.Camera.Environment });
        }
        foreach (var tongue in Tongues.All)
            foreach (string group in Elven.Groups)
                if (Enum.GetValues<Section>().All(section => Knows(tongue.Name, group, section))) state?.LearnLore($"{tongue.Name}: {group}");
        await Service.StartTalk(GD.Load<Resource>(file), cue, state);
        GiveBack();
        if (IsInstanceValid(this) && IsInsideTree()) then?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (_still != null && _with != null) Player.Rotation = new(0f, Mathf.LerpAngle(Player.Rotation.Y, _turn, 1f - Mathf.Exp(-6f * (float)delta)), 0f);
    }

    private Tongue _tongue;

    private string Translate(DialogueLine line)
    {
        Voice.Hush();
        string tag = line.Tags.FirstOrDefault(t => t.StartsWith("tongue="));
        (_tongue, Heard) = (null, null);
        if (tag == null || !SystemRegistry.IsOn("languages")) return null;
        _tongue = Tongues.Of(tag[7..]);
        if (_tongue == null) { GD.PushError($"No language called {tag[7..]}"); return null; }
        Player?.Learning?.Meet(_tongue.Name);
        Heard = _tongue.Hear(line.Text, group => Knows(_tongue.Name, group, Section.Words));
        // The ear may be behind
        var ear = _tongue.Hear(line.Text, group => Knows(_tongue.Name, group, Section.Listening));
        Heard = Heard with { Runs = ear.Runs, Acts = ear.Acts };
        return Heard.Marked(_tongue.Tint);
    }

    // The voice goes with the words as they come up. Another language stands over them the way it is written
    // What the hands and the head do with the words of the line, and when
    private List<(float At, TalkGesture Gesture)> Acted(DialogueLine line)
    {
        float whole = Balloon.BodyText.Length / Mathf.Max(Balloon.LettersPerSecond, 1f);
        if (Heard == null) return TalkGestures.Of([(line.Text, false)], [whole]);
        var clips = Heard.Runs.Select(run => SpokenLines.Of(_tongue.Shown, SpokenLines.NameOf(run))).ToArray();
        float all = Heard.Acts.Sum(run => run.Text.Length);
        return TalkGestures.Of(Heard.Acts, [.. Heard.Acts.Select((run, i) => clips.Contains(null) ? whole * run.Text.Length / all : (float)clips[i].GetLength())]);
    }

    private void SayIt(DialogueLine line)
    {
        if (Heard == null && Voice.Say(SpokenLines.Of(line.Character, line.Text))) Balloon.LettersPerSecond = Balloon.BodyText.Length / Voice.LastSeconds;
        if (Heard == null || Heard.Count == 0) return;
        bool heard = Voice.Say(SpokenLines.Of(_tongue, Heard));
        // Without clips the voice made in code speaks ours. It can't do a language of the real world: that stays silent until it is recorded
        if (!heard && (heard = _tongue.Real == null)) Voice.Say(Heard.Words, Heard.Question, _tongue.Voice);
        Balloon.LettersPerSecond = heard ? Balloon.BodyText.Length / Voice.LastSeconds : 16f;
        float side = 60f * DialogueBalloon.TextScale;
        var row = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("h_separation", 6);
        bool Reads(string group) => _tongue.Levels && Knows(_tongue.Name, group, Section.Reading);
        // What it means under it, for who has learned to read it
        Control Over(Control written, string meaning)
        {
            var both = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            both.AddThemeConstantOverride("separation", 0);
            both.AddChild(written);
            both.AddChild(Small(meaning, 15, Colors.White));
            return both;
        }
        Label Small(string text, int size, Color ink)
        {
            var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = ink };
            label.AddThemeFontSizeOverride("font_size", (int)(size * DialogueBalloon.TextScale));
            return label;
        }
        var tint = new Color(_tongue.Tint);
        if (Heard.Written != null)
            foreach (var (own, english, groups) in Heard.Written) row.AddChild(Over(Small(own, 26, tint), groups.All(Reads) ? english : ""));
        else
            foreach (var word in Heard.Words)
            {
                if (word == null) { row.AddChild(new Control { CustomMinimumSize = new(side * 0.3f, side) }); continue; }
                var art = new GlyphArt { Tongue = _tongue, Word = word, Ink = tint, CustomMinimumSize = new(side, side) };
                row.AddChild(_tongue.Levels ? Over(art, Reads(word.Group) ? word.Gloss : "") : art);
            }
        Balloon.Above(row);
    }

    private void Film(DialogueLine line, bool answered)
    {
        SayIt(line);
        string mood = "neutral";
        Shows = null;
        foreach (string tag in line.Tags)
        {
            if (tag.StartsWith("mood=")) mood = tag[5..];
            else if (tag.StartsWith("show=")) Shows = tag[5..];
        }
        _speaker?.Rest();
        _speaker = _people.GetValueOrDefault(line.Character);
        if (_with == null) return;
        if (_speaker != null) _with = _speaker;
        var acted = Acted(line);
        _speaker?.Speak(mood, Hero.Face, acted);
        foreach (var (_, other) in _people) if (other != _speaker) other.Listen(_with.Face);
        Hero.Listen(_with.Face);
        if (answered) Hero.Agree();
        var with = _with;
        Camera.Film(() => Hero.Face, () => with.Face, line.Responses.Count > 0, answered, acted.Any(a => a.Gesture.Arms));
        if (Shows != null && Things?.Invoke(Shows) is { } thing) Camera.FilmThing(thing.At, thing.Size, line.Responses.Count > 0);
    }

    private static TalkMotion On(Node3D who)
    {
        var skeleton = (Skeleton3D)(who is DemoPlayer player ? player.Visual : who).FindChildren("*", "Skeleton3D", true, false)[0];
        return skeleton.GetNodeOrNull<TalkMotion>("TalkMotion") ?? TalkMotion.On(who, skeleton);
    }

    private void GiveBack()
    {
        if (IsInstanceValid(Voice)) Voice.Hush();
        foreach (var one in _people.Values.Append(Hero)) if (IsInstanceValid(one)) one.Stop();
        _people.Clear();
        (_speaker, _with, Shows) = (null, null, null);
        if (IsInstanceValid(Camera)) Camera.QueueFree();
        Camera = null;
        _still?.Release();
        _still = null;
    }

    public override void _ExitTree() { All.Remove(this); if (_still != null) GiveBack(); }
}

// Keeps the player where they are for a scene, but breathing: nothing they press does anything, and the body goes on standing there
public sealed class Stillness
{
    private readonly DemoPlayer _player;
    private readonly Node[] _alive;

    public static Stillness Of(DemoPlayer player) => new(player);

    private Stillness(DemoPlayer player)
    {
        _player = player;
        player.Velocity = Vector3.Zero;
        player.ProcessMode = Node.ProcessModeEnum.Disabled;
        player.Cinematic(true);
        var body = (AnimationPlayer)player.Visual.FindChildren("*", "AnimationPlayer", true, false)[0];
        _alive = [body, player.Visual.FindChildren("*", "Skeleton3D", true, false)[0]];
        foreach (var node in _alive) node.ProcessMode = Node.ProcessModeEnum.Always;
        body.GetAnimation("swim_idle").LoopMode = Animation.LoopModeEnum.Linear;
        body.Play(player.Classes.Self.Swims ? "swim_idle" : "idle", 0.25f);
    }

    public void Release()
    {
        if (!GodotObject.IsInstanceValid(_player)) return;
        foreach (var node in _alive) node.ProcessMode = Node.ProcessModeEnum.Inherit;
        _player.ProcessMode = Node.ProcessModeEnum.Inherit;
        _player.Cinematic(false);
        _player.Camera.Camera.MakeCurrent();
    }
}
