using Godot;
using System;
using System.Linq;

namespace Bakneko.Waterways;

/// <summary>Forward+ regression for the built-in river shader. Run with a rendering device.</summary>
public partial class WaterDetailCheck : Node
{
    private int _failures;

    private void Check(bool ok, string message)
    {
        GD.Print((ok ? "PASS: " : "FAIL: ") + message);
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        if (DisplayServer.GetName() == "headless")
        {
            GD.PushError("WaterDetailCheck requires a rendering device.");
            GetTree().Quit(1);
            return;
        }

        var settings = new RiverShaderSettings();
        var water = settings.Material;
        Check(settings.GetPropertyList().Any(p => p["name"].AsString() == "mat_flow_calm_creek"),
            "Water exposes Calm Creek in the inspector");
        Check(!water.GetShaderParameter("flow_calm_creek").AsBool(), "Existing Water starts in standard mode");
        settings.Set("mat_flow_calm_creek", true);
        Check(water.GetShaderParameter("flow_calm_creek").AsBool(), "Inspector switch updates Water");
        var custom = new RiverShaderSettings { MatCustomShader = new Shader { Code = "shader_type spatial;" } };
        Check(!custom.GetPropertyList().Any(p => p["name"].AsString() == "mat_flow_calm_creek"),
            "Custom does not acquire the Water preset");

        // Instrument a private copy. Known main/detail samples isolate the actual distance
        // branch, normal mix and foam multiplier from image filtering and lighting.
        string code = water.Shader.Code;
        code = code.Replace("render_mode depth_draw_always", "render_mode unshaded, depth_draw_always")
            .Replace("vec2 water_norFBM = water.rg;", "water = vec3(0.0, 0.0, 0.5); vec2 water_norFBM = water.rg;")
            .Replace("water_norFBM = mix(", "waterx2 = vec3(1.0); water_norFBM = mix(");
        code = code.Insert(code.LastIndexOf('}'), """
            ALBEDO = vec3(water_norFBM.r, water_foamFBM, combined_foam);
            EMISSION = vec3(0.0);
            ALPHA = 1.0;
            """);
        water.Shader = new Shader { Code = code };
        water.SetShaderParameter("flow_direction", Vector2.Zero);
        var flow = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
        flow.Fill(Colors.White);
        water.SetShaderParameter("i_flowmap", ImageTexture.CreateFromImage(flow));
        var viewport = new SubViewport
        {
            Size = new Vector2I(64, 64), OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always
        };
        AddChild(viewport);
        var camera = new Camera3D { Current = true };
        viewport.AddChild(camera);
        var surface = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(400, 400) }, MaterialOverride = water
        };
        viewport.AddChild(surface);
        foreach (var projection in new[] { Camera3D.ProjectionType.Perspective, Camera3D.ProjectionType.Orthogonal })
        {
            camera.Projection = projection;
            foreach (var (distance, limit, fade, calm, mapped, foam) in new[]
            {
                (5f, 50f, 1f, false, true, 0f), (35f, 50f, 1f, true, false, 2f),
                (45f, 50f, 7f / 27f, false, true, 0f), (50f, 50f, 0f, true, false, 0f),
                (80f, 50f, 0f, false, true, 0f), (5f, 5f, 0f, false, true, 0f),
                (140f, 200f, 1f, true, true, 2f), (200f, 200f, 0f, true, false, 0f)
            })
            {
                settings.LodLod0Distance = limit;
                water.SetShaderParameter("flow_calm_creek", calm);
                water.SetShaderParameter("i_valid_flowmap", mapped);
                water.SetShaderParameter("foam_amount", foam);
                surface.Position = Vector3.Forward * distance;
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var frame = viewport.GetTexture().GetImage();
                float weight = calm && !mapped ? 0.12f : 0.35f;
                bool Matches(Color pixel) => Math.Abs(pixel.R - weight * fade) < 0.012f
                    && Math.Abs(pixel.G - 0.5f * (1f + fade)) < 0.012f
                    && Math.Abs(pixel.B - (foam > 0f && mapped ? 1f : 0f)) < 0.001f;
                var center = frame.GetPixel(32, 32).SrgbToLinear();
                var edge = frame.GetPixel(60, 32).SrgbToLinear();
                Check(Matches(center) && Matches(edge),
                    $"{projection} {distance}/{limit} m, calm={calm}, flowmap={mapped}, foam={foam}, center={center}, edge={edge}");
            }
        }
        GD.Print(_failures == 0 ? "WATERWAYS_DETAIL_PASS" : $"WATERWAYS_DETAIL_FAIL: {_failures}");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}
