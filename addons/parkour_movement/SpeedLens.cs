using Godot;

namespace ParkourMovement;

// Full-screen fisheye for a sense of speed. ParkourCamera adds one and drives Amount; it draws over the world and under the HUD.
public partial class SpeedLens : CanvasLayer
{
    public float Amount { get; private set; }   // 0 = off; how much the middle bulges

    private ShaderMaterial _material;

    private const string Code = @"
shader_type canvas_item;
uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear;
uniform float amount = 0.0;
void fragment() {
    vec2 c = SCREEN_UV - 0.5;
    float r2 = dot(c, c) * 2.0; // 1 in the corners, which stay put, so nothing outside the screen is needed
    COLOR = vec4(textureLod(screen, 0.5 + c * (1.0 - amount * (1.0 - r2)), 0.0).rgb, 1.0);
}";

    public override void _Ready()
    {
        Layer = 0;
        _material = new ShaderMaterial { Shader = new Shader { Code = Code } };
        var rect = new ColorRect { Material = _material, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(rect);
        rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Set(0f);
    }

    public void Set(float amount)
    {
        Amount = amount;
        Visible = amount > 0.002f;
        _material.SetShaderParameter("amount", amount);
    }
}
