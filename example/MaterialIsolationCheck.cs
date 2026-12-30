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

    private static float GetFlowSpeed(ShaderMaterial material)
    {
        return material.GetShaderParameter("flow_speed").AsSingle();
    }

    public override async void _Ready()
    {
        var riverA = new RiverManager { Name = "RiverA" };
        AddChild(riverA);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        riverA.ShaderSettings.Material.SetShaderParameter("flow_speed", 3.0f);
        var sourceMeshBeforeDuplicate = GetMesh(riverA);
        var sourceMaterialBeforeDuplicate = GetMeshMaterial(riverA);
        var sourceSettingsMaterialBeforeDuplicate = riverA.ShaderSettings.Material;
        Check(sourceMaterialBeforeDuplicate != null && sourceMaterialBeforeDuplicate == sourceSettingsMaterialBeforeDuplicate,
            "Source river starts with a consistent mesh/settings material");

        var riverB = (RiverManager)riverA.Duplicate();
        riverB.Name = "RiverB";
        AddChild(riverB);

        var duplicateMeshImmediate = GetMesh(riverB);
        var duplicateMaterialImmediate = GetMeshMaterial(riverB);
        Check(GetMesh(riverA) == sourceMeshBeforeDuplicate
            && GetMeshMaterial(riverA) == sourceMaterialBeforeDuplicate
            && riverA.ShaderSettings.Material == sourceSettingsMaterialBeforeDuplicate,
            "Duplicating a river does not replace source mesh/material references immediately");
        Check(duplicateMeshImmediate != null && duplicateMeshImmediate != sourceMeshBeforeDuplicate,
            "Duplicate gets an independent mesh immediately when entering the tree");
        Check(duplicateMaterialImmediate != null && duplicateMaterialImmediate != sourceMaterialBeforeDuplicate,
            "Duplicate gets an independent surface material immediately when entering the tree");
        Check(riverA.ShaderSettings != riverB.ShaderSettings,
            "Duplicated RiverManager owns an independent ShaderSettings resource");

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var materialA = GetMeshMaterial(riverA);
        var materialB = GetMeshMaterial(riverB);
        Check(GetMesh(riverA) == sourceMeshBeforeDuplicate
            && materialA == sourceMaterialBeforeDuplicate
            && riverA.ShaderSettings.Material == sourceSettingsMaterialBeforeDuplicate,
            "Source mesh/material references remain unchanged after the duplicate's deferred rebuild");
        Check(materialA != null && materialB != null && materialA != materialB,
            "Duplicated rivers use independent surface materials after rebuild");
        Check(GetMesh(riverA) != GetMesh(riverB),
            "Duplicated rivers use independent mesh resources after rebuild");
        Check(Mathf.IsEqualApprox(GetFlowSpeed(materialB), 3.0f),
            "Duplicated river keeps the shader parameters of the source river");

        riverB.ShaderSettings.Material.SetShaderParameter("flow_speed", 7.0f);
        Check(Mathf.IsEqualApprox(GetFlowSpeed(materialA), 3.0f),
            "Editing the duplicate's material does not change the source river");
        Check(Mathf.IsEqualApprox(GetFlowSpeed(materialB), 7.0f)
            && Mathf.IsEqualApprox(GetFlowSpeed(riverB.ShaderSettings.Material), 7.0f),
            "Editing the duplicate's material updates the duplicate surface and settings");

        var customShader = new Shader
        {
            Code = "shader_type spatial; uniform float flow_speed = 1.0;"
        };
        var customMaterial = new ShaderMaterial { Shader = customShader };
        customMaterial.SetShaderParameter("flow_speed", 5.0f);
        riverA.ShaderSettings.Material = customMaterial;
        riverA.UpdateMesh();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var sourceMeshBeforeCustomDuplicate = GetMesh(riverA);
        Check(riverA.ShaderSettings.Material == customMaterial && GetMeshMaterial(riverA) == customMaterial,
            "Source river settings and surface both use the assigned custom material");

        var riverC = (RiverManager)riverA.Duplicate();
        riverC.Name = "RiverC";
        AddChild(riverC);
        var materialCImmediate = GetMeshMaterial(riverC);
        Check(GetMesh(riverA) == sourceMeshBeforeCustomDuplicate
            && GetMeshMaterial(riverA) == customMaterial
            && riverA.ShaderSettings.Material == customMaterial,
            "Duplicating a custom-material river leaves source settings and surface untouched");
        Check(materialCImmediate != null && materialCImmediate != customMaterial && materialCImmediate.Shader == customShader,
            "Custom material is preserved and copied to the duplicated river immediately");
        Check(materialCImmediate != null && Mathf.IsEqualApprox(GetFlowSpeed(materialCImmediate), 5.0f),
            "Copied custom material keeps the initial custom shader parameters");

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var materialC = GetMeshMaterial(riverC);
        Check(materialC != null && materialC != customMaterial && materialC.Shader == customShader
            && riverC.ShaderSettings.Material == materialC,
            "Custom material remains isolated on the duplicate after its deferred rebuild");
        materialC?.SetShaderParameter("flow_speed", 9.0f);
        Check(Mathf.IsEqualApprox(GetFlowSpeed(customMaterial), 5.0f)
            && riverA.ShaderSettings.Material == customMaterial
            && GetMeshMaterial(riverA) == customMaterial,
            "Editing a copied custom material does not change the source material or settings");
        Check(materialC != null && Mathf.IsEqualApprox(GetFlowSpeed(materialC), 9.0f)
            && Mathf.IsEqualApprox(GetFlowSpeed(riverC.ShaderSettings.Material), 9.0f),
            "Editing a copied custom material updates the duplicate surface and settings");

        GD.Print(_failures == 0 ? "WATERWAYS_MATERIAL_ISOLATION_PASS" : $"WATERWAYS_MATERIAL_ISOLATION_FAIL: {_failures}");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}
