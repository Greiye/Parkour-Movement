using Godot;

// A small yard to climb in: steps, a chest-high block, a wall to pull up on, and a tower with two ledges.
public partial class ClimbingOnly : Node3D
{
    public override void _Ready()
    {
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50f, 35f, 0f), ShadowEnabled = true });
        AddChild(new WorldEnvironment { Environment = new Environment { BackgroundMode = Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() } } });
        Box(new(40f, 1f, 40f), new(0f, -0.5f, 0f), 0.4f);
        for (int i = 0; i < 6; i++) Box(new(2.5f, 0.2f * (i + 1), 0.4f), new(-6f, 0.1f * (i + 1), -4f - 0.4f * i), 0.6f);
        Box(new(3f, 1.2f, 3f), new(-1.5f, 0.6f, -7f), 0.65f);
        Box(new(4f, 2.6f, 3f), new(3.5f, 1.3f, -7f), 0.7f);
        // The tower: each ledge sticks out far enough to hang from, and the next is a jump up from it
        Box(new(5f, 6f, 3f), new(10f, 3f, -8f), 0.5f);
        Box(new(5f, 0.25f, 0.25f), new(10f, 2.8f, -6.4f), 0.75f);
        Box(new(5f, 0.25f, 0.25f), new(10f, 4.3f, -6.4f), 0.75f);
        AddChild(new ClimbingOnlyPlayer { Name = "Player", Position = new Vector3(0f, 0.1f, 2f) });
    }

    private void Box(Vector3 size, Vector3 at, float grey) => AddChild(new CsgBox3D
    {
        Size = size, Position = at, UseCollision = true, Material = new StandardMaterial3D { AlbedoColor = new Color(grey, grey, grey * 1.05f) },
    });
}
