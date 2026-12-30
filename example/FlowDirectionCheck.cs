using Godot;
using System.Threading.Tasks;

namespace Bakneko.Waterways;

/// <summary>
/// Headless regression check for flow direction accuracy on curved rivers.
/// Covers sharp bends, smooth C-shaped curves, alternating smooth Bezier bends,
/// near-endpoint queries, and the default 0.25 as well as legacy 5.0 bake intervals.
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

    private static Curve3D CreateRightAngleCurve()
    {
        var curve = new Curve3D();
        curve.AddPoint(new Vector3(0, 0, 0));
        curve.AddPoint(new Vector3(0, 0, 10));
        curve.AddPoint(new Vector3(10, 0, 10));
        return curve;
    }

    private static Curve3D CreateCCurve()
    {
        var curve = new Curve3D
        {
            BakeInterval = 0.5f
        };
        curve.AddPoint(new Vector3(0, 0, -3), Vector3.Zero, new Vector3(3.5f, 0, 0));
        curve.AddPoint(new Vector3(0, 0, 3), new Vector3(3.5f, 0, 0), Vector3.Zero);
        return curve;
    }

    private static Curve3D CreateAlternatingBendCurve()
    {
        var points = new[]
        {
            new Vector3(0, 0, 0),
            new Vector3(5, 0, 3),
            new Vector3(-5, 0, 6),
            new Vector3(5, 0, 9),
            new Vector3(-5, 0, 12),
            new Vector3(0, 0, 15)
        };

        var curve = new Curve3D
        {
            BakeInterval = 0.5f
        };
        for (var i = 0; i < points.Length; i++)
        {
            var previous = points[Mathf.Max(i - 1, 0)];
            var next = points[Mathf.Min(i + 1, points.Length - 1)];
            var tangent = (next - previous).Normalized();
            curve.AddPoint(points[i], -tangent * 2.0f, tangent * 2.0f);
        }

        return curve;
    }

    private async Task<RiverManager> CreateRiver(Curve3D curve, float flowBakeInterval, string name)
    {
        var river = new RiverManager { Name = name };
        river.Curve = curve;
        var widths = new Godot.Collections.Array<float>();
        for (var i = 0; i < curve.PointCount; i++)
        {
            widths.Add(2.0f);
        }
        river.PointWidths = widths;

        var floatSystem = new RiverFloatSystem
        {
            Name = $"{name}FloatSystem",
            DefaultHeight = -999.0f,
            FlowBakeInterval = flowBakeInterval
        };
        river.AddChild(floatSystem);
        AddChild(river);

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        river.UpdateMesh();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        return river;
    }

    private static RiverFloatSystem GetFloatSystem(RiverManager river)
    {
        return river.GetChild<RiverFloatSystem>(0);
    }

    private static Vector3 GetReferenceTangent(Curve3D curve, float offset, float length)
    {
        var start = curve.SampleBaked(Mathf.Max(0.0f, offset - 0.02f));
        var end = curve.SampleBaked(Mathf.Min(length, offset + 0.02f));
        return (end - start).Normalized();
    }

    private void CheckAccuracy(RiverManager river, float maxAllowedDegrees, string label)
    {
        var floatSystem = GetFloatSystem(river);
        var length = river.Curve.GetBakedLength();
        var maxAngle = 0.0f;
        var unitLengthOk = true;
        var nonZeroOk = true;
        for (var i = 1; i < 60; i++)
        {
            var offset = length * i / 60.0f;
            var point = river.Curve.SampleBaked(offset);
            var tangent = GetReferenceTangent(river.Curve, offset, length);
            var flow = floatSystem.GetWaterFlowDirection(river.ToGlobal(point));

            unitLengthOk &= Mathf.Abs(flow.Length() - 1.0f) < 0.01f;
            nonZeroOk &= flow.Length() > 0.9f;
            maxAngle = Mathf.Max(maxAngle, Mathf.RadToDeg(flow.AngleTo(tangent)));
        }

        Check(unitLengthOk, $"{label}: returns normalized vectors at 59 measurement points");
        Check(nonZeroOk, $"{label}: returns non-zero vectors through the whole curve");
        Check(maxAngle < maxAllowedDegrees,
            $"{label}: follows curve tangent at 59 measurement points (max error {maxAngle:F2} deg)");
    }

    private void CheckNearEndpoints(RiverManager river, float minimumForwardDot, string label)
    {
        var floatSystem = GetFloatSystem(river);
        var length = river.Curve.GetBakedLength();
        var offsets = new[]
        {
            0.0f,
            0.001f,
            0.01f,
            0.05f,
            length - 0.05f,
            length - 0.01f,
            length - 0.001f,
            length
        };

        var normalized = true;
        var forward = true;
        foreach (var rawOffset in offsets)
        {
            var offset = Mathf.Clamp(rawOffset, 0.0f, length);
            var point = river.Curve.SampleBaked(offset);
            var tangent = GetReferenceTangent(river.Curve, offset, length);
            var flow = floatSystem.GetWaterFlowDirection(river.ToGlobal(point));

            normalized &= Mathf.Abs(flow.Length() - 1.0f) < 0.01f;
            forward &= flow.Dot(tangent) > minimumForwardDot;
        }

        Check(normalized, $"{label}: returns normalized vectors near start and end");
        Check(forward, $"{label}: start/end queries point forward (dot > {minimumForwardDot:F2})");
    }

    public override async void _Ready()
    {
        var rightAngleRiver = await CreateRiver(CreateRightAngleCurve(), 0.25f, "RightAngleRiver");
        CheckAccuracy(rightAngleRiver, 2.0f, "Right-angle bend");
        Check(GetFloatSystem(rightAngleRiver).GetWaterFlowDirection(rightAngleRiver.ToGlobal(new Vector3(0, 0, 10))).Dot(Vector3.Back) < 0.8f,
            "Flow direction at the bend is not stuck on the incoming straight segment");

        var cRiver = await CreateRiver(CreateCCurve(), 0.25f, "CRiver");
        CheckAccuracy(cRiver, 3.0f, "C-shaped smooth Bezier");
        CheckNearEndpoints(cRiver, 0.25f, "C-shaped smooth Bezier (0.25)");

        var cLegacyRiver = await CreateRiver(CreateCCurve(), 5.0f, "CLegacyRiver");
        CheckNearEndpoints(cLegacyRiver, 0.25f, "C-shaped smooth Bezier (legacy 5.0)");

        var alternatingRiver = await CreateRiver(CreateAlternatingBendCurve(), 0.25f, "AlternatingRiver");
        CheckAccuracy(alternatingRiver, 6.5f, "Five-segment alternating Bezier (0.25)");
        CheckNearEndpoints(alternatingRiver, 0.25f, "Five-segment alternating Bezier (0.25)");

        var alternatingLegacyRiver = await CreateRiver(CreateAlternatingBendCurve(), 5.0f, "AlternatingLegacyRiver");
        CheckNearEndpoints(alternatingLegacyRiver, 0.25f, "Five-segment alternating Bezier (legacy 5.0)");

        GD.Print(_failures == 0 ? "WATERWAYS_FLOW_DIRECTION_PASS" : $"WATERWAYS_FLOW_DIRECTION_FAIL: {_failures}");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}
