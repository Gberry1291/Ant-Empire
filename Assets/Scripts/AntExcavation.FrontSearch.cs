using UnityEngine;

public sealed partial class AntExcavation
{
    [SerializeField, Min(.25f), Tooltip("Maximum sideways displacement during a search of the current excavation front.")]
    private float lateralFrontSearchDistance = 1.25f;
    [SerializeField, Min(.05f), Tooltip("Distance to probe for locally clear movement at the excavation front.")]
    private float workingSpaceSensingDistance = .2f;
    [SerializeField, Min(.02f), Tooltip("Seconds between scans for immediately accessible soil and new search directions.")]
    private float workingSpaceReevaluationInterval = .12f;

    private const string FrontWaitingStatus = "No safe step; waiting for working space";

    private bool frontSearchActive, frontSearchTurned, hasFrontWaypoint;
    private Vector2 frontSearchOrigin, frontWaypoint, initialSearchHeading;
    private float frontScanRemaining;
    private int frontSearchSide;
    private bool frontWaypointLateral, frontLateralCommitted, frontLateralCompleted, frontTrafficOwned;
    private float frontLateralProgress;
    private Vector2 frontLateralAxis, frontSearchIntention;
    private string frontProbeResult;
    private string frontSearchResult = "Searching for working space";
    internal Vector2 ExcavationFrontDirection => effort?.Direction ?? initialSearchHeading;
    internal bool SearchingExcavationFront => modeActive && frontSearchActive && !hasTarget;

    internal bool TryGetClaimedExcavationStance(out Vector2 stance)
    {
        stance = movement.ExcavationPosition;
        return hasTarget && modeActive && targetTerrain != null && targetTerrain.Data != null &&
            targetTerrain.Data.ReservationOwner(target.x, target.y) == this;
    }

    private bool NearOccupiedFront(Vector2 goal)
    {
        float range = Mathf.Max(digSiteArrivalTolerance, movement.ExcavationNavigationRadius * 2f) +
            Mathf.Max(.35f, terrain.CellSize);
        Vector2 position = movement.ExcavationPosition;
        return (position - goal).sqrMagnitude <= range * range &&
            movement.ExcavationInteractionClear(position, goal);
    }

    private void ResetFrontSearch(string result)
    {
        frontSearchActive = frontSearchTurned = hasFrontWaypoint = false;
        frontSearchSide = 0;
        frontWaypointLateral = frontLateralCommitted = frontLateralCompleted = frontTrafficOwned = false;
        frontLateralProgress = 0f;
        frontSearchIntention = Vector2.zero;
        frontProbeResult = null;
        frontScanRemaining = 0f;
        frontSearchResult = result;
    }

