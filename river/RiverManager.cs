using Godot;

namespace Bakneko.Waterways;

[Tool]
public partial class RiverManager : BaseMeshGenerator
{
    public const string PluginBaseAlias = nameof(Node3D);
    public const string PluginNodeAlias = nameof(RiverManager);
    public const string ScriptPath = "river/RiverManager.cs";
    public const string IconPath = "river.svg";

    #region Export Propertie

    private RiverShaderSettings _shaderSettings;
    [Export] public RiverShaderSettings ShaderSettings
    {
        get => _shaderSettings;
        set
        {
            _shaderSettings = value;

            if (_shaderSettings == null)
            {
                _shaderSettings = new RiverShaderSettings(CurrentShaderMaterial);
                _shaderSettings.CallDeferred(RiverShaderSettings.MethodName.SetDefaultProperties);
            }

            CallDeferred(BaseMeshGenerator.MethodName.UpdateMesh);
        }
    }

    #endregion

    protected override ShaderMaterial CurrentShaderMaterial
    {
        get
        {
            return ShaderSettings?.Material ?? base.CurrentShaderMaterial;
        }
        set
        {
            if (ShaderSettings != null)
            {
                ShaderSettings.Material = value;
            }

            base.CurrentShaderMaterial = value;
        }
    }

    protected override void HandleMeshDuplication()
    {
        var material = CurrentShaderMaterial;
        ShaderSettings = ShaderSettings.Duplicate() as RiverShaderSettings;
        // ShaderSettings.Duplicate() rebuilds Material through its default constructor;
        // keep the original custom material that was assigned from outside.
        _shaderSettings.Material = material;
    }

    public override void _Ready()
    {
        if (ShaderSettings == null)
        {
            ShaderSettings = new RiverShaderSettings();
            ShaderSettings.SetDefaultProperties();
        }

        base._Ready();
        ShaderSettings.Material = CurrentShaderMaterial;
    }
}
