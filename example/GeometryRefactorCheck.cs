using Godot;
using System.Globalization;
using System.Threading.Tasks;

namespace Bakneko.Waterways;

/// <summary>
/// Cross-version behavior-and-invariant check for the curve geometry refactor.
/// Split self-reported counts into Preserve (expected to pass on both origin/main and refactor branch)
/// and Guard (expected to fail on unrefactored origin/main and pass on refactor branch).
/// Run: godot --headless --path . res://addons/godot-waterways/example/geometry_refactor_check.tscn
/// </summary>
public partial class GeometryRefactorCheck : Node
{
    // 1 mm absorbs camera project/unproject round-trip drift in stretched viewports.
    private const float CurvePinTolerance = 1e-3f;

    private int _totalChecks;
    private int _preserveTotal;
    private int _preserveFails;
    private int _guardTotal;
    private int _guardFails;

    private void CheckPreserve(bool condition, string label)
    {
        _totalChecks++;
        _preserveTotal++;
        GD.Print((condition ? "PRESERVE PASS: " : "PRESERVE FAIL: ") + label);
        if (!condition) _preserveFails++;
    }

    private void CheckGuard(bool condition, string label)
    {
        _totalChecks++;
        _guardTotal++;
        GD.Print((condition ? "GUARD PASS: " : "GUARD FAIL: ") + label);
        if (!condition) _guardFails++;
    }

    public override async void _Ready()
    {
        try
        {
            await RunChecks();
        }
        catch (System.Exception ex)
        {
            GD.PrintErr("GeometryRefactorCheck exception: " + ex);
            _totalChecks++;
            _guardFails++;
            GD.Print("WATERWAYS_GEOMETRY_REFACTOR_FAIL (exception)");
            GetTree().Quit(1);
            return;
        }

        GD.Print($"GEOMETRY_REFACTOR_COUNTS totalChecks={_totalChecks} preserveTotal={_preserveTotal} preserveFails={_preserveFails} guardTotal={_guardTotal} guardFails={_guardFails}");
        GD.Print(_totalChecks > 0 && _preserveFails == 0 && _guardFails == 0 ? "WATERWAYS_GEOMETRY_REFACTOR_PASS" : "WATERWAYS_GEOMETRY_REFACTOR_FAIL");
        GetTree().Quit(_preserveFails == 0 && _guardFails == 0 ? 0 : 1);
    }