    // Returns true only after a reservation has been made at the current position.
    private bool StepFrontSearch(float deltaTime, out Vector2 face)
    {
        face = default;
        Vector2 position = movement.ExcavationPosition;
        if (!frontSearchActive)
        {
            frontSearchActive = true;
            frontSearchOrigin = position;
            initialSearchHeading = movement.ExcavationCurrentHeading.normalized;
            if (initialSearchHeading == Vector2.zero) initialSearchHeading = Vector2.down;
        }

        Vector2 forward = ExcavationFrontDirection;
        float stride = Mathf.Clamp(workingSpaceSensingDistance, .05f, .45f);
        float commitmentDistance = 2f * movement.ExcavationNavigationRadius;
        bool trafficOwnsMovement = movement.ExcavationTrafficSteering;
        if (trafficOwnsMovement != frontTrafficOwned)
        {
            Report(trafficOwnsMovement ? "Traffic owns movement; retaining excavation search intention"
                : "Traffic released movement; revalidating excavation search");
            frontTrafficOwned = trafficOwnsMovement;
            frontScanRemaining = 0f;
            if (!trafficOwnsMovement) hasFrontWaypoint = false;
        }

        frontScanRemaining -= deltaTime;
        if (frontScanRemaining <= .00001f)
        {
            // Stagger idle scans so workers released by the same obstruction do
            // not all retry on the same physics tick.
            float stagger = Mathf.Repeat((GetEntityId().GetHashCode() % 97) * .618034f, 1f);
            frontScanRemaining = Mathf.Max(.02f, workingSpaceReevaluationInterval) * (1f + .25f * stagger);
            if (!trafficOwnsMovement)
            {
                if (effort == null && !seekIndependentEffort) SenseExcavationEffort();
                forward = ExcavationFrontDirection;
                if (ChooseFrontSearchMovement(position, forward, stride, commitmentDistance, out face))
                    return true;
            }
            else
            {
                // Observe local clearance without changing the retained search
                // decision or reserving work during a traffic obligation.
                ProbeForwardStep(position, forward, stride, out _, out _);
            }
        }

        Vector2 intention = frontSearchIntention == Vector2.zero ? forward : frontSearchIntention;
        float distance = 0f;
        if (!trafficOwnsMovement && hasFrontWaypoint)
        {
            Vector2 remaining = frontWaypoint - position;
            float step = Mathf.Min(remaining.magnitude, movement.ExcavationMovementSpeed * deltaTime);
            if (step > .001f && movement.ExcavationSearchStepClear(
                position + remaining.normalized * step, out _, out _))
            {
                intention = frontSearchIntention = remaining.normalized;
                distance = step;
            }
            else
            {
                hasFrontWaypoint = false;
                if (step > .001f)
                {
                    EndLateralCommitment("selected step became obstructed");
                    frontScanRemaining = 0f;
                }
            }
        }

        movement.StepExcavationSearchTraffic(intention, deltaTime, distance, distance > 0f && frontWaypointLateral);
        Vector2 displacement = movement.ExcavationPosition - position;
        if (frontLateralCommitted && frontWaypointLateral && distance > 0f &&
            !movement.ExcavationTrafficSteering)
        {
            frontLateralProgress = Mathf.Max(0f, frontLateralProgress + Vector2.Dot(displacement, frontLateralAxis));
            if (!frontLateralCompleted && frontLateralProgress >= commitmentDistance)
            {
                frontLateralCompleted = true;
                Report($"Lateral commitment completed; actual sideways displacement {frontLateralProgress:F3}");
            }
        }
        return false;
    }

    private bool ChooseFrontSearchMovement(Vector2 position, Vector2 forward, float stride,
        float commitmentDistance, out Vector2 face)
    {
        face = default;
        Vector2 approach = forward;
        if (effort != null && joinedEffort && !hasDigSite && frontSearchSide == 0 &&
            TryFollowLocalExcavationTrail())
            approach = (trailGoal - position).normalized;

        bool canAdvance = ProbeForwardStep(position, approach, stride, out Vector2 waypoint, out bool fullStep);
        if (!canAdvance && approach != forward)
            canAdvance = ProbeForwardStep(position, forward, stride, out waypoint, out fullStep);

        bool followingSearcher = movement.ExcavationFollowingFrontSearcher;
        bool clearCorridor = frontLateralCommitted && fullStep &&
            movement.ExcavationSearchStepClear(position + forward * Mathf.Max(stride * 2f, commitmentDistance),
                out _, out _);
        if (!movement.ExcavationSearchRetreatRequested &&
            TrySelectLocalTarget(fullStep && !frontLateralCommitted && !followingSearcher && effort != null, out face))
            return true;

        bool advance = canAdvance && (!frontLateralCommitted || frontLateralCompleted || clearCorridor);
        if (advance && !followingSearcher)
        {
            EndLateralCommitment("forward corridor cleared");
            SetFrontWaypoint(position, waypoint, false);
            unableToParticipateSince = -1f;
            if (Vector2.Dot(position - frontSearchOrigin, forward) > stride * 2f)
            {
                frontSearchOrigin = position;
                frontSearchSide = 0;
                frontSearchTurned = false;
            }
            SetFrontSearchResult("Approaching excavation front");
            return false;
        }

        if (hasFrontWaypoint && frontWaypointLateral && (frontWaypoint - position).sqrMagnitude > .000001f &&
            movement.ExcavationSearchStepClear(frontWaypoint, out _, out _))
            return false;

        int previousSide = frontSearchSide;
        if (ChooseLateralStep(position, forward, stride, out Vector2 lateralWaypoint))
        {
            if (!frontLateralCommitted || previousSide != frontSearchSide)
            {
                EndLateralCommitment("selected side became obstructed or reached the search limit");
                frontLateralCommitted = true;
                frontLateralCompleted = false;
                if (followingSearcher) Report("Choosing a clear lateral step instead of following another searcher");
                frontLateralProgress = 0f;
                frontLateralAxis = new Vector2(-forward.y, forward.x) * frontSearchSide;
                Report(frontSearchSide > 0 ? "Lateral search started left" : "Lateral search started right");
            }
            SetFrontWaypoint(position, lateralWaypoint, true);
            unableToParticipateSince = -1f;
            SetFrontSearchResult(frontSearchSide > 0 ? "Searching left for working space" : "Searching right for working space");
        }
        else if (advance)
        {
            EndLateralCommitment("no safe lateral step; following through the passage");
            SetFrontWaypoint(position, waypoint, false);
            SetFrontSearchResult("Approaching excavation front");
        }
        else
        {
            EndLateralCommitment("no safe lateral step");
            hasFrontWaypoint = false;
            frontSearchIntention = forward;
            unableToParticipateSince = -1f;
            SetFrontSearchResult(FrontWaitingStatus);
        }
        return false;
    }

