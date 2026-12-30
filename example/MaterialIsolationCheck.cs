using Godot;

namespace Bakneko.Waterways;

/// <summary>
/// Headless regression check for shader material isolation after duplicating a RiverManager.
/// Run: godot --headless --path . res://addons/godot-waterways/example/material_isolation_check.tscn
/// </summary>
public partial class MaterialIsolationCheck : Node
{
    private int _failures;

    private void Check(bool condition, string message)
    {
        GD.Print((condition ? "PASS: " : "FAIL: ") + message);
        if (!condition)
        {
            _failures++;
        }
    }

    private static ShaderMaterial GetMeshMaterial(RiverManager river)
    {
        foreach (var child in river.GetChildren())
        {
            if (child is MeshInstance3D meshInstance)
            {
                return meshInstance.Mesh?.SurfaceGetMaterial(0) as ShaderMaterial;
            }
        }

        return null;
    }

    private static Mesh GetMesh(RiverManager river)
    {
        foreach (var child in river.GetChildren())
        {
            if (child is MeshInstance3D meshInstance)
            {
                return meshInstance.Mesh;
            }
        }

        return null;
    }

    public override async void _Ready()
    {
        var riverA = new RiverManager { Name = "RiverA" };
        AddChild(riverA);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        riverA.ShaderSettings.Material.SetShaderParameter("flow_speed", 3.0f);

        var riverB = (RiverManager)riverA.Duplicate();
        riverB.Name = "RiverB";
        AddChild(riverB);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var materialA = GetMeshMaterial(riverA);
        var materialB = GetMeshMaterial(riverB);
        Check(riverA.ShaderSettings != riverB.ShaderSettings, "Duplicated RiverManager owns an independent ShaderSettings resource");
        Check(materialA != null && materialB != null && materialA != materialB, "Duplicated rivers use independent surface materials");
        Check(GetMesh(riverA) != GetMesh(riverB), "Duplicated rivers use independent mesh resources");
        Check(Mathf.IsEqualApprox(materialB.GetShaderParameter("flow_speed").AsSingle(), 3.0f),
            "Duplicated river keeps the shader parameters of the source river");

        riverB.ShaderSettings.Material.SetShaderParameter("flow_speed", 7.0f);
        Check(Mathf.IsEqualApprox(materialA.GetShaderParameter("flow_speed").AsSingle(), 3.0f),
            "Editing the duplicate's material does not change the source river");
        Check(Mathf.IsEqualApprox(materialB.GetShaderParameter("flow_speed").AsSingle(), 7.0f),
            "Editing the duplicate's material updates the duplicate");

        var customShader = new Shader
        {
            Code = "shader_type spatial; uniform float flow_speed = 1.0;"
        };
        var customMaterial = new ShaderMaterial { Shader = customShader };
        customMaterial.SetShaderParameter("flow_speed", 5.0f);
        riverA.ShaderSettings.Material = customMaterial;

        var riverC = (RiverManager)riverA.Duplicate();
        riverC.Name = "RiverC";
        AddChild(riverC);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var materialC = GetMeshMaterial(riverC);
        Check(materialC != null && materialC != customMaterial && materialC.Shader == customShader,
            "Custom material is preserved and copied to the duplicated river");
        materialC?.SetShaderParameter("flow_speed", 9.0f);
        Check(Mathf.IsEqualApprox(customMaterial.GetShaderParameter("flow_speed").AsSingle(), 5.0f),
            "Editing a copied custom material does not change the source material");

        GD.Print(_failures == 0 ? "WATERWAYS_MATERIAL_ISOLATION_PASS" : $"WATERWAYS_MATERIAL_ISOLATION_FAIL: {_failures}");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}
