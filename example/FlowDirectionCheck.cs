using Godot;

namespace Bakneko.Waterways;

/// <summary>
/// Headless regression check for flow direction accuracy on curved rivers.
/// Run: godot --headless --path . res://addons/godot-waterways/example/flow_direction_check.tscn
/// </summary>
public partial class FlowDirectionCheck : Node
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

    public override async void _Ready()
    {
        var river = new RiverManager { Name = "FlowCheckRiver" };
        var curve = new Curve3D();
        curve.AddPoint(new Vector3(0, 0, 0));
        curve.AddPoint(new Vector3(0, 0, 10));
        curve.AddPoint(new Vector3(10, 0, 10));
        river.Curve = curve;
        river.PointWidths = new Godot.Collections.Array<float> { 2.0f, 2.0f, 2.0f };

        var floatSystem = new RiverFloatSystem
        {
            Name = "FlowCheckFloatSystem",
            DefaultHeight = -999.0f
        };
        river.AddChild(floatSystem);
        AddChild(river);

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        river.UpdateMesh();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        var length = river.Curve.GetBakedLength();
        var maxAngle = 0.0f;
        var unitLengthOk = true;
        for (var i = 1; i < 40; i++)
        {
            var offset = length * i / 40.0f;
            var point = river.Curve.SampleBaked(offset);
            var tangent = (river.Curve.SampleBaked(Mathf.Min(length, offset + 0.02f))
                - river.Curve.SampleBaked(Mathf.Max(0.0f, offset - 0.02f))).Normalized();
            var flow = floatSystem.GetWaterFlowDirection(river.ToGlobal(point));

            unitLengthOk &= Mathf.Abs(flow.Length() - 1.0f) < 0.01f;
            maxAngle = Mathf.Max(maxAngle, Mathf.RadToDeg(flow.AngleTo(tangent)));
        }

        Check(unitLengthOk, "GetWaterFlowDirection returns normalized vectors");
        Check(maxAngle < 2.0f, $"Flow direction follows curve tangent (max error {maxAngle:F2} deg)");
        Check(floatSystem.GetWaterFlowDirection(river.ToGlobal(river.Curve.SampleBaked(10.0f))).Dot(Vector3.Back) < 0.8f,
            "Flow direction at the bend is not stuck on the incoming straight segment");

        GD.Print(_failures == 0 ? "WATERWAYS_FLOW_DIRECTION_PASS" : $"WATERWAYS_FLOW_DIRECTION_FAIL: {_failures}");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}
