using UnityEngine;

public partial class AntMovement
{
    [Header("Portal travel")]
    [SerializeField, Min(.05f)] private float depositDistance = .32f;
    [SerializeField] private bool logPortalStalls;
    internal bool movingBetweenScenes;
    private WorldPortalEndpoint portal;
    private WorldPortalEndpoint.Passage passage;
    private Renderer[] hiddenRenderers;
    private bool[] rendererStates;
    private Vector2 portalGoal;
    internal Vector2? rimWaypoint;
    private bool portalSteering;
    private float backOffUntil, waitingSince = -1f;
    private float nextRimRetry;
    private string waitReason;
    private bool stallReported;
    private WorldLayerMember membership;
    public WorldLayer CurrentWorld => membership != null ? membership.Layer : null;
    public int? DestinationLevel => passage != null ? passage.to.Layer.LevelId :
        CurrentWorld == null ? null :
        excavationController != null && (excavationController.ControlsMovement || excavationController.CarryingDirt) ?
            CurrentWorld.LevelId : carriedFoodAmount > 0 ? -1 : 0;
    public bool InTransit => passage != null;
    public int Ascents { get; private set; }
    public int Descents { get; private set; }
    public int Deliveries { get; private set; }
    public float TotalPortalWait { get; private set; }
    public int PortalStalls { get; private set; }
    internal float PortalRadius => AntFootprintRadius();
    internal float PortalGap => Mathf.Max(.001f, antSeparationClearance);
    private bool Underground => CurrentWorld != null && CurrentWorld.LevelId < 0;
    private bool Depositing => CurrentWorld != null && CurrentWorld.LevelId == -1 && carriedFoodAmount > 0 && !InTransit;
    private string PortalPhase => InTransit ? "In transit" : waitReason != null ? "Waiting" :
        portalSteering ? "Approach" : "Idle";
    public bool NeedsWorldChange => CurrentWorld != null && DestinationLevel != CurrentWorld.LevelId;
    public Vector2? ReservedArrival => passage?.point;
    private bool Digging => excavationController != null && excavationController.ControlsMovement;
    public string BehaviorMode => Digging ? "Dig" : Depositing ? "Deposit Food" : "Explore";
    public string ImmediateObjective => InTransit ? "Cross portal" :
        currentState == AntState.OrientingForReturn ? currentState.ToString() :
        Depositing ? "Clear entrance" : Digging ? excavationController.DiggingStatus :
        NeedsWorldChange ? "Reach portal" : currentState.ToString();

    public string PortalStatus =>
        $"World {CurrentWorld?.DisplayName} ({CurrentWorld?.LevelId})    Destination {DestinationLevel}\n" +
        $"Mode {BehaviorMode}    Objective {ImmediateObjective}\n" +
        $"Load {(carriedFoodAmount > 0 ? carriedFoodAmount + " " + carriedFoodType : IsLoaded ? "Dirt" : "Empty")}    Portal {portal?.PortalId}    {PortalPhase}\n" +
        $"Arrival {passage?.point.ToString("F3")}    {waitReason} {(waitingSince >= 0 ? (Time.time - waitingSince).ToString("F1") + " s" : "")}\n" +
        $"Ascents {Ascents}    Descents {Descents}    Deliveries {Deliveries}    Stalls {PortalStalls}";

    private void BindWorld()
    {
        membership = GetComponent<WorldLayerMember>();
        portal = CurrentWorld != null ? CurrentWorld.GetComponentInChildren<WorldPortalEndpoint>(true) : null;
        pheromoneGrid = WorldContext.Find<PheromoneGrid>(this);
        nestScent = WorldContext.Find<NestScent>(this);
        nestStorage = WorldContext.Find<NestStorage>(this);
        nestPosition = portal != null ? portal.Center : NestVisualAnchor != null ? (Vector2)NestVisualAnchor.transform.position : Vector2.zero;
        homeVector = nestPosition - Position;
    }

