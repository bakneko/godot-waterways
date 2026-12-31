using Godot;

namespace Bakneko.Waterways;

/// <summary>
/// Unit-style regression checks for RiverCurveHelper.FindClosestParameterOnSegment (internal pure helper).
/// Run on refactored branch via: godot --headless --path . res://addons/godot-waterways/example/segment_parameter_check.tscn
/// </summary>
public partial class SegmentParameterCheck : Node
{
    private int _totalChecks;
    private int _failures;

    private void Check(bool condition, string message)
    {
        _totalChecks++;
        GD.Print((condition ? "PASS: " : "FAIL: ") + message);
        if (!condition) _failures++;
    }

    public override void _Ready()
    {
        // 1. Straight segment parameter endpoints u = 0 and u = 1 distinguished precisely.
        Curve3D straight = new Curve3D();
        straight.AddPoint(new Vector3(-10, 0, 0), Vector3.Zero, Vector3.Zero);
        straight.AddPoint(new Vector3(10, 0, 0), Vector3.Zero, Vector3.Zero);

        float uStart = RiverCurveHelper.FindClosestParameterOnSegment(straight, 0, new Vector3(-10, 0, 0), out float minSqStart);
        Check(System.MathF.Abs(uStart - 0.0f) < 0.001f && minSqStart < 0.001f, $"Start endpoint point returns u near 0 (got u={uStart:F6}, minSq={minSqStart:F6})");

        float uEnd = RiverCurveHelper.FindClosestParameterOnSegment(straight, 0, new Vector3(10, 0, 0), out float minSqEnd);
        Check(System.MathF.Abs(uEnd - 1.0f) < 0.001f && minSqEnd < 0.001f, $"End endpoint point returns u near 1 (got u={uEnd:F6}, minSq={minSqEnd:F6})");

        float uHalf = RiverCurveHelper.FindClosestParameterOnSegment(straight, 0, new Vector3(0, 0, 0), out float minSqHalf);
        Check(System.MathF.Abs(uHalf - 0.5f) < 0.002f && minSqHalf < 0.001f, $"Straight midpoint returns u near 0.5 (got u={uHalf:F6}, minSq={minSqHalf:F6})");

        // 2. Bowed Bezier segment: point generated at known uKnown = 0.37 must recover that parameter and near-zero distance.
        Curve3D bend = new Curve3D { BakeInterval = 0.1f };
        bend.AddPoint(new Vector3(0, 1, 0), new Vector3(0, -2, 6), new Vector3(7, 2, 4));
        bend.AddPoint(new Vector3(12, 3, 2), new Vector3(-5, 0, -5), Vector3.Zero);
        Vector3 targetBendPoint = bend.Sample(0, 0.37f);
        float uBend = RiverCurveHelper.FindClosestParameterOnSegment(bend, 0, targetBendPoint, out float minSqBend);
        float recoveredPointOffset = bend.Sample(0, uBend).DistanceTo(targetBendPoint);
        Check(System.MathF.Abs(uBend - 0.37f) < 0.001f && minSqBend < 0.001f && recoveredPointOffset < 0.001f,
            $"Curved segment point at known u=0.37 recovers u={uBend:F6} (within 0.001, golden-section precision) and recomputed point near target ({recoveredPointOffset:F6})");

        // Off-curve probe point (moved perpendicular off min point) still yields a point on curve and minSq consistent with curve.Sample(u).
        Vector3 offTarget = targetBendPoint + new Vector3(0, 2.5f, -1.0f);
        float uShift = RiverCurveHelper.FindClosestParameterOnSegment(bend, 0, offTarget, out float minSqShift);
        float actualSqAtReturnedU = bend.Sample(0, uShift).DistanceSquaredTo(offTarget);
        Check(System.MathF.Abs(minSqShift - actualSqAtReturnedU) <= Mathf.Max(0.01f, actualSqAtReturnedU * 0.05f) && uShift >= 0f && uShift <= 1f,
            $"Off-curve query returns parameter u in [0,1] whose point matches reported minSqDist (u={uShift:F5}, minSq={minSqShift:F5})");

        // 3. Non-finite inputs must return u = 0 with positive-infinity minSqDist and never throw or propagate NaN.
        Vector3[] badPoints =
        {
            new Vector3(float.NaN, 0, 0),
            new Vector3(0, float.PositiveInfinity, 0),
            new Vector3(float.NegativeInfinity, 0, 0)
        };
        foreach (Vector3 badPt in badPoints)
        {
            float uBad = RiverCurveHelper.FindClosestParameterOnSegment(straight, 0, badPt, out float minSqBad);
            Check(uBad == 0.0f && float.IsPositiveInfinity(minSqBad), $"Non-finite point input returns u=0 and minSqDist=+Infinity (got u={uBad}, minSq={minSqBad})");
        }

        // 4. Curve containing non-finite generated Sample positions must not yield finite-success minSqDist (returns +Infinity or skips non-finite samples).
        Curve3D nanHandleCurve = new Curve3D();
        nanHandleCurve.AddPoint(new Vector3(0, 0, 0), Vector3.Zero, new Vector3(2, 0, 2));
        nanHandleCurve.AddPoint(new Vector3(10, 0, 0), new Vector3(0, 0, -2), new Vector3(2, 0, 2));
        nanHandleCurve.AddPoint(new Vector3(float.NaN, 0, 0), Vector3.Zero, Vector3.Zero);
        float uNanCurveSeg0 = RiverCurveHelper.FindClosestParameterOnSegment(nanHandleCurve, 0, new Vector3(5.0f, 0, 1.0f), out float minSqNanSeg0);
        Check(float.IsFinite(uNanCurveSeg0) && float.IsFinite(minSqNanSeg0), $"Segment 0 (finite endpoints/handles) remains unaffected by NaN on later point P2 (u={uNanCurveSeg0}, minSq={minSqNanSeg0})");
        float uNanCurveSeg1 = RiverCurveHelper.FindClosestParameterOnSegment(nanHandleCurve, 1, new Vector3(11.0f, 0, 0), out float minSqNanSeg1);
        Check(uNanCurveSeg1 == 0.0f && float.IsPositiveInfinity(minSqNanSeg1),
            $"Segment 1 (P1->P2 contains NaN control point) has all non-finite samples filtered and returns u=0 with minSqDist=+Infinity (got u={uNanCurveSeg1}, minSq={minSqNanSeg1})");

        GD.Print($"SEGMENT_PARAMETER_COUNTS totalChecks={_totalChecks} fail={_failures}");
        bool ok = _failures == 0;
        GD.Print(ok ? "WATERWAYS_SEGMENT_PARAMETER_PASS" : $"WATERWAYS_SEGMENT_PARAMETER_FAIL ({_failures})");
        GetTree().Quit(ok ? 0 : 1);
    }
}
