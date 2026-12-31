using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Bakneko.Waterways;

/// <summary>
/// Headless regression check for cross-section half-width interpolation along the curve,
/// especially exact coverage of the start and end control-point PointWidths values.
/// PointWidths is documented as the half-width at each control point.
/// Run: godot --headless --path . res://addons/godot-waterways/example/width_endpoint_check.tscn
/// </summary>
public partial class WidthEndpointCheck : Node
{
    private const int StepLengthDivs = 4;
    private const int StepWidthDivs = 6;

    private int _failures;
    private int _totalChecks;

    private void Check(bool condition, string message)
    {
        _totalChecks++;
        GD.Print((condition ? "PASS: " : "FAIL: ") + message);
        if (!condition)
        {
            _failures++;
        }
    }

    /// <summary>Measures half-width of cross-section ring ringIndex / totalRings by projecting that ring's vertices onto its right vector.</summary>
    private static float MeasureRingHalfWidth(Mesh mesh, Curve3D curve, int ringIndex, int totalRings)
    {
        var length = curve.GetBakedLength();
        const float smoothness = 0.5f;
        var t = ringIndex / (float)totalRings;
        var backwardPos = curve.SampleBaked(Mathf.Max(0.0f, (ringIndex - smoothness) / totalRings * length));
        var forwardPos = curve.SampleBaked(Mathf.Min(length, (ringIndex + smoothness) / totalRings * length));
        var forward = (forwardPos - backwardPos).Normalized();
        var right = forward.Cross(Vector3.Up).Normalized();
        var center = curve.SampleBaked(t * length);

        var arrays = mesh.SurfaceGetArrays(0);
        var vertices = (Vector3[])arrays[(int)Mesh.ArrayType.Vertex];

        // Every vertex of ring k lies on the cross-section plane through center with normal = forward.
        var minAlong = float.MaxValue;
        var maxAlong = float.MinValue;
        var count = 0;
        foreach (var vertex in vertices)
        {
            if (Mathf.Abs((vertex - center).Dot(forward)) > 0.003f)
            {
                continue;
            }

            var along = (vertex - center).Dot(right);
            minAlong = Mathf.Min(minAlong, along);
            maxAlong = Mathf.Max(maxAlong, along);
            count++;
        }

        return count >= StepWidthDivs ? (maxAlong - minAlong) * 0.5f : float.NaN;
    }

    private static int ComputeTotalRings(Curve3D curve, IList<float> widths, int stepLengthDivs)
    {
        var average = 0.0f;
        var sum = 0.0;
        foreach (var w in widths)
        {
            sum += w;
        }

        average = (float)(sum / widths.Count);
        var steps = (int)Mathf.Max(1.0f, Mathf.Round((float)(curve.GetBakedLength() / average)));
        return steps * stepLengthDivs;
    }