    private void WaitAtPortal(string reason)
    {
        waitReason = reason;
        if (waitingSince < 0)
        {
            waitingSince = Time.time;
            nextRimRetry = Time.time + 2f;
        }
        if (stallReported || Time.time - waitingSince < 5f) return;
        stallReported = true;
        PortalStalls++;
        if (logPortalStalls) Debug.LogWarning(PortalStatus, this);
    }

    private void ClearPortalWait()
    {
        if (waitingSince >= 0 && InTransit) TotalPortalWait += Time.time - waitingSince;
        waitingSince = -1;
        stallReported = false;
        waitReason = null;
    }

    // Keep long-range surface homing, scent and trail navigation intact.
    // Only take over for the final physical approach or underground travel.
    private bool HandlePortalStep()
    {
        if (CurrentWorld == null) return false;
        if (portal == null)
        {
            portal = CurrentWorld.GetComponentInChildren<WorldPortalEndpoint>(true);
            if (portal == null)
            {
                if (!Underground && carriedFoodAmount <= 0) return false;
                WaitAtPortal("Missing endpoint");
                return true;
            }
        }
        if (excavationController != null && excavationController.CarryingDirt) return true;
        float distance = Vector2.Distance(Position, portal.Center);
        float reach = portal.Reach(this);
        if (!Underground && (carriedFoodAmount <= 0 ||
            distance > reach + Mathf.Max(visionRadius, obstacleDetectionDistance) && currentState != AntState.ShouldBeHome))
            return false;

        if (Depositing)
        {
            if (distance >= reach + depositDistance - .0001f && SolidEndpointClear(Position, PortalRadius))
            {
                carriedFoodAmount = 0f;
                carriedFoodType = default;
                Deliveries++;
                ClearPortalWait();
                EndBorder("Food delivered");
                ClearTrafficManeuver("Food delivered");
                return true;
            }
            if (antMovementBlocked) WaitAtPortal("Deposit path occupied");
            MoveOffRim(reach + depositDistance);
            return true;
        }

        if (!portal.Available || portal.ConnectedEndpoint.Layer.LevelId != DestinationLevel)
        {
            WaitAtPortal("Connection unavailable");
            return true;
        }
        if (Time.time < backOffUntil)
        {
            MoveOffRim(reach + .28f);
            return true;
        }
        if (portal.AtRim(this))
        {
            passage = portal.Request(this, DestinationLevel.Value);
            if (passage == null)
            {
                WaitAtPortal("Approach or arrival occupied");
                backOffUntil = Time.time + .35f;
                return true;
            }
            ClearPortalWait();
            ClearTrafficManeuver("Portal departure");
            EndBorder("Portal departure");
            hiddenRenderers = GetComponentsInChildren<Renderer>(true);
            rendererStates = new bool[hiddenRenderers.Length];
            for (int i = 0; i < hiddenRenderers.Length; i++)
            {
                rendererStates[i] = hiddenRenderers[i].enabled;
                hiddenRenderers[i].enabled = false;
            }
            return true;
        }
        if (distance < reach + .5f) WaitAtPortal("Approaching perimeter");
        // An approach can be blocked before a request is possible. Give
        // emerging workers room and let the normal traffic controller retry.
        if (waitingSince >= 0 && Time.time >= nextRimRetry && !trafficRetreating)
        {
            nextRimRetry = Time.time + 2f;
            backOffUntil = Time.time + .35f;
            rimWaypoint = null;
            MoveOffRim(reach + .28f);
            return true;
        }
        Vector2 approach = portal.Approach(this);
        if (!rimWaypoint.HasValue && waitingSince >= 0 && Time.time - waitingSince > .75f && !TrafficOwnsSteering &&
            GatherNearbyAnts(.5f, PortalRadius))
        {
            Vector2 radial = (Position - portal.Center).normalized;
            for (int i = 1; i <= 6; ++i)
            {
                float angle = (i + 1) / 2 * 15f * (i % 2 == 0 ? 1 : -1);
                Vector2 dir = Quaternion.Euler(0, 0, angle) * radial;
                Vector2 target = portal.Center + dir * (reach - .04f);
                Vector2 delta = target - Position;
                if (!ExcavationNavigationSegmentClear(Position, target) ||
                    SafeAntTravel(delta.normalized, delta.magnitude, PortalRadius, out _) < delta.magnitude) continue;
                rimWaypoint = target;
                approach = target;
                break;
            }
        }
        SteerToPortalPoint(approach);
        return true;
    }

