using Godot;
using System.Threading.Tasks;

namespace Bakneko.Waterways;

/// <summary>
/// Headless regression check for RiverCurveHelper.GetClosestPosition:
/// - open curves never hit phantom last-to-first closing segments;
/// - hit curve segment indices match both open and closed geometry (owned curve segment, not straight chord);
/// - explicitly closed curves include their closing segment at the exact index PointCount - 1.
/// Run: godot --headless --path . res://addons/godot-waterways/example/closest_position_check.tscn
/// </summary>
public partial class ClosestPositionCheck : Node
{
    private int _failures;
    private int _totalChecks;
    private Camera3D _camera;

    private void Check(bool condition, string message)
    {
        _totalChecks++;
        GD.Print((condition ? "PASS: " : "FAIL: ") + message);
        if (!condition)
        {
            _failures++;
        }
    }

    private static Curve3D CreateUCurve()
    {
        var curve = new Curve3D { BakeInterval = 0.05f };
        curve.AddPoint(new Vector3(-10, 0, -10), Vector3.Zero, new Vector3(0, 0, 4));
        curve.AddPoint(new Vector3(-10, 0, 10), new Vector3(0, 0, -4), new Vector3(4, 0, 0));
        curve.AddPoint(new Vector3(10, 0, 10), new Vector3(-4, 0, 0), new Vector3(0, 0, -4));
        curve.AddPoint(new Vector3(10, 0, -10), new Vector3(0, 0, 4), Vector3.Zero);
        return curve;
    }

