using System;
using System.Linq;
using Godot;

// The closet: which body the player has, and its clothes. Open it at the wardrobe in the hall or from the pause menu.
// Every pick is put on at once, here on a turning figure and on the player, and kept for the next run.
public partial class Closet : CanvasLayer
{
    public static readonly Vector3 Spot = new(-5f, 0f, -4.2f);
    public DemoPlayer Player { get; init; }
    public OptionButton Body { get; private set; }
    public OptionButton Clothes { get; private set; }
    public OptionButton Tops { get; private set; }
    public OptionButton Leggings { get; private set; }

    private Node3D _turning, _person, _dog;
    private bool _wasPaused, _leaving;
    private Input.MouseModeEnum _mouse;

    public static Closet Open(DemoPlayer player)
    {
        var root = player.GetTree().Root;
        if (root.GetNodeOrNull<Closet>("Closet") is { } on) return on;
        var closet = new Closet { Name = "Closet", Player = player, Layer = 60, ProcessMode = ProcessModeEnum.Always };
        root.AddChild(closet);
        return closet;
    }

    // The thing itself, its doors open and clothes on the rail. Its front is +Z
    public static void Build(Node3D parent, DemoPlayer player)
    {
        var wardrobe = new Node3D { Name = "Wardrobe", Position = Spot, Rotation = new(0f, Mathf.Atan2(-Spot.X, -Spot.Z), 0f) };
        parent.AddChild(wardrobe);
        void Board(Vector3 at, Vector3 size, bool dark = false, float turn = 0f) => YardSign.Box(wardrobe, at, size, dark ? YardSign.WoodDark : YardSign.Wood).RotationDegrees = new(0f, turn, 0f);
        Board(new(0f, 1.1f, -0.29f), new(1.4f, 2.2f, 0.04f), true);
        foreach (float side in new[] { -1f, 1f })
        {
            Board(new(side * 0.7f, 1.1f, 0f), new(0.05f, 2.2f, 0.62f));
            Board(new(side * 0.97f, 1.1f, 0.51f), new(0.7f, 2.1f, 0.04f), false, side * -50f);
        }
        foreach (float y in new[] { 0.06f, 2.17f }) Board(new(0f, y, 0f), new(1.45f, 0.1f, 0.66f));
        Board(new(0f, 1.95f, 0f), new(1.36f, 0.04f, 0.04f), true);
        for (int i = 0; i < 6; i++)
            YardSign.Box(wardrobe, new(-0.5f + i * 0.2f, i % 2 == 0 ? 1.5f : 1.35f, 0f), new(0.07f, i % 2 == 0 ? 0.8f : 1.1f, 0.4f), Outfits.Tops[1 + i].Color);
        var solid = new StaticBody3D { Position = Vector3.Up * 1.1f };
        solid.SetMeta("surface", "wood");
        solid.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(1.45f, 2.2f, 0.66f) } });
        wardrobe.AddChild(solid);
        wardrobe.AddChild(new Interactable { Name = "Use", Position = Vector3.Back * 0.4f, AnchorHeight = 1.6f, Called = "The closet", Prompt = () => "Open the closet", Act = () => Open(player) });
    }

    public override void _Ready()
    {
        PauseMenu.UsePad();
        (_wasPaused, _mouse) = (GetTree().Paused, Input.MouseMode);
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        var back = new ColorRect { Color = new(0.05f, 0.06f, 0.08f, 0.98f) };
        AddChild(back);
        back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var list = new VBoxContainer();
        AddChild(list);
        (list.AnchorLeft, list.AnchorTop, list.AnchorRight, list.AnchorBottom) = (0.06f, 0.12f, 0.5f, 0.9f);
        list.AddThemeConstantOverride("separation", 14);
        var title = new Label { Text = "Closet" };
        title.AddThemeFontSizeOverride("font_size", 34);
        list.AddChild(title);

        OptionButton Row(string name, string[] names, int now, Action<int> set)
        {
            var row = new HBoxContainer();
            row.AddChild(new Label { Text = name, CustomMinimumSize = new(130f, 40f), VerticalAlignment = VerticalAlignment.Center });
            var choice = new OptionButton { Name = name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            foreach (var each in names) choice.AddItem(each);
            choice.Select(now);
            choice.ItemSelected += i => { set((int)i); Player.Dress(); OptionsStore.Save("closet." + name.ToLowerInvariant()); Show(); };
            row.AddChild(choice);
            list.AddChild(row);
            return choice;
        }
        Body = Row("Body", DemoPlayer.Bodies, Player.Body, i => Player.Body = i);
        Clothes = Row("Outfit", Outfits.Names, (int)Player.Worn, i => Player.Outfit = (Outfit)i);
        Tops = Row("Top", [.. Outfits.Tops.Select(t => t.Name)], Player.Top, i => Player.Top = i);
        Leggings = Row("Leggings", [.. Outfits.Leggings.Select(t => t.Name)], Player.Leggings, i => Player.Leggings = i);
        var done = new Button { Name = "Done", Text = "Done", CustomMinimumSize = new(0f, 44f) };
        done.Pressed += () => _leaving = true;
        list.AddChild(done);

        var frame = new SubViewportContainer { Stretch = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(frame);
        (frame.AnchorLeft, frame.AnchorTop, frame.AnchorRight, frame.AnchorBottom) = (0.54f, 0.04f, 0.98f, 0.96f);
        var room = new SubViewport { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X };
        frame.AddChild(room);
        room.AddChild(new WorldEnvironment { Environment = new() { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new(0.13f, 0.15f, 0.19f), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new(0.8f, 0.85f, 1f), AmbientLightEnergy = 0.5f } });
        room.AddChild(new DirectionalLight3D { RotationDegrees = new(-35f, 30f, 0f), LightEnergy = 1.1f });
        room.AddChild(new Camera3D { Position = new(0f, 0.95f, 4.2f), Fov = 28f });
        room.AddChild(_turning = new Node3D());
        _turning.AddChild(_person = GD.Load<PackedScene>(Outfits.Rig).Instantiate<Node3D>());
        _person.Scale = Vector3.One * (Player.VisualHeight / Player.ModelHeight);
        _turning.AddChild(_dog = GD.Load<PackedScene>("res://demo/chapter1/company/dog.glb").Instantiate<Node3D>());
        _dog.Scale = Vector3.One * 0.5f;
        foreach (var model in new[] { _person, _dog })
        {
            var clips = (AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0];
            clips.GetAnimation("idle").LoopMode = Animation.LoopModeEnum.Linear;
            clips.Play("idle");
        }
        Show();
        Body.GrabFocus();
        MenuSounds.Hear(this);
    }

    private new void Show()
    {
        (_person.Visible, _dog.Visible) = (!Player.PlayAsDog, Player.PlayAsDog);
        // Only what is this one's own
        for (int i = 0; i < Clothes.ItemCount; i++) Clothes.SetItemDisabled(i, !Outfits.Of(Player.Person).Contains((Outfit)i));
        Clothes.Select((int)Player.Worn);
        Leggings.SetItemText(0, Player.Person == Person.Kori ? Outfits.Leggings[0].Name : "Her own");
        Outfits.Wear(_person, Player.Worn, Player.Top, Player.Leggings, Player.Classes.Kit?.Definition.Shirt);
        Clothes.Disabled = Tops.Disabled = Player.PlayAsDog;
        Leggings.Disabled = Player.PlayAsDog || Player.Worn == Outfit.LabCoat;
    }

    public override void _Process(double delta)
    {
        float turn = Input.GetAxis("look_left", "look_right");
        _turning.RotateY((Mathf.Abs(turn) > 0.2f ? turn * 3f : 0.5f) * (float)delta);
        // On letting go, so the game doesn't take the press
        if (_leaving && !Input.IsActionPressed("ui_cancel") && !Input.IsActionPressed("ui_accept") && !Input.IsActionPressed("pause")) QueueFree();
    }

    public override void _Input(InputEvent e)
    {
        if (!e.IsActionPressed("ui_cancel") && !e.IsActionPressed("pause")) return;
        if (new[] { Body, Clothes, Tops, Leggings }.Any(c => c.GetPopup().Visible)) return;        // that closes the list first
        GetViewport().SetInputAsHandled();
        _leaving = true;
    }

    public override void _ExitTree() => (GetTree().Paused, Input.MouseMode) = (_wasPaused, _mouse);
}