    private void MoveOffRim(float targetRadius)
    {
        Vector2 away = (Position - portal.Center).normalized;
        Vector2 goal = portal.Center + away * targetRadius;
        if (!ExcavationNavigationSegmentClear(Position, goal))
        {
            WaitAtPortal("Exit obstructed");
            // Seek another exit on the same ring, including chamber diagonals.
            for (int i = 1; i <= 12; ++i)
            {
                float angle = ((i + 1) / 2) * 15f * (i % 2 == 0 ? 1 : -1);
                Vector2 candidate = portal.Center + (Vector2)(Quaternion.Euler(0,0,angle) * away) * targetRadius;
                if (!ExcavationNavigationSegmentClear(Position, candidate)) continue;
                goal = candidate;
                break;
            }
        }
        SteerToPortalPoint(goal);
    }

    internal void SteerToPortalPoint(Vector2 goal)
    {
        portalGoal = goal;
        portalSteering = true;
        ClearVisualContact(false);
        investigationActive = false;
        taskNavigationDirection = (goal - Position).normalized;
        if (isFollowingBorder && ExcavationNavigationSegmentClear(Position, goal)) EndBorder("Portal route clear");
        currentDirection = taskNavigationDirection;
        MoveWithObstacles(currentDirection);
    }

    internal void OccupyArrival(Vector2 point, Vector2 outward)
    {
        float angle = Mathf.Atan2(outward.y, outward.x) * Mathf.Rad2Deg - 90f;
        transform.SetPositionAndRotation(new Vector3(point.x, point.y, transform.parent.position.z), Quaternion.Euler(0,0,angle));
        movementBody.position = point;
        movementBody.rotation = angle;
        BindWorld();
        currentDirection = generalDirection = outward;
    }

    internal void EndPassage(bool completed)
    {
        var ticket = passage;
        passage = null;
        for (int i = 0; i < hiddenRenderers.Length; ++i)
            if (hiddenRenderers[i] != null) hiddenRenderers[i].enabled = rendererStates[i];
        hiddenRenderers = null;
        rendererStates = null;
        if (!completed)
        {
            backOffUntil = Time.time + .35f;
            WaitAtPortal("Passage cancelled");
            return;
        }

        if (CurrentWorld.LevelId > ticket.from.Layer.LevelId) Ascents++;
        else Descents++;
        // Suspend surface memory while underground. Only transient observations
        // and steering commitments belong to the previous physics scene.
        ResetLocalNavigation();
        rimWaypoint = null;
        nearbyAntCount = 0;
        trafficBlocker = null;
        trafficIntention = trafficActual = Vector2.zero;
        failedBorderUntil = failedInvestigationUntil = avoidanceUntil = 0;
        failedBorderAttempts = 0;
        failedTrailUntil = 0;
        borderFoodScentSource = null;
        landmarkObservations.Clear();
        foodApproachSuppressedUntil = estimationUpdateTimer = 0;
        trackedFoodScent = investigationFoodScent = null;
        contactedFoodSource = null;
        returnTrailGrid = null;
        returnTrailSnapshotValid = foodTrailTripActive = false;
        boundaryTurning = sniffingAtBoundary = committedAfterSniff = returningFrustrated = false;
        zigZagTimer = scentCheckTimer = nestScentCheckTimer = explorationDropTimer = depositionTravel = 0;
        currentState = AntState.Exploring;
        if (!Underground)
        {
            ConfirmLandmarkNestArrival();
            SelectMode();
        }
    }
}