    private void SetFrontWaypoint(Vector2 position, Vector2 waypoint, bool lateral)
    {
        if (!hasFrontWaypoint && frontSearchResult == FrontWaitingStatus)
            Report("Excavation search resumed");
        hasFrontWaypoint = true;
        frontWaypoint = waypoint;
        frontWaypointLateral = lateral;
        frontSearchIntention = (waypoint - position).normalized;
    }

    private void EndLateralCommitment(string reason)
    {
        if (!frontLateralCommitted) return;
        Report($"Lateral search: {reason}; actual sideways displacement {frontLateralProgress:F3}");
        frontLateralCommitted = false;
    }

    private bool ProbeForwardStep(Vector2 position, Vector2 direction, float stride,
        out Vector2 waypoint, out bool fullStep)
    {
        waypoint = position + direction * stride;
        fullStep = movement.ExcavationSearchStepClear(waypoint, out bool terrainBlocked, out bool antBlocked);
        if (fullStep)
        {
            frontProbeResult = null;
            return true;
        }

        // A short soil-edge adjustment cannot override a longer peer obstruction.
        waypoint = position + direction * Mathf.Min(.03f, stride);
        bool tinyClear = terrainBlocked && !antBlocked &&
            movement.ExcavationSearchStepClear(waypoint, out _, out _);
        string obstruction = terrainBlocked && antBlocked ? "terrain and ants" : antBlocked ? "ants" : "terrain/navigation";
        string result = $"Meaningful forward clearance unavailable ({obstruction}); tiny probe " +
            (tinyClear ? "accepted" : antBlocked ? "excluded by peer obstruction" : "rejected");
        if (result != frontProbeResult)
        {
            Report(result);
            frontProbeResult = result;
        }
        return tinyClear;
    }

    private bool ChooseLateralStep(Vector2 position, Vector2 forward, float stride, out Vector2 waypoint)
    {
        Vector2 lateral = new Vector2(-forward.y, forward.x);
        float offset = Vector2.Dot(position - frontSearchOrigin, lateral);
        float range = Mathf.Max(.25f, lateralFrontSearchDistance);
        int preferred = frontSearchSide != 0 ? frontSearchSide :
            effort != null && Vector2.Dot(position - localFrontier, lateral) < 0f ? -1 : 1;

        for (int attempt = 0; attempt < (frontSearchTurned ? 1 : 2); attempt++)
        {
            int side = attempt == 0 ? preferred : -preferred;
            float distance = Mathf.Min(stride, range - side * offset);
            if (distance < .02f) continue;
            for (int i = 0; i < 3; i++)
            {
                float depth = i == 0 ? .5f : i == 1 ? 0f : -.5f;
                if (depth < 0f && Vector2.Dot(position - frontSearchOrigin, forward) < -stride) continue;
                Vector2 direction = (lateral * side + forward * depth).normalized;
                waypoint = position + direction * distance;
                if (!movement.ExcavationSearchStepClear(waypoint, out _, out _)) continue;
                frontSearchTurned |= frontSearchSide != 0 && frontSearchSide != side;
                frontSearchSide = side;
                return true;
            }
        }
        waypoint = default;
        return false;
    }

    private void SetFrontSearchResult(string result)
    {
        if (frontSearchResult == result) return;
        frontSearchResult = result;
        ActionChanged(result);
    }
}
