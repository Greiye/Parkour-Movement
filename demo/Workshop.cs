using System.Linq;
using Godot;
using ParkourMovement;
using WeaponCrafting;

// The crafting bench as a module of the game: what is made here is kept, and can be taken straight to the weapons range.
public partial class Workshop : Node3D
{
    public WeaponBench Bench { get; private set; }

    public override void _Ready()
    {
        AddChild(Bench = new WeaponBench { Name = "Bench", Folder = CraftedWeapons.Folder });
        Bench.AddChild(new BenchPad { Name = "Pad", Bench = Bench, NameOf = PadButtons.Name });
        foreach (var file in WeaponBench.Newest(Bench.Folder, CraftedWeapons.Most).Reverse()) Bench.Load(file);
        Bench.Go(Station.Bench, true);
        Bench.Message = Bench.Weapons.Count == 0 ? "Take a flint flake first: whittling needs something sharp." : "Your weapons are on the shelf.";
        // Kept as soon as it is tied
        Bench.WeaponFinished += _ => { string said = Bench.Message; Bench.Save(Bench.Held); Bench.Message = said; };

        var layer = new CanvasLayer();
        AddChild(layer);
        var row = new HBoxContainer { GrowHorizontal = Control.GrowDirection.Begin };
        layer.AddChild(row);
        row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.Minsize, 14);
        void Add(string text, System.Action act) { var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None }; b.Pressed += act; row.AddChild(b); }
        Add("Fight with it", Fight);
        Add("Main menu", Leave);
    }

    // To the weapons range, with the one in hand here
    public void Fight()
    {
        if (Bench.Held == null) { Bench.Message = "Bind a weapon first."; return; }
        StartMenu.InHand = Bench.Held.Id;
        StartMenu.Go(GetTree(), "weapons");
    }

    public void Leave() => StartMenu.Back(GetTree());

    public override void _UnhandledInput(InputEvent e)
    {
        if (!e.IsActionPressed("ui_cancel") && !e.IsActionPressed("pause")) return;
        if (e is InputEventJoypadButton { ButtonIndex: JoyButton.B }) return;   // undo here
        GetViewport().SetInputAsHandled();
        Leave();
    }

    // Blows on the stump and new edges count
    public override void _ExitTree() { foreach (var w in Bench.Weapons) Bench.Save(w); }
}
