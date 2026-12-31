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
        var curve = river.Curve;
        if (curve == null || curve.PointCount < 2)
        {
            return (-1, null);
        }

        var globalTransform = river.IsInsideTree() ? river.GlobalTransform : river.Transform;
        var globalInverse = globalTransform.AffineInverse();

        var rayFrom = camera.ProjectRayOrigin(cameraPoint);
        var rayDir = camera.ProjectRayNormal(cameraPoint);
        var g1 = globalInverse * rayFrom;
        var g2 = globalInverse * (rayFrom + (rayDir * 4096));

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
            var result = Geometry3D.GetClosestPointsBetweenSegments(p1, p2, g1, g2);
            var dist = result[0].DistanceTo(result[1]);

            if (dist >= 0.1f || dist >= bakedClosestDistance)
            {
                continue;
            }

            bakedClosestDistance = dist;
            bakedClosestPoint = result[0];
        }

        if (bakedClosestPoint == null)
        {
            return (-1, null);
        }

        // Match bakedClosestPoint directly against curve.Sample(segment, u) of each Bezier segment, using
        // coarse sampling then golden-section refinement. This needs no spatial GetClosestOffset(controlPoint)
        // lookup (which is non-monotonic when a later control point overlaps an earlier curve segment) and no
        // straight chord approximation (which mismatches bowed Bezier arcs). Only closed curves include the
        // wrap segment curve.Sample(PointCount - 1, u); Curve3D.Sample handles closed wrap safely.
        var segmentCount = curve.Closed ? curve.PointCount : curve.PointCount - 1;
        var closestSegment = -1;
        var closestSquaredDistance = float.MaxValue;

        for (var segment = 0; segment < segmentCount; segment++)
        {
            var squaredDistance = MinimumSquaredDistanceToPoint(curve, segment, bakedClosestPoint.Value);

            // Strict < keeps the earlier segment on exact ties (e.g. a point exactly on a shared control point).
            if (squaredDistance < closestSquaredDistance)
            {
                closestSquaredDistance = squaredDistance;
                closestSegment = segment;
            }
        }

        return (closestSegment, bakedClosestPoint);
    }

    private static float MinimumSquaredDistanceToPoint(Curve3D curve, int segment, Vector3 point)
    {
        const int coarseSteps = 32;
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

        // Bracket around the coarse minimum (unimodal interval for normal Bezier segments).
        var lo = Mathf.Max(0.0f, (bestCoarseIndex - 1) / (float)coarseSteps);
        var hi = Mathf.Min(1.0f, (bestCoarseIndex + 1) / (float)coarseSteps);

        // Golden-section branch refinement: 15 iterations narrow the bracket by (3 - sqrt(5))^15 factor,
        // reducing u uncertainty below 3e-5 (sub-0.05mm for typical river segments).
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

        return Mathf.Min(bestSquaredDistance, Mathf.Min(f1, f2));
    }

    private static float SegmentSquaredDistance(Curve3D curve, int segment, float u, Vector3 point)
    {
        return curve.Sample(segment, u).DistanceSquaredTo(point);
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
