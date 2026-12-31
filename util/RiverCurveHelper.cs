using Godot;

namespace Bakneko.Waterways;

public static class RiverCurveHelper
{
    public static int GetClosestPointTo(RiverManager river, Vector3 point)
    {
        var closestDistance = 4096.0f;
        var closestIndex = -1;

        for (var p = 0; p < river.Curve.PointCount; p++)
        {
            var distance = point.DistanceTo(river.Curve.GetPointPosition(p));

            if (distance >= closestDistance)
            {
                continue;
            }

            closestDistance = distance;
            closestIndex = p;
        }

        return closestIndex;
    }

    public static (int segment, Vector3? bakedPoint) GetClosestPosition(RiverManager river, Camera3D camera, Vector2 cameraPoint)
    {
        var curve = river?.Curve;
        if (curve == null || curve.PointCount < 2 || camera == null)
        {
            return (-1, null);
        }

        var globalTransform = river.IsInsideTree() ? river.GlobalTransform : river.Transform;
        var globalInverse = globalTransform.AffineInverse();

        var rayFrom = camera.ProjectRayOrigin(cameraPoint);
        var rayDir = camera.ProjectRayNormal(cameraPoint);
        var g1 = globalInverse * rayFrom;
        var g2 = globalInverse * (rayFrom + (rayDir * 4096));
        if (!IsFiniteVector(g1) || !IsFiniteVector(g2))
        {
            return (-1, null);
        }

        // Find the closest point on the baked curve polyline (within 0.1 local units of the camera ray).
        var bakedCurvePoints = curve.GetBakedPoints();
        var bakedClosestDistance = 4096f;
        var bakedClosestPoint = (Vector3?) null;

        // GetBakedPoints() already includes the closing segment when Closed is true (last baked point equals first),
        // so real polyline segments never wrap from last index back to index 0 on their own.
        var bakedSegmentCount = Mathf.Max(0, bakedCurvePoints.Length - 1);
        for (var bakedPoint = 0; bakedPoint < bakedSegmentCount; bakedPoint++)
        {
            var p1 = bakedCurvePoints[bakedPoint];
            var p2 = bakedCurvePoints[bakedPoint + 1];
            if (!IsFiniteVector(p1) || !IsFiniteVector(p2))
            {
                continue;
            }

            var result = Geometry3D.GetClosestPointsBetweenSegments(p1, p2, g1, g2);
            if (result.Length < 2 || !IsFiniteVector(result[0]) || !IsFiniteVector(result[1]))
            {
                continue;
            }

            var dist = result[0].DistanceTo(result[1]);
            if (!float.IsFinite(dist) || dist >= 0.1f || dist >= bakedClosestDistance)
            {
                continue;
            }

            bakedClosestDistance = dist;
            bakedClosestPoint = result[0];
        }

        if (bakedClosestPoint == null || !IsFiniteVector(bakedClosestPoint.Value))
        {
            return (-1, null);
        }

        // Find the curve segment belonging to bakedClosestPoint by matching each segment's own Bezier arc via
        // FindClosestParameterOnSegment (coarse 32 + golden-section 15). Avoids spatial GetClosestOffset order
        // changes and straight-chord mismatch. Only closed curves include the wrap segment.
        var segmentCount = curve.Closed ? curve.PointCount : curve.PointCount - 1;
        var closestSegment = -1;
        var closestSquaredDistance = float.MaxValue;

        for (var segment = 0; segment < segmentCount; segment++)
        {
            FindClosestParameterOnSegment(curve, segment, bakedClosestPoint.Value, out var squaredDistance);

            // Strict < keeps the earlier segment on exact ties (e.g. a point exactly on a shared control point).
            if (squaredDistance < closestSquaredDistance)
            {
                closestSquaredDistance = squaredDistance;
                closestSegment = segment;
            }
        }

        return closestSegment < 0 ? (-1, null) : (closestSegment, bakedClosestPoint);
    }

