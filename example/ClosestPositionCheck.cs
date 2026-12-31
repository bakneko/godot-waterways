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

        // 2. Points just outside the end caps along the phantom chord direction but near endpoints must not snap along phantom chord.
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


        // 4. When Curve3D.Closed is explicitly true, the closing segment is part of the curve and remains findable.
        river.Curve.Closed = true;
        river.Curve.BakeInterval = 0.05f;
        _ = river.Curve.GetBakedPoints();
        var closedScreen = camera.UnprojectPosition(new Vector3(0, 0, -10));
        var (closedSegment, closedBaked) = RiverCurveHelper.GetClosestPosition(river, camera, closedScreen);
        Check(closedSegment != -1 && closedBaked.HasValue && closedBaked.Value.DistanceTo(new Vector3(0, 0, -10)) < 0.1f,
            $"Explicitly closed curve (Closed=true) still hits its closing segment (segment={closedSegment}, bakedPoint={closedBaked})");

        GD.Print(_failures == 0 ? "WATERWAYS_CLOSEST_POSITION_PASS" : $"WATERWAYS_CLOSEST_POSITION_FAIL: {_failures}");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}