    private static bool IsAllFinite(Mesh mesh)
    {
        if (mesh == null || mesh.GetSurfaceCount() == 0)
        {
            return false;
        }

        var arrays = mesh.SurfaceGetArrays(0);
        var vertices = (Vector3[])arrays[(int)Mesh.ArrayType.Vertex];
        if (vertices == null || vertices.Length == 0)
        {
            return false;
        }

        foreach (var v in vertices)
        {
            if (!float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<RiverManager> CreateRiver(string name, Curve3D curve, float[] widths)
    {
        var river = new RiverManager { Name = name };
        river.Curve = curve;
        var widthArray = new Godot.Collections.Array<float>();
        foreach (var width in widths)
        {
            widthArray.Add(width);
        }

        river.PointWidths = widthArray;
        river.ShapeStepLengthDivs = StepLengthDivs;
        river.ShapeStepWidthDivs = StepWidthDivs;
        AddChild(river);

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        river.UpdateMesh();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        return river;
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
        try
        {
            await RunChecks();
        }
        catch (System.Exception ex)
        {
            GD.PrintErr($"WidthEndpointCheck exception: {ex}");
            _failures++;
            GD.Print($"WATERWAYS_WIDTH_ENDPOINT_FAIL: {_failures} (checks run {_totalChecks}, aborted after exception)");
            GetTree().Quit(1);
        }
    }

    private async Task RunChecks()
    {
        // 1. Straight river tapering from half-width 1 to half-width 6 over 20m.
        var straight = new Curve3D { BakeInterval = 0.05f };
        // Handles of length L/3 make Bezier parameter t proportional to arc length on a straight segment,
        // so width Lerp by curve parameter also equals Lerp by arc length.
        straight.AddPoint(Vector3.Zero, Vector3.Zero, new Vector3(0, 0, 20.0f / 3.0f));
        straight.AddPoint(new Vector3(0, 0, 20), new Vector3(0, 0, -20.0f / 3.0f), Vector3.Zero);
        var straightRiver = await CreateRiver("StraightRiver", straight, [1.0f, 6.0f]);
        var straightMesh = GetMesh(straightRiver);

        var totalRings = ComputeTotalRings(straight, new[] { 1.0f, 6.0f }, StepLengthDivs);
        var startHalfWidth = MeasureRingHalfWidth(straightMesh, straight, 0, totalRings);
        var endHalfWidth = MeasureRingHalfWidth(straightMesh, straight, totalRings, totalRings);
        Check(Mathf.Abs(startHalfWidth - 1.0f) < 0.01f, $"Tapered river start half-width matches PointWidths[0]=1 (got {startHalfWidth:F4})");
        Check(Mathf.Abs(endHalfWidth - 6.0f) < 0.01f, $"Tapered river end half-width matches PointWidths[1]=6 (got {endHalfWidth:F4})");

        var maxTaperError = 0.0f;
        for (var ring = 0; ring <= totalRings; ring++)
        {
            var measured = MeasureRingHalfWidth(straightMesh, straight, ring, totalRings);
            var expected = Mathf.Lerp(1.0f, 6.0f, ring / (float)totalRings);
            maxTaperError = Mathf.Max(maxTaperError, Mathf.Abs(measured - expected));
        }
        Check(maxTaperError < 0.08f, $"Linear taper is followed across all {totalRings + 1} cross-section rings (max error {maxTaperError:F4})");

        // 2. Multi-point curve with strongly varying widths: exact widths at endpoints and interpolation at interior control points.
        var multi = new Curve3D { BakeInterval = 0.05f };
        multi.AddPoint(new Vector3(0, 0, 0), Vector3.Zero, new Vector3(0, 0, 4));
        multi.AddPoint(new Vector3(4, 0, 12), new Vector3(-2, 0, -4), new Vector3(2, 0, 4));
        multi.AddPoint(new Vector3(0, 0, 24), new Vector3(0, 0, -4), Vector3.Zero);
        var widths = new[] { 0.5f, 3.0f, 7.0f };
        var multiRiver = await CreateRiver("MultiRiver", multi, widths);
        var multiMesh = GetMesh(multiRiver);

        var multiRings = ComputeTotalRings(multi, widths, StepLengthDivs);
        var multiStart = MeasureRingHalfWidth(multiMesh, multi, 0, multiRings);
        var multiEnd = MeasureRingHalfWidth(multiMesh, multi, multiRings, multiRings);
        Check(Mathf.Abs(multiStart - 0.5f) < 0.01f, $"Multi-segment river start half-width matches PointWidths[0]=0.5 (got {multiStart:F4})");
        Check(Mathf.Abs(multiEnd - 7.0f) < 0.01f, $"Multi-segment river end half-width matches PointWidths[2]=7 (got {multiEnd:F4})");

        var midOffset = multi.GetClosestOffset(multi.GetPointPosition(1));
        var midRing = Mathf.RoundToInt(midOffset / multi.GetBakedLength() * multiRings);
        var midHalfWidth = MeasureRingHalfWidth(multiMesh, multi, midRing, multiRings);
        Check(!float.IsNaN(midHalfWidth) && Mathf.Abs(midHalfWidth - 3.0f) < 0.12f,
            $"Cross-section ring nearest interior control point approximates PointWidths[1]=3 (got {midHalfWidth:F4})");

        // 3. Coarse longitudinal subdivision (ShapeStepLengthDivs = 1, the minimum allowed value) amplifies the sampling shift.
        var coarse = new Curve3D { BakeInterval = 0.05f };
        coarse.AddPoint(Vector3.Zero, Vector3.Zero, new Vector3(0, 0, 10.0f));
        coarse.AddPoint(new Vector3(0, 0, 30), new Vector3(0, 0, -10.0f), Vector3.Zero);
        var coarseRiver = new RiverManager
        {
            Name = "CoarseRiver",
            Curve = coarse,
            PointWidths = new Godot.Collections.Array<float> { 0.5f, 9.5f },
            ShapeStepLengthDivs = 1,
            ShapeStepWidthDivs = StepWidthDivs
        };
        AddChild(coarseRiver);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        coarseRiver.UpdateMesh();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var coarseMesh = GetMesh(coarseRiver);
        // length 30, avg half-width 5 -> steps = round(30/5) = 6 rings of coarse mesh
        var coarseRings = ComputeTotalRings(coarse, new[] { 0.5f, 9.5f }, 1);
        var coarseEnd = MeasureRingHalfWidth(coarseMesh, coarse, coarseRings, coarseRings);
        Check(Mathf.Abs(coarseEnd - 9.5f) < 0.01f, $"Coarse subdivision (ShapeStepLengthDivs=1) end half-width matches PointWidths[1]=9.5 (got {coarseEnd:F4})");


        // 4. Defensive inputs: non-positive steps or stepLengthDivs must not produce 0/0 (NaN) positions or widths.
        foreach (var (caseSteps, caseDivs) in new[] { (0, 3), (4, 0) })
        {
            var safeMesh = MeshGeneratorHelper.GenerateCurvePlaneMesh(straight, caseSteps, caseDivs, StepWidthDivs, 0.5f, new[] { 1.0f, 6.0f });
            var finiteOk = IsAllFinite(safeMesh);
            var clampedDivs = Mathf.Max(1, caseDivs);
            var clampedTotalRings = Mathf.Max(1, caseSteps) * clampedDivs;
            var startW = finiteOk ? MeasureRingHalfWidth(safeMesh, straight, 0, clampedTotalRings) : float.NaN;
            var endW = finiteOk ? MeasureRingHalfWidth(safeMesh, straight, clampedTotalRings, clampedTotalRings) : float.NaN;
            Check(finiteOk && Mathf.Abs(startW - 1.0f) < 0.01f && Mathf.Abs(endW - 6.0f) < 0.01f,
                $"Non-positive subdivisions (steps={caseSteps}, stepLengthDivs={caseDivs}) produce finite ring widths without NaN (start={startW:F4}, end={endW:F4})");
        }
        GD.Print($"Executed {_totalChecks} Check() assertions with {_failures} failures.");
        GD.Print(_failures == 0 ? $"WATERWAYS_WIDTH_ENDPOINT_PASS ({_totalChecks} checks)" : $"WATERWAYS_WIDTH_ENDPOINT_FAIL: {_failures} (checks run {_totalChecks})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}
