using UnityEngine;

public sealed partial class AntExcavation
{
    // Side is relative to the local surface, independent of the sampled heading.
    private int wallSide, queenDetourSide;
    private Vector2 wallNormal;
    private float borderIdle;

    public bool BorderExploring => wallSide != 0;
    public string BorderDirection => wallSide == 0 ? "None" : wallSide > 0 ? "Wall on left" : "Wall on right";
    public float BorderDistance { get; private set; }
    public float BorderRemaining => Mathf.Max(0f, maxBorderExplorationDistance - BorderDistance);
    public string LastExplorationRestart { get; private set; } = "None";
    public int ExplorationAttempts { get; private set; }
    public int ExplorationRestarts { get; private set; }
    public int BorderReservations { get; private set; }

    private bool ChamberTrafficBusy => movement.ExcavationTrafficSteering ||
        movement.ExcavationTrafficActive || movement.ExcavationWaitingForPeer ||
        movement.ExcavationCommittedRetreat || movement.ExcavationSearchRetreatRequested;

    private void ClearChamberSteering()
    {
        wallSide = queenDetourSide = 0;
        wallNormal = Vector2.zero;
        borderIdle = 0f;
    }

    private static Vector2 Tangent(Vector2 normal) => new Vector2(-normal.y, normal.x);

    private int ChooseSide(Vector2 position, Vector2 normal, float stride)
    {
        Vector2 step = Tangent(normal) * Mathf.Min(.1f, stride);
        bool left = movement.ExcavationSearchStepClear(position + step, out _, out _);
        bool right = movement.ExcavationSearchStepClear(position - step, out _, out _);
        if (left != right) return left ? 1 : -1;
        return Random.value < .5f ? 1 : -1;
    }

    // Called only after the shared local reservation scan has failed. The shared
    // search still executes each waypoint through its normal clearance and traffic checks.
    private bool ChooseChamberStep(Vector2 position, float stride, bool forwardClear)
    {
        if (BorderExploring)
        {
            FollowChamberWall(position, stride);
            return true;
        }

        // Keep the whole sweep clear, including a near-tangent pass where the
        // endpoint is safe but the clearance margin would stop actual travel.
        Vector2 offset = position - QueenPosition;
        float ahead = -Vector2.Dot(offset, explorationDirection);
        float safeRadius = ContactDistance + movement.ExcavationClearance + .05f;
        if (ahead > 0f && (queenDetourSide != 0 ||
            (offset + explorationDirection * Mathf.Min(ahead, stride)).sqrMagnitude < safeRadius * safeRadius))
        {
            Vector2 normal = offset.normalized;
            if (queenDetourSide == 0) queenDetourSide = ChooseSide(position, normal, stride);
            EndLateralCommitment("Passing queen");
            SetLocalContourStep(position, normal, queenDetourSide, stride, Mathf.Max(0f, safeRadius - offset.magnitude) * 4f);
            return true;
        }

        queenDetourSide = 0;
        if (forwardClear) return false;
        var hit = movement.SenseExcavationObstacle(explorationDirection, stride);
        if (!hit.collider || hit.collider.GetComponentInParent<QueenAnt>() != null) return false;
        EndLateralCommitment("Investigating local wall");
        wallNormal = hit.normal;
        wallSide = ChooseSide(position, wallNormal, stride);
        FollowChamberWall(position, stride);
        return true;
    }

    private void FollowChamberWall(Vector2 position, float stride)
    {
        Vector2 tangent = Tangent(wallNormal) * wallSide;
        float reach = Mathf.Max(.35f, stride * 2f);
        RaycastHit2D nearest = default;
        // Diagonal probes retain contact around convex corners. A blocked
        // tangent transfers the same handedness to the next wall at an inside turn.
        for (int i = -1; i <= 1; i++)
        {
            Vector2 probe = (tangent * i - wallNormal).normalized;
            var hit = movement.SenseExcavationObstacle(probe, reach);
            if (hit.collider && hit.collider.GetComponentInParent<QueenAnt>() == null &&
                (!nearest.collider || hit.distance < nearest.distance)) nearest = hit;
        }
        var ahead = movement.SenseExcavationObstacle(tangent, stride);
        if (ahead.collider && ahead.collider.GetComponentInParent<QueenAnt>() == null &&
            Vector2.Dot(ahead.normal, tangent) < -.5f) nearest = ahead;

        float correction = -.65f;
        if (nearest.collider)
        {
            wallNormal = nearest.normal;
            float gap = Vector2.Dot(position - nearest.point, wallNormal) - movement.ExcavationRadius;
            correction = Mathf.Clamp((.065f - gap) * 4f, -.65f, .5f);
        }
        else
        {
            // Curl toward the missing edge instead of continuing straight into open space.
            wallNormal = Quaternion.Euler(0f, 0f, wallSide * 30f) * wallNormal;
        }
        SetLocalContourStep(position, wallNormal, wallSide, stride, correction);
    }

    private void SetLocalContourStep(Vector2 position, Vector2 normal, int side, float stride, float correction)
    {
        Vector2 tangent = Tangent(normal) * side;
        for (int i = 0; i < 4; i++)
        {
            float offset = i == 0 ? correction : i == 1 ? 0f : i == 2 ? .5f : 1f;
            Vector2 direction = (tangent + normal * offset).normalized;
            Vector2 point = position + direction * (i < 2 ? stride : stride * .5f);
            if (!movement.ExcavationSearchStepClear(point, out _, out _)) continue;
            SetFrontWaypoint(position, point, true);
            SetFrontSearchResult(BorderExploring ? "Following chamber wall" : "Passing queen");
            return;
        }
        hasFrontWaypoint = false;
        frontSearchIntention = tangent;
        SetFrontSearchResult(FrontWaitingStatus);
    }
}