    public override async void _Ready()
    {
        try
        {
            await RunChecks();
        }
        catch (System.Exception ex)
        {
            GD.PrintErr($"ClosestPositionCheck exception: {ex}");
            _failures++;
            GD.Print($"WATERWAYS_CLOSEST_POSITION_FAIL: {_failures} (checks run {_totalChecks})");
            GetTree().Quit(1);
            return;
        }

        GD.Print($"Executed {_totalChecks} Check() assertions with {_failures} failures.");
        GD.Print(_failures == 0 ? $"WATERWAYS_CLOSEST_POSITION_PASS ({_totalChecks} checks)" : $"WATERWAYS_CLOSEST_POSITION_FAIL: {_failures} (checks run {_totalChecks})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task RunChecks()
    {
        var river = new RiverManager { Name = "URiver" };
        river.Curve = CreateUCurve();
        river.PointWidths = new Godot.Collections.Array<float> { 1.5f, 1.5f, 1.5f, 1.5f };
        AddChild(river);

        _camera = new Camera3D { Position = new Vector3(0, 60, 0), Current = true };
        AddChild(_camera);
        _camera.LookAt(Vector3.Zero, Vector3.Forward);

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        // 1. Points on the non-existent straight chord between end and start of the open U-curve.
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
            var screenPoint = _camera.UnprojectPosition(river.ToGlobal(target));
            var (segment, bakedPoint) = RiverCurveHelper.GetClosestPosition(river, _camera, screenPoint);
            var hit = segment != -1 || bakedPoint != null;
            if (hit)
            {
                phantomHits++;
            }

            Check(!hit, $"Open curve never hits closing chord point {target} (segment={segment}, bakedPoint={(bakedPoint.HasValue ? bakedPoint.Value.ToString() : "null")})");
        }

        Check(phantomHits == 0, $"Zero phantom chord hits across {chordTargets.Length} open-mouth queries (got {phantomHits})");

        // 2. Real on-curve targets return the exact expected curve segment indices (0, 0, 1, 2).
        var realTargets = new (Vector3 localPos, int expectedSegment)[]
        {
            (new Vector3(-10, 0, -4), 0),
            (new Vector3(-10, 0, 4), 0),
            (new Vector3(0, 0, 10), 1),
            (new Vector3(10, 0, 0), 2)
        };

        foreach (var (localPos, expectedSegment) in realTargets)
        {
            var screenPoint = _camera.UnprojectPosition(river.ToGlobal(localPos));
            var (segment, bakedPoint) = RiverCurveHelper.GetClosestPosition(river, _camera, screenPoint);
            Check(segment == expectedSegment && bakedPoint.HasValue && bakedPoint.Value.DistanceTo(localPos) < 0.05f,
                $"Real open-curve point {localPos} maps to exact segment {expectedSegment} (got segment={segment}, bakedPoint={(bakedPoint.HasValue ? bakedPoint.Value.ToString() : "null")})");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        // 3. Explicitly Closed=true U-curve: the closing chord midpoint maps to exact closing segment index PointCount - 1.
        river.Curve.Closed = true;
        river.Curve.BakeInterval = 0.05f;
        _ = river.Curve.GetBakedPoints();
        {
            var targetLocal = new Vector3(0, 0, -10);
            var closedScreen = _camera.UnprojectPosition(river.ToGlobal(targetLocal));
            var (closedSegment, closedBaked) = RiverCurveHelper.GetClosestPosition(river, _camera, closedScreen);
            Check(closedSegment == river.Curve.PointCount - 1 && closedBaked.HasValue && closedBaked.Value.DistanceTo(targetLocal) < 0.1f,
                $"Explicitly closed U-curve hits closing chord at exact index {river.Curve.PointCount - 1} (segment={closedSegment}, bakedPoint={closedBaked})");
        }

        // 4. Non-origin closed 3-point curve with curved closing segment (wrap index safety + exact closing segment).
        var bentCurve = new Curve3D { BakeInterval = 0.05f, Closed = true };
        bentCurve.AddPoint(new Vector3(40, 0, -4), new Vector3(-8, 0, -2), new Vector3(0, 0, 6));
        bentCurve.AddPoint(new Vector3(62, 0, 14), new Vector3(0, 0, -7), new Vector3(0, 0, 7));
        bentCurve.AddPoint(new Vector3(28, 0, 22), new Vector3(-8, 0, 5), new Vector3(9, 0, -4));
        bentCurve.Closed = true;

        var bentRiver = CreateRiver("ClosedBentRiver", new Vector3(100, 0, 50), bentCurve);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var offsetEnd = bentCurve.GetClosestOffset(bentCurve.GetPointPosition(bentCurve.PointCount - 1));
        var midOffset = (offsetEnd + bentCurve.GetBakedLength()) * 0.5f;
        var midLocal = bentCurve.SampleBaked(midOffset);
        SetCameraAbove(midLocal, bentRiver, new Vector3(0, 50, 3));
        var (bentSegment, bentBaked) = RiverCurveHelper.GetClosestPosition(bentRiver, _camera, _camera.UnprojectPosition(bentRiver.ToGlobal(midLocal)));

        Check(bentSegment == bentCurve.PointCount - 1,
            $"Non-origin closed 3-point curve returns exact closing segment index {bentCurve.PointCount - 1} (got {bentSegment})");
        Check(bentBaked.HasValue && bentBaked.Value.DistanceTo(midLocal) < 0.1f && bentBaked.Value.DistanceTo(Vector3.Zero) > 10.0f,
            $"Non-origin closed 3-point curve returns point on closing curve segment, not bogus local origin chord (got {(bentBaked.HasValue ? bentBaked.Value.ToString() : "null")})");

        // 5. Arc segment vs straight chord mismatch (curved segment bows away from its chord):
        //    Closed triangle P0=(0,0,0), P1=(10,0,0), P2=(10,0,10) with closing curve P2->P0 bowed via out/in (0,0,-5) so
        //    Sample(2, 0.5) == (5, 0, 1.25). Closest straight control chord to that point is segment 0, NOT segment 2!
        var arcCurve = new Curve3D { BakeInterval = 0.05f, Closed = true };
        arcCurve.AddPoint(new Vector3(0, 0, 0), new Vector3(0, 0, -5), new Vector3(5, 0, 0));
        arcCurve.AddPoint(new Vector3(10, 0, 0), new Vector3(-5, 0, 0), new Vector3(0, 0, 5));
        arcCurve.AddPoint(new Vector3(10, 0, 10), new Vector3(0, 0, -5), new Vector3(0, 0, -5));
        arcCurve.Closed = true;

        var expectedLocalHit = new Vector3(5, 0, 1.25f);
        Check(arcCurve.Sample(2, 0.5f).DistanceTo(expectedLocalHit) < 0.001f,
            $"Test geometry sanity: Sample(2, 0.5) equals (5, 0, 1.25) (got {arcCurve.Sample(2, 0.5f)})");

        var arcRiver = CreateRiver("ArcChordRiver", new Vector3(50, 0, 20), arcCurve);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var arcTargetGlobal = arcRiver.ToGlobal(expectedLocalHit);
        SetCameraAbove(expectedLocalHit, arcRiver, new Vector3(0, 40, 0));
        var arcScreen = _camera.UnprojectPosition(arcTargetGlobal);
        var (arcSegment, arcBaked) = RiverCurveHelper.GetClosestPosition(arcRiver, _camera, arcScreen);
        GD.Print($"  curve-vs-chord result: segment={arcSegment} (expected 2), bakedPoint={arcBaked}");

        Check(arcSegment == 2,
            $"Curve-vs-chord bowed point (5,0,1.25) belongs to curve segment 2, not nearest chord segment 0 (got segment={arcSegment})");
        Check(arcBaked.HasValue && arcBaked.Value.DistanceTo(expectedLocalHit) < 0.05f,
            $"Curve-vs-chord query returns baked curve point near (5,0,1.25) (got {(arcBaked.HasValue ? arcBaked.Value.ToString() : "null")})");

        // 6. Control point spatially overlapping an earlier segment (all handles zero -> piecewise linear segments):
        //    P3 = (5,0,0) lies at the midpoint of segment P0->P1 yet is on topology segment index 3's start.
        //    Any method that maps a control point back by spatial GetClosestOffset(controlPointPos) gets offset 5.0 for P3
        //    instead of ~31.18, scrambling controlOffsets to [0, 10, 20, 5, ~41.18]. Clicking midpoint (7.5, 0, 5)
        //    of segment 2 (P2->P3) must return segment == 2 (Add inserts at segment + 1 = 3).
        var polyCurve = new Curve3D { BakeInterval = 0.05f };
        polyCurve.AddPoint(new Vector3(0, 0, 0));
        polyCurve.AddPoint(new Vector3(10, 0, 0));
        polyCurve.AddPoint(new Vector3(10, 0, 10));
        polyCurve.AddPoint(new Vector3(5, 0, 0));
        polyCurve.AddPoint(new Vector3(5, 0, -10));
        // Handles stay Vector3.Zero for piecewise-linear topology.

        var polyRiver = CreateRiver("OverlappingControlPointRiver", new Vector3(30, 0, 40), polyCurve);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var misleadingOffset = polyCurve.GetClosestOffset(polyCurve.GetPointPosition(3));
        var targetLocalPoly = new Vector3(7.5f, 0, 5.0f);
        SetCameraAbove(targetLocalPoly, polyRiver, new Vector3(0, 45, 0));
        var polyScreen = _camera.UnprojectPosition(polyRiver.ToGlobal(targetLocalPoly));
        var (polySegment, polyBaked) = RiverCurveHelper.GetClosestPosition(polyRiver, _camera, polyScreen);
        GD.Print($"  topology-overlap Codex counterexample: spatial GetClosestOffset(P3)={misleadingOffset:F3} (topology offset should be ~31.18), returned segment={polySegment}, bakedPoint={polyBaked}");

        Check(polySegment == 2,
            $"Codex overlapping control point example returns exact curve segment 2 for (7.5,0,5) (got segment={polySegment})");
        Check(polyBaked.HasValue && polyBaked.Value.DistanceTo(targetLocalPoly) < 0.05f,
            $"Codex overlapping control point example baked point stays within 0.05 of (7.5,0,5) (got {(polyBaked.HasValue ? polyBaked.Value.ToString() : "null")})");
    }

    private void SetCameraAbove(Vector3 localTarget, RiverManager targetRiver, Vector3 worldOffset)
    {
        var targetGlobal = targetRiver.ToGlobal(localTarget);
        _camera.Position = targetGlobal + worldOffset;
        _camera.LookAt(targetGlobal, Vector3.Forward);
    }

    private RiverManager CreateRiver(string name, Vector3 position, Curve3D curve)
    {
        var river = new RiverManager
        {
            Name = name,
            Position = position,
            Curve = curve,
            PointWidths = new Godot.Collections.Array<float>()
        };
        for (var i = 0; i < curve.PointCount; i++)
        {
            river.PointWidths.Add(1.5f);
        }

        AddChild(river);
        return river;
    }
}
