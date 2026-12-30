using Godot;

namespace Bakneko.Waterways;

[Tool]
public partial class RiverFloatSystem : Node3D
{
    public const string PluginNodeAlias = nameof(RiverFloatSystem);
    public const string PluginBaseAlias = nameof(Node3D);
    public const string ScriptPath = "river/RiverFloatSystem.cs";
    public const string IconPath = "float.svg";

    private Curve3D _bakedCurve;
    private RiverManager _riverManager;
    private StaticBody3D _riverBody;
    private RayCast3D _rayCast;
    private const float FlowTangentSampleDistance = 0.05f;

    [Export] public float MaxDepth { get; set; } = 25;
    [Export] public float DefaultHeight { get; set; } = 0;
    [Export(PropertyHint.Range, "0.05,5.0,0.05")] public float FlowBakeInterval { get; set; } = 0.25f;
    [Export(PropertyHint.Layers3DPhysics)] public uint FloatLayer { get; set; } = 256;

    #region Util

    private StaticBody3D GenerateCollisionBody()
    {
        var mesh = _riverManager.GetMeshCopy();
        mesh.CreateTrimeshCollision();
        var body = mesh.GetChild<StaticBody3D>(0);
        body.CollisionMask = 0;
        body.CollisionLayer = FloatLayer;

        mesh.RemoveChild(body);
        mesh.QueueFree();

        return body;
    }

    private RayCast3D GenerateRayCast()
    {
        return new RayCast3D
        {
            TargetPosition = new Vector3(0, -MaxDepth, 0),
            CollisionMask = FloatLayer,
            Enabled = false
        };
    }

    private Curve3D GenerateCurve()
    {
        var curve = (Curve3D) _riverManager.Curve.Duplicate();
        curve.BakeInterval = Mathf.Max(0.01f, FlowBakeInterval);
        return curve;
    }

    private bool TryGetRiverCollision(RayCast3D rayCast, Vector3 from, out float height)
    {
        rayCast.GlobalPosition = from;
        rayCast.ForceRaycastUpdate();
        var collider = rayCast.GetCollider();

        if (collider == _riverBody)
        {
            height = rayCast.GetCollisionPoint().Y;
            return true;
        }

        height = DefaultHeight;
        return false;
    }

    private void GenerateFloatSystem()
    {
        if (_riverBody != null)
        {
            _riverBody.QueueFree();
            _rayCast.QueueFree();
        }

        AddChild(_riverBody = GenerateCollisionBody());
        AddChild(_rayCast = GenerateRayCast());
        _bakedCurve = GenerateCurve();
    }

    private Vector3 GetGlobalFlowDirection(Vector3 localPosition)
    {
        var curve = _riverManager.Curve;
        var curveLength = curve.GetBakedLength();
        if (curveLength <= Mathf.Epsilon)
        {
            return Vector3.Zero;
        }

        // Sample the curve tangent around the closest point instead of using the
        // chord direction of one coarsely baked segment, which is inaccurate at bends.
        var offset = _bakedCurve.GetClosestOffset(localPosition);
        var sampleDistance = Mathf.Min(FlowTangentSampleDistance, curveLength * 0.5f);
        var startOffset = Mathf.Max(0.0f, offset - sampleDistance);
        var endOffset = Mathf.Min(curveLength, offset + sampleDistance);
        if (Mathf.IsEqualApprox(startOffset, endOffset))
        {
            return Vector3.Zero;
        }

        var startPoint = _riverManager.ToGlobal(curve.SampleBaked(startOffset));
        var endPoint = _riverManager.ToGlobal(curve.SampleBaked(endOffset));
        return (endPoint - startPoint).Normalized();
    }

    #endregion

    public override string[] _GetConfigurationWarnings()
    {
        if (GetParentOrNull<RiverManager>() == null)
        {
            return [WaterwaysText.Format(
                "{0} 必须是 {1} 的子节点。",
                "{0} must be a child of {1}.",
                nameof(RiverFloatSystem),
                nameof(RiverManager))];
        }

        return [];
    }

    public override void _Ready()
    {
        if (Engine.IsEditorHint())
        {
            return;
        }

        _riverManager = GetParentOrNull<RiverManager>();

        if (_riverManager != null)
        {
            _riverManager.MeshUpdated += GenerateFloatSystem;
        }
    }

    /// <summary> Returns global height of the River collision from the given point. In case no water is found at the given point, the DefaultHeight is returned. </summary>
    public float GetWaterHeight(Vector3 globalPosition)
    {
        if (_riverBody == null)
        {
            return DefaultHeight;
        }

        var checkPosition = globalPosition + new Vector3(0, MaxDepth, 0);

        if (TryGetRiverCollision(_rayCast, checkPosition, out var height))
        {
            return height;
        }

        return DefaultHeight;
    }

    /// <summary> Returns direction (in global transform) to the next river point from the given global position. </summary>
    public Vector3 GetWaterFlowDirection(Vector3 globalPosition)
    {
        // no river or not enough info for interpolation
        if (_riverManager == null || _riverManager.Curve.PointCount < 2 || _bakedCurve == null)
        {
            return Vector3.Zero;
        }

        return GetGlobalFlowDirection(_riverManager.ToLocal(globalPosition));
    }
}