    /// <summary>
    /// Internal pure helper: closest parameter u in [0, 1] on Bezier curve segment (curve.Sample(segment, u))
    /// to point using 32 coarse intervals plus 15 golden-section refinements; writes minimum squared distance.
    /// Returns minSqDist = +Infinity with u = 0 when none of the evaluated samples is finite.
    /// </summary>
    internal static float FindClosestParameterOnSegment(Curve3D curve, int segment, Vector3 point, out float minSqDist)
    {
        const int coarseSteps = 32;
        minSqDist = float.PositiveInfinity;
        if (curve == null || curve.PointCount < 2 || !IsFiniteVector(point))
        {
            return 0.0f;
        }

        var bestCoarseIndex = 0;
        var bestSquaredDistance = SegmentSquaredDistance(curve, segment, 0.0f, point);

        for (var i = 1; i <= coarseSteps; i++)
        {
            var u = i / (float)coarseSteps;
            var squaredDistance = SegmentSquaredDistance(curve, segment, u, point);
            if (squaredDistance < bestSquaredDistance)
            {
                bestSquaredDistance = squaredDistance;
                bestCoarseIndex = i;
            }
        }

        if (!float.IsFinite(bestSquaredDistance))
        {
            return 0.0f;
        }

        // Bracket around the coarse minimum (unimodal interval for normal Bezier segments).
        var lo = Mathf.Max(0.0f, (bestCoarseIndex - 1) / (float)coarseSteps);
        var hi = Mathf.Min(1.0f, (bestCoarseIndex + 1) / (float)coarseSteps);

        // Golden-section refinement (15 iterations keep minimum squared distance identical to coarse+golden min).
        const float goldenRatioInv = 0.6180339887f;
        var x1 = hi - (hi - lo) * goldenRatioInv;
        var x2 = lo + (hi - lo) * goldenRatioInv;
        var f1 = SegmentSquaredDistance(curve, segment, x1, point);
        var f2 = SegmentSquaredDistance(curve, segment, x2, point);

        for (var iteration = 0; iteration < 15; iteration++)
        {
            if (f1 <= f2)
            {
                hi = x2;
                x2 = x1;
                f2 = f1;
                x1 = hi - (hi - lo) * goldenRatioInv;
                f1 = SegmentSquaredDistance(curve, segment, x1, point);
            }
            else
            {
                lo = x1;
                x1 = x2;
                f1 = f2;
                x2 = lo + (hi - lo) * goldenRatioInv;
                f2 = SegmentSquaredDistance(curve, segment, x2, point);
            }
        }

        // Keep minSqDist arithmetic identical to previous MinimumSquaredDistanceToPoint return for caller selection.
        minSqDist = Mathf.Min(bestSquaredDistance, Mathf.Min(f1, f2));
        if (bestSquaredDistance <= Mathf.Min(f1, f2))
        {
            return bestCoarseIndex / (float)coarseSteps;
        }

        return f1 <= f2 ? x1 : x2;
    }

    private static float SegmentSquaredDistance(Curve3D curve, int segment, float u, Vector3 point)
    {
        var sample = curve.Sample(segment, u);
        if (!IsFiniteVector(sample) || !float.IsFinite(u))
        {
            return float.PositiveInfinity;
        }

        var squaredDistance = sample.DistanceSquaredTo(point);
        return float.IsFinite(squaredDistance) ? squaredDistance : float.PositiveInfinity;
    }

    private static bool IsFiniteVector(Vector3 v)
    {
        return float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    }

    public static Vector3? GetNewPoint(RiverManager river, Camera3D camera, Vector2 cameraPoint, ConstraintType constraint, bool isLocalEditing)
    {
        var rayFrom = camera.ProjectRayOrigin(cameraPoint);
        var rayDir = camera.ProjectRayNormal(cameraPoint);
        var globalTransform = river.IsInsideTree() ? river.GlobalTransform : river.Transform;

        var endPointPosition = river.Curve.GetPointPosition(river.Curve.PointCount - 1);
        var endPointPositionGlobal = river.ToGlobal(endPointPosition);

        var z = river.Curve.GetPointOut(river.Curve.PointCount - 1).Normalized();
        var x = z.Cross(Vector3.Down).Normalized();
        var y = z.Cross(x).Normalized();
        var handleBaseTransform = new Transform3D(new Basis(x, y, z) * globalTransform.Basis, endPointPositionGlobal);

        var newPosition = constraint switch
        {
            ConstraintType.None => HandlesHelper.GetDefaultHandlePosition(rayFrom, rayDir, camera, endPointPositionGlobal),
            ConstraintType.Colliders => HandlesHelper.GetColliderHandlePosition(rayFrom, rayDir, river.GetWorld3D().DirectSpaceState),
            _ => HandlesHelper.GetConstrainedHandlePosition(rayFrom, rayDir, endPointPositionGlobal, handleBaseTransform, constraint, isLocalEditing)
        };

        return newPosition != null ? river.ToLocal(newPosition.Value) : null;
    }

    public static bool IsStartPointCloser(RiverManager river, Vector3 point)
    {
        var curve = river.Curve;
        var startDistance = curve.GetPointPosition(0).DistanceSquaredTo(point);
        var endDistance = curve.GetPointPosition(curve.PointCount - 1).DistanceSquaredTo(point);
        return startDistance < endDistance;
    }
}
