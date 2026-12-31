using Godot;
using System.Threading.Tasks;

namespace Bakneko.Waterways;

/// <summary>
/// Headless regression check for RiverCurveHelper.GetClosestPosition on open (non-closed) curves:
/// must never hit phantom closing segments connecting the last point back to the first point,
/// while still finding real curve segments normally.
/// Run: godot --headless --path . res://addons/godot-waterways/example/closest_position_check.tscn
/// </summary>
public partial class ClosestPositionCheck : Node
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

    private static Curve3D CreateUCurve()
    {
        var curve = new Curve3D { BakeInterval = 0.05f };
        // U-shape open along z = -10: start (-10,0,-10), down left leg, across bottom z = 10, up right leg to end (10,0,-10).
        curve.AddPoint(new Vector3(-10, 0, -10), Vector3.Zero, new Vector3(0, 0, 4));
        curve.AddPoint(new Vector3(-10, 0, 10), new Vector3(0, 0, -4), new Vector3(4, 0, 0));
        curve.AddPoint(new Vector3(10, 0, 10), new Vector3(-4, 0, 0), new Vector3(0, 0, -4));
        curve.AddPoint(new Vector3(10, 0, -10), new Vector3(0, 0, 4), Vector3.Zero);
        return curve;
    }

    public override async void _Ready()
    {
        var river = new RiverManager { Name = "URiver" };
        river.Curve = CreateUCurve();
        river.PointWidths = new Godot.Collections.Array<float> { 1.5f, 1.5f, 1.5f, 1.5f };
        AddChild(river);

        var camera = new Camera3D { Position = new Vector3(0, 60, 0), Current = true };
        AddChild(camera);
        camera.LookAt(Vector3.Zero, Vector3.Forward);

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        // 1. Points strictly on the straight chord between end and start (the mouth of the U, empty water).
        // Before fix, the last baked segment wraps from the end back to the start so these rays "hit" the phantom chord.
        var chordTargets = new[]
        {
            new Vector3(0, 0, -10),
            new Vector3(-5, 0, -10),
            new Vector3(5, 0, -10),
            new Vector3(-8, 0, -10)
        };

        var phantomHits = 0;
        foreach (var target in chordTargets)
        {
            var screenPoint = camera.UnprojectPosition(target);
            var (segment, bakedPoint) = RiverCurveHelper.GetClosestPosition(river, camera, screenPoint);
            var hit = segment != -1 || bakedPoint != null;
            if (hit)
            {
                phantomHits++;
                GD.Print($"  phantom hit at {target}: segment={segment}, bakedPoint={bakedPoint}");
            }

            Check(!hit, $"No hit on open-curve closing chord point {target} (segment={segment}, bakedPoint={(bakedPoint.HasValue ? bakedPoint.Value.ToString() : "null")})");
        }

        Check(phantomHits == 0, $"Zero phantom chord hits for {chordTargets.Length} open-mouth queries (got {phantomHits})");

        // 3. Real curve segments still produce hits on the curve and valid segment indices in [0, PointCount - 2].
        var realTargets = new[]
        {
            new Vector3(-10, 0, -4),
            new Vector3(-10, 0, 4),
            new Vector3(0, 0, 10),
            new Vector3(10, 0, 0)
        };

        var maxRealOffset = 0.0f;
        var allRealHit = true;
        var allSegmentsValid = true;
        foreach (var target in realTargets)
        {
            var screenPoint = camera.UnprojectPosition(target);
            var (segment, bakedPoint) = RiverCurveHelper.GetClosestPosition(river, camera, screenPoint);
            allRealHit &= segment >= 0 && segment <= river.Curve.PointCount - 2 && bakedPoint.HasValue;
            allSegmentsValid &= segment >= 0 && segment <= river.Curve.PointCount - 2;
            if (bakedPoint.HasValue)
            {
                maxRealOffset = Mathf.Max(maxRealOffset, bakedPoint.Value.DistanceTo(target));
            }

            GD.Print($"  real target {target}: segment={segment}, bakedPoint={bakedPoint}");
        }

        Check(allRealHit, "All 4 on-curve queries return a baked point and a valid segment index");
        Check(allSegmentsValid, $"Segment indices are within [0, PointCount - 2] = [0, {river.Curve.PointCount - 2}] (no closing segment index)");
        Check(maxRealOffset < 0.1f, $"Closest positions on real curve segments lie on the curve (max offset {maxRealOffset:F4}m)");


        // 4. When Curve3D.Closed is explicitly true, the closing segment is part of the curve and remains findable
        //    under its exact closing segment index (curve.PointCount - 1).
        river.Curve.Closed = true;
        river.Curve.BakeInterval = 0.05f;
        _ = river.Curve.GetBakedPoints();
        var closedScreen = camera.UnprojectPosition(new Vector3(0, 0, -10));
        var (closedSegment, closedBaked) = RiverCurveHelper.GetClosestPosition(river, camera, closedScreen);
        Check(closedSegment == river.Curve.PointCount - 1 && closedBaked.HasValue && closedBaked.Value.DistanceTo(new Vector3(0, 0, -10)) < 0.1f,
            $"Explicitly closed U-curve hits closing segment at exact index {river.Curve.PointCount - 1} (segment={closedSegment}, bakedPoint={closedBaked})");

        // 5. Closed 3-point curve on a non-origin river with a curved closing segment (non-degenerate in/out handles).
        //    An out-of-range GetPointPosition(PointCount) returns local Vector3.Zero and turns the control-polygon closing
        //    chord (P2 -> P0) into a bogus diagonal (P2 -> origin) far from the closing curve, corrupting closestSegment.
        var closedCurve = new Curve3D
        {
            BakeInterval = 0.05f,
            Closed = true
        };
        // AddPoint(position, in, out): point 0 has non-zero in handle pulling the closing curve sideways toward -X.
        closedCurve.AddPoint(new Vector3(40, 0, -4), new Vector3(-8, 0, -2), new Vector3(0, 0, 6));
        closedCurve.AddPoint(new Vector3(62, 0, 14), new Vector3(0, 0, -7), new Vector3(0, 0, 7));
        closedCurve.AddPoint(new Vector3(28, 0, 22), new Vector3(-8, 0, 5), new Vector3(9, 0, -4));
        closedCurve.Closed = true;

        var closedRiver = new RiverManager
        {
            Name = "ClosedBentRiver",
            Position = new Vector3(100, 0, 50),
            Curve = closedCurve,
            PointWidths = new Godot.Collections.Array<float> { 1.5f, 1.5f, 1.5f }
        };
        AddChild(closedRiver);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var offsetP2 = closedCurve.GetClosestOffset(closedCurve.GetPointPosition(closedCurve.PointCount - 1));
        var midOffset = (offsetP2 + closedCurve.GetBakedLength()) * 0.5f;
        var midLocal = closedCurve.SampleBaked(midOffset);
        var camTargetLocal = midLocal;
        var camAboveLocal = midLocal + new Vector3(0, 50, 2);

        // Shoot camera ray from above/outside the closing curve segment straight through its mid-point:
        // if p2 wraps onto local origin (0,0,0), the bogus long segment never matches the real closing segment.
        camera.Position = closedRiver.ToGlobal(camAboveLocal);
        camera.LookAt(closedRiver.ToGlobal(camTargetLocal), Vector3.Forward);

        var bentScreen = camera.UnprojectPosition(closedRiver.ToGlobal(camTargetLocal));
        var (bentSegment, bentBaked) = RiverCurveHelper.GetClosestPosition(closedRiver, camera, bentScreen);
        var expectedClosedSegment = closedCurve.PointCount - 1;

        GD.Print($"  closed curve info: PointCount={closedCurve.PointCount}, BakedLen={closedCurve.GetBakedPoints().Length}, midLocal={midLocal}");
        GD.Print($"  closed query: segment={bentSegment} (expected {expectedClosedSegment}), bakedPoint={bentBaked} (expected near {midLocal})");

        Check(bentSegment == expectedClosedSegment,
            $"Non-origin closed 3-point curve closing segment query returns exact segment index {expectedClosedSegment} (got {bentSegment})");
        Check(bentBaked.HasValue && bentBaked.Value.DistanceTo(midLocal) < 0.1f && bentBaked.Value.DistanceTo(Vector3.Zero) > 10.0f,
            $"Closed 3-point curve closing segment query returns point on closing segment, not along bogus origin chord (got {(bentBaked.HasValue ? bentBaked.Value.ToString() : "null")}, expected {midLocal})");

        GD.Print(_failures == 0 ? "WATERWAYS_CLOSEST_POSITION_PASS" : $"WATERWAYS_CLOSEST_POSITION_FAIL: {_failures}");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}