    private void CheckNormalMeshParity(string label, Curve3D curve, int steps, int lengthDivs, int widthDivs, float smooth, ulong expectedHash, int expectedVerts)
    {
        var widths = new Godot.Collections.Array<float>() { 2.0f, 3.0f, 1.5f };
        Mesh mesh = MeshGeneratorHelper.GenerateCurvePlaneMesh(curve, steps, lengthDivs, widthDivs, smooth, widths);
        ulong hash = mesh.GetSurfaceCount() == 1 ? ComputeArrayFingerprint(mesh) : 0;
        int verts = mesh.GetSurfaceCount() == 1 ? ((Vector3[])mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex]).Length : -1;
        CheckPreserve(hash == expectedHash && verts == expectedVerts, $"{label} (expected verts={expectedVerts} hash={expectedHash}, got verts={verts} hash={hash})");
    }

    // Same FNV loop shape as baseline capture (slots 0..Count-1 mixing vec3/vec2/float32 components).
    private static ulong ComputeArrayFingerprint(Mesh mesh)
    {
        var arrays = mesh.SurfaceGetArrays(0);
        ulong hash = 14695981039346656037UL;
        for (int slot = 0; slot < arrays.Count; slot++)
        {
            Variant v = arrays[slot];
            if (v.VariantType == Variant.Type.PackedVector3Array)
            {
                Vector3[] vs = (Vector3[])v;
                for (int i = 0; i < vs.Length; i++)
                {
                    hash = MixFloat(hash, vs[i].X);
                    hash = MixFloat(hash, vs[i].Y);
                    hash = MixFloat(hash, vs[i].Z);
                }
            }
            else if (v.VariantType == Variant.Type.PackedVector2Array)
            {
                Vector2[] v2 = (Vector2[])v;
                for (int i = 0; i < v2.Length; i++)
                {
                    hash = MixFloat(hash, v2[i].X);
                    hash = MixFloat(hash, v2[i].Y);
                }
            }
            else if (v.VariantType == Variant.Type.PackedFloat32Array)
            {
                float[] fs = (float[])v;
                for (int i = 0; i < fs.Length; i++) hash = MixFloat(hash, fs[i]);
            }
        }
        return hash;
    }

    private static ulong MixFloat(ulong hash, float value)
    {
        uint bits = unchecked((uint)System.BitConverter.SingleToInt32Bits(value));
        unchecked { return ((hash ^ ((ulong)bits << 32)) * 1099511628211UL); }
    }

    private void CheckCurvePin(RiverManager river, Camera3D cam, Vector3 localQuery, int expectedSegment, Vector3? expectedBp, string label)
    {
        Vector3 world = river.ToGlobal(localQuery);
        Vector2 screen = cam.UnprojectPosition(world);
        var r = RiverCurveHelper.GetClosestPosition(river, cam, screen);

        string expectedText = expectedBp.HasValue ? FormatCurvePin(expectedBp.Value) : "NULL";
        string gotText = r.Item2.HasValue ? FormatCurvePin(r.Item2.Value) : "NULL";
        string errorText;
        bool pointMatches;
        if (expectedBp.HasValue)
        {
            if (r.Item2.HasValue)
            {
                float error = r.Item2.Value.DistanceTo(expectedBp.Value);
                pointMatches = error <= CurvePinTolerance;
                errorText = error.ToString("F6", CultureInfo.InvariantCulture) + "m";
            }
            else
            {
                pointMatches = false;
                errorText = "missing point";
            }
        }
        else
        {
            pointMatches = !r.Item2.HasValue;
            errorText = r.Item2.HasValue ? "unexpected point" : "n/a";
        }

        CheckPreserve(r.Item1 == expectedSegment && pointMatches, $"{label} (expected seg={expectedSegment} bp={expectedText}, got seg={r.Item1} bp={gotText}, error={errorText}, tolerance={CurvePinTolerance.ToString("G", CultureInfo.InvariantCulture)}m)");
    }

    private static string FormatCurvePin(Vector3 point)
    {
        return point.X.ToString("F6", CultureInfo.InvariantCulture) + "," + point.Y.ToString("F6", CultureInfo.InvariantCulture) + "," + point.Z.ToString("F6", CultureInfo.InvariantCulture);
    }

    private static Mesh BuildMesh(Curve3D curve, int steps, int lengthDivs, int widthDivs, float smooth)
    {
        var widths = new Godot.Collections.Array<float>() { 1.5f, 2.8f };
        return MeshGeneratorHelper.GenerateCurvePlaneMesh(curve, steps, lengthDivs, widthDivs, smooth, widths);
    }

    private static bool AllBuffersFinite(Mesh mesh)
    {
        if (mesh == null || mesh.GetSurfaceCount() != 1) return false;
        var arrays = mesh.SurfaceGetArrays(0);
        if (AreNullOrLenZeroArrays(arrays)) return false;
        for (int slot = 0; slot < arrays.Count; slot++)
        {
            Variant v = arrays[slot];
            if (v.VariantType == Variant.Type.PackedVector3Array)
            {
                Vector3[] vs = (Vector3[])v;
                for (int i = 0; i < vs.Length; i++) if (!IsFinite(vs[i])) return false;
            }
            else if (v.VariantType == Variant.Type.PackedVector2Array)
            {
                Vector2[] v2 = (Vector2[])v;
                for (int i = 0; i < v2.Length; i++) if (!IsFinite(v2[i])) return false;
            }
            else if (v.VariantType == Variant.Type.PackedFloat32Array)
            {
                float[] fs = (float[])v;
                for (int i = 0; i < fs.Length; i++) if (!float.IsFinite(fs[i])) return false;
            }
        }
        return true;
    }

    // Return true only if UV array exists and is inside [0,1] horizontally (geometry UVs range 0..1 per cross-section).
    private static bool HasNonBrokenUv(Mesh mesh)
    {
        if (mesh == null || mesh.GetSurfaceCount() != 1) return false;
        Variant uvEntry = mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.TexUV];
        if (uvEntry.VariantType != Variant.Type.PackedVector2Array) return false;
        Vector2[] uv = (Vector2[])uvEntry;
        if (uv == null || uv.Length == 0) return false;
        for (int i = 0; i < uv.Length; i++)
        {
            if (!IsFinite(uv[i])) return false;
            if (uv[i].X < -0.0001f || uv[i].X > 1.0001f || uv[i].Y < -0.0001f) return false;
        }
        return true;
    }

    private static bool AreNullOrLenZeroArrays(Godot.Collections.Array arrays)
    {
        Variant v3 = arrays[(int)Mesh.ArrayType.Vertex];
        Variant nm = arrays[(int)Mesh.ArrayType.Normal];
        Variant uv = arrays[(int)Mesh.ArrayType.TexUV];
        Variant uv2 = arrays[(int)Mesh.ArrayType.TexUV2];
        Variant tg = arrays[(int)Mesh.ArrayType.Tangent];
        if (v3.VariantType != Variant.Type.PackedVector3Array || nm.VariantType != Variant.Type.PackedVector3Array ||
            uv.VariantType != Variant.Type.PackedVector2Array || uv2.VariantType != Variant.Type.PackedVector2Array ||
            tg.VariantType != Variant.Type.PackedFloat32Array) return true;
        Vector3[] vs = (Vector3[])v3;
        if (vs == null || vs.Length == 0) return true;
        Vector3[] ns = (Vector3[])nm;
        Vector2[] uvs = (Vector2[])uv;
        Vector2[] uv2s = (Vector2[])uv2;
        float[] ts = (float[])tg;
        return ns == null || ns.Length != vs.Length ||
               uvs == null || uvs.Length != vs.Length ||
               uv2s == null || uv2s.Length != vs.Length ||
               ts == null || ts.Length != vs.Length * 4;
    }

    private static float MaxVertexDifference(Mesh a, Mesh b)
    {
        if (a == null || b == null || a.GetSurfaceCount() < 1 || b.GetSurfaceCount() < 1) return -1.0f;
        Vector3[] va = (Vector3[])a.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex];
        Vector3[] vb = (Vector3[])b.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex];
        if (va == null || vb == null || va.Length != vb.Length) return -1.0f;
        float maxD = 0.0f;
        for (int i = 0; i < va.Length; i++) maxD = Mathf.Max(maxD, va[i].DistanceTo(vb[i]));
        return maxD;
    }

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static Curve3D CreateTaperCurve()
    {
        var c = new Curve3D { BakeInterval = 0.2f };
        c.AddPoint(new Vector3(0, 0, 0), new Vector3(0, 0, -2), new Vector3(0, 0, 3));
        c.AddPoint(new Vector3(0, 0, 10), new Vector3(-2, 0, -3), new Vector3(3, 0, 2));
        c.AddPoint(new Vector3(8, 0, 20), new Vector3(-3, 0, -3), Vector3.Zero);
        return c;
    }

    private static Curve3D CreateOpenBendCurve()
    {
        var c = new Curve3D { BakeInterval = 0.05f };
        c.AddPoint(new Vector3(-10, 0, -10), Vector3.Zero, new Vector3(0, 0, 4));
        c.AddPoint(new Vector3(-10, 0, 10), new Vector3(0, 0, -4), new Vector3(4, 0, 0));
        c.AddPoint(new Vector3(10, 0, 10), new Vector3(-4, 0, 0), new Vector3(0, 0, -4));
        c.AddPoint(new Vector3(10, 0, -10), new Vector3(0, 0, 4), Vector3.Zero);
        return c;
    }

    private static Curve3D CreateGuardCurve()
    {
        var c = new Curve3D { BakeInterval = 0.1f };
        c.AddPoint(new Vector3(0, 0, 0), new Vector3(0, 0, -2), new Vector3(0, 0, 2));
        c.AddPoint(new Vector3(6, 2, 12), new Vector3(0, -1, -2), Vector3.Zero);
        return c;
    }

    private static Curve3D CreateLineCurve()
    {
        var c = new Curve3D { BakeInterval = 0.1f };
        c.AddPoint(Vector3.Zero, Vector3.Zero, new Vector3(0, 0, 3));
        c.AddPoint(new Vector3(0, 0, 10), new Vector3(0, 0, -3), Vector3.Zero);
        return c;
    }

    private static Godot.Collections.Array<float> WidthsForPointCount(int count)
    {
        var a = new Godot.Collections.Array<float>();
        for (int i = 0; i < count; i++) a.Add(1.5f);
        return a;
    }

    private static Mesh GetRiverChildMesh(RiverManager river)
    {
        foreach (var child in river.GetChildren())
        {
            if (child is MeshInstance3D instance) return instance.Mesh;
        }
        return null;
    }

    private async Task RunChecks()
    {
        // [PRESERVE] Captured directly from origin/main behavior (hashes + vertex counts + curve ray hits).
        Curve3D taper = CreateTaperCurve();
        CheckNormalMeshParity("Tapered bend case1 vertices and all buffers identical to origin/main", taper, 3, 2, 4, 0.5f, 10312506274085810341UL, 144);
        CheckNormalMeshParity("Tapered bend case2 vertices and all buffers identical to origin/main", taper, 4, 3, 5, 0.5f, 7300663483362057445UL, 360);
        CheckNormalMeshParity("Tapered bend case3 vertices and all buffers identical to origin/main", taper, 2, 1, 3, 1.25f, 1810030386962155653UL, 36);

        var cam = new Camera3D { Position = new Vector3(0, 60, 0), Current = true };
        AddChild(cam);
        cam.LookAt(Vector3.Zero, Vector3.Forward);
        var openRiver = new RiverManager { Curve = CreateOpenBendCurve(), PointWidths = WidthsForPointCount(4) };
        AddChild(openRiver);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        CheckCurvePin(openRiver, cam, new Vector3(-10, 0, -4), 0, new Vector3(-10, 0, -4), "Open curve q1 closest point cached pins");
        CheckCurvePin(openRiver, cam, new Vector3(0, 0, 10), 1, new Vector3(0, 0, 10), "Open curve q2 closest point cached pins");
        CheckCurvePin(openRiver, cam, new Vector3(0, 0, -18), -1, null, "Open mouth outside curve retains (-1, null)");
        openRiver.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        // [GUARD] Normalization and non-finite defenses (expected FAIL on origin/main, PASS on refactored).
        Curve3D guardCurve = CreateGuardCurve();

        Mesh zeroWidthDiv = BuildMesh(guardCurve, 3, 2, 0, 0.5f);
        CheckGuard(zeroWidthDiv != null && zeroWidthDiv.GetSurfaceCount() == 1, "stepWidthDivs=0 still yields 1-surface mesh");
        CheckGuard(AllBuffersFinite(zeroWidthDiv), "stepWidthDivs=0 yields all finite vertex/normal/UV/UV2 tangent buffers");
        CheckGuard(HasNonBrokenUv(zeroWidthDiv), "stepWidthDivs=0 yields valid UV u range 0..1 without division by zero");

        Mesh allZeroDiv = BuildMesh(guardCurve, 0, 0, 0, 0.5f);
        CheckGuard(allZeroDiv != null && allZeroDiv.GetSurfaceCount() == 1, "all subdivisions 0 still yield coherent 1-surface mesh");
        CheckGuard(AllBuffersFinite(allZeroDiv), "all subdivisions 0 yield all finite buffers");
        CheckGuard(HasNonBrokenUv(allZeroDiv), "all subdivisions 0 yield valid UV u range 0..1");

        Mesh refMesh = BuildMesh(guardCurve, 4, 3, 5, 0.5f);
        Mesh nanSmooth = BuildMesh(guardCurve, 4, 3, 5, float.NaN);
        float maxDiffNan = MaxVertexDifference(nanSmooth, refMesh);
        CheckGuard(nanSmooth != null && nanSmooth.GetSurfaceCount() == 1 && AllBuffersFinite(nanSmooth) && maxDiffNan == 0.0f, $"smoothness=NaN falls back to default 0.5f mesh (maxVertexDiff={maxDiffNan:F6})");

        Mesh infSmooth = BuildMesh(guardCurve, 4, 3, 5, float.PositiveInfinity);
        float maxDiffInf = MaxVertexDifference(infSmooth, refMesh);
        CheckGuard(infSmooth != null && infSmooth.GetSurfaceCount() == 1 && AllBuffersFinite(infSmooth) && maxDiffInf == 0.0f, $"smoothness=+Infinity falls back to default 0.5f mesh (maxVertexDiff={maxDiffInf:F6})");

        var propRiver = new RiverManager { Curve = CreateLineCurve(), PointWidths = WidthsForPointCount(2) };
        AddChild(propRiver);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        propRiver.ShapeStepLengthDivs = 0;
        propRiver.ShapeStepWidthDivs = 0;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        Mesh propMesh = GetRiverChildMesh(propRiver);
        CheckGuard(propMesh != null && propMesh.GetSurfaceCount() == 1, "RiverManager ShapeStepWidthDivs=0 via script setter still rebuilds 1-surface mesh");
        CheckGuard(AllBuffersFinite(propMesh), "RiverManager ShapeStepWidthDivs=0 via script setter yields finite vertex/UV/UV2 buffers");
        propRiver.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        // Non-finite baked segments must be skipped while finite segments remain queryable; also test non-finite camera ray input.
        var nanCurve = new Curve3D { BakeInterval = 0.25f };
        nanCurve.AddPoint(new Vector3(0, 0, 0));
        nanCurve.AddPoint(new Vector3(10, 0, 0));
        nanCurve.AddPoint(new Vector3(10, 0, 10));
        nanCurve.AddPoint(new Vector3(float.NaN, 0, 20));
        _ = nanCurve.GetBakedPoints();

        var nanRiver = new RiverManager { Name = "SynchronousNanCurveRiver" };
        nanRiver.Curve = nanCurve;
        bool allCouplingValid = true;
        bool allPointsFiniteOrNull = true;
        int segmentAllowedCount = nanCurve.Closed ? nanCurve.PointCount : nanCurve.PointCount - 1;
        for (int i = 0; i < 12; i++)
        {
            Vector2 screenPt = new Vector2(320f + i * 53f, 240f + (i % 3) * 85f);
            var r = RiverCurveHelper.GetClosestPosition(nanRiver, cam, screenPt);
            int sg = r.Item1;
            bool hasPoint = r.Item2.HasValue;
            if (sg == -1 && hasPoint) allCouplingValid = false;
            if (sg != -1 && !hasPoint) allCouplingValid = false;
            if (sg != -1 && (sg < 0 || sg >= segmentAllowedCount)) allCouplingValid = false;
            if (hasPoint && !IsFinite(r.Item2.Value)) allPointsFiniteOrNull = false;
        }

        // Explicit valid hit on finite segment 0 (midpoint (5,0,0)) — proves function does not blindly return (-1,null) on mixed NaN curves.
        cam.Position = new Vector3(5f, 60f, 0f);
        cam.LookAt(new Vector3(5f, 0f, 0f), Vector3.Forward);
        Vector2 seg0ScreenPt = cam.UnprojectPosition(new Vector3(5f, 0f, 0f));
        var seg0Hit = RiverCurveHelper.GetClosestPosition(nanRiver, cam, seg0ScreenPt);
        CheckGuard(seg0Hit.Item1 == 0 && seg0Hit.Item2.HasValue && seg0Hit.Item2.Value.DistanceTo(new Vector3(5f, 0f, 0f)) < 0.2f,
            $"NaN on distant segment still allows valid segment 0 hit (got seg={seg0Hit.Item1}, bp={seg0Hit.Item2})");

        // Non-finite camera ray input (NaN cameraPoint produces non-finite rayDir without mutating camera transform).
        var badRayHit = RiverCurveHelper.GetClosestPosition(nanRiver, cam, new Vector2(float.NaN, float.PositiveInfinity));
        CheckGuard(badRayHit.Item1 == -1 && badRayHit.Item2 == null,
            $"Non-finite camera ray point returns (-1, null) safely (got seg={badRayHit.Item1}, bp={badRayHit.Item2})");

        cam.Position = new Vector3(0, 60, 0);
        cam.LookAt(Vector3.Zero, Vector3.Forward);
        nanRiver.Free();
        CheckGuard(allCouplingValid, "NaN-baked curve queries return (-1,null) or valid segment within open-curve [0, PointCount-2] with non-null point");
        CheckGuard(allPointsFiniteOrNull, "NaN-baked curve queries never propagate non-finite bakedPoint vectors");
    }
}
