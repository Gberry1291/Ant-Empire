using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(WorldLayerMember))]
public partial class AntMovement : MonoBehaviour
{
    [Header("Movement")]
    public float speed = 2f;
    public float zigZagAngle = 30f;
    public float zigZagTime = 0.5f;

    [Header("Return Orientation")]
    [SerializeField, Min(1f)] private float returnOrientationSpeed = 90f;
    [SerializeField, Range(0f, 45f)] private float returnAlignmentTolerance = 5f;
    private Vector2 returnHeading;
    private bool orientToTrail;

    [Header("Exploration")]
    public float maxExplorationDistance = 8f;
    public float maximumExplorationDistance = 100f;
    public float explorationRangeIncrease = 2f;
    public float unexploredThreshold = 0.15f;
    public float surroundingsCheckDistance = 1.5f;
    public int sniffDepth = 16;
    public float unexploredSearchTime = 1.5f;
    public float postSniffTravelDistance = 2f;
    [Range(0f, 1f)] public float reverseDirectionPenalty = 0.4f;
    [Range(0f, 1f)] public float expansionAmbition = 0.85f;
    [Header("Exploration Steering")]
    public float explorationTurnSpeed = 120f;
    public float boundaryRecoveryDistance = 2f;
    private bool boundaryTurning = false;
    private bool sniffingAtBoundary = false;
    private Vector2 boundaryTurnStart;

    [Header("Physical Obstacles")]
    [SerializeField, Min(.01f), Tooltip("World-space radius of the swept physical footprint; independent of the food trigger.")] private float physicalRadius = .15f;
    [SerializeField, Min(.01f)] private float obstacleDetectionDistance = .8f;
    [SerializeField, Min(.001f)] private float obstacleClearance = .025f;
    [SerializeField] private LayerMask obstacleLayerMask = 1 << 6;
    [SerializeField, Min(.1f)] private float avoidanceSideHoldSeconds = 1f;
    [SerializeField, Min(.1f)] private float obstacleFailureInterval = 3f;
    [SerializeField] private bool showObstacleDebug;
    private Rigidbody2D movementBody;
    private readonly RaycastHit2D[] obstacleHits = new RaycastHit2D[32];
    private Vector2 desiredMovement, executedMovement, obstacleHitPoint;
    private bool avoidanceActive, forwardBlocked, hasObstacleHit;
    private int avoidanceSide;
    private float avoidanceUntil, nextObstacleFailure;
    private float depositionTravel;

    [Header("Short-Range Vision")]
    [SerializeField, Min(0f)] private float visionRadius = 1.25f;
    [SerializeField, Min(.02f)] private float visionCheckInterval = .1f;
    [SerializeField] private bool showVisionRadius = true;
    [SerializeField] private bool logVisionEvents;
    private readonly ShortRangeVision visionSensor = new ShortRangeVision();
    private enum VisualTargetKind { None, Food, Nest }
    private VisualTargetKind visualTargetKind;
    private Component visualTarget;
    private Collider2D visualTargetShape;
    private Vector2 visibleTargetPoint;
    private float visionCheckTimer;
    private bool visualNavigationActive;
    private float visualStepLimit = float.PositiveInfinity;
    public string VisualNavigationStatus => $"Vision: {(visualTargetKind == VisualTargetKind.None ? "No relevant target" : visualTargetKind.ToString())}\nVisual navigation: {visualNavigationActive}\nVisible target: {(visualTarget != null ? visualTarget.name : "None")}";

    Component NestVisualAnchor => nestStorage != null ? (Component)nestStorage : nestScent;

    VisualTargetKind RelevantVisualTarget
    {
        get
        {
            if (currentState == AntState.ReturningToNest || currentState == AntState.FollowingNestScent ||
                currentState == AntState.ShouldBeHome || currentState == AntState.FollowingFoodTrail && trailReturningHome ||
                carriedFoodAmount > 0f && currentState != AntState.Collecting && currentState != AntState.AtNest && currentState != AntState.Resting) return VisualTargetKind.Nest;
            if (carriedFoodAmount <= 0f && Time.time >= foodApproachSuppressedUntil &&
                (currentState == AntState.Exploring || currentState == AntState.SearchingForUnexplored ||
                 currentState == AntState.PersistentSearch || currentState == AntState.FollowingScent ||
                 currentState == AntState.FollowingFoodTrail || currentState == AntState.ReturningToFood))
                return VisualTargetKind.Food;
            return VisualTargetKind.None;
        }
    }

    bool VisualTargetValid => visualTarget != null && visualTarget.gameObject.activeInHierarchy &&
        (visualTargetKind != VisualTargetKind.Food || visualTarget is FoodSource food && food.IsAvailable &&
         visualTargetShape != null && visualTargetShape.isActiveAndEnabled);

    void LogVisionEvent(string message)
    {
        if (logVisionEvents) Debug.Log($"[Vision ant={GetEntityId()}] {message}", this);
    }

    void ClearVisualContact(bool reportLoss)
    {
        bool hadContact = visualTargetKind != VisualTargetKind.None;
        visualTargetKind = VisualTargetKind.None;
        visualTarget = null;
        visualTargetShape = null;
        visibleTargetPoint = Vector2.zero;
        visualNavigationActive = false;
        visualStepLimit = float.PositiveInfinity;
        if (!hadContact) return;
        borderGoalCheckTime = borderClearTime = 0f;
        // Resume scent comparisons from the actual position and executed heading,
        // not a pre-vision baseline or a cached visible target position.
        if (currentState == AntState.FollowingScent || currentState == AntState.FollowingNestScent)
        {
            if (!isFollowingBorder) generalDirection = transform.InverseTransformDirection(currentDirection);
            lastScentStrength = currentState == AntState.FollowingScent ? GetCurrentFoodScent() : GetNestScentStrength();
            scentCheckTimer = 0f;
            if (reportLoss && !isFollowingBorder && currentState == AntState.FollowingScent && lastScentStrength <= 0f)
                ResumeExploration();
        }
        if (currentState == AntState.FollowingFoodTrail) trailSteeringTimer = 0f;
        if (reportLoss) LogVisionEvent("Visual contact lost - resuming previous navigation");
    }

    void UpdateVision()
    {
        VisualTargetKind relevant = RelevantVisualTarget;
        if (relevant == VisualTargetKind.None || visionRadius <= 0f)
        { ClearVisualContact(false); visionCheckTimer = 0f; return; }
        if (visualTargetKind != VisualTargetKind.None && visualTargetKind != relevant) ClearVisualContact(false);
        if (visualTargetKind != VisualTargetKind.None && !VisualTargetValid) ClearVisualContact(true);
        visionCheckTimer -= Time.deltaTime;
        // A known nest inside visual range is one bounded LOS query, not a
        // scene scan. Check it every moving tick so a short near-pass cannot
        // fall between scheduled scans. This also revalidates held nest contact.
        Component knownNest = NestVisualAnchor;
        bool nearbyNest = relevant == VisualTargetKind.Nest && knownNest != null &&
            ((Vector2)knownNest.transform.position - Position).sqrMagnitude <= visionRadius * visionRadius;
        if (visionCheckTimer > 0f && !nearbyNest) return;
        visionCheckTimer = Mathf.Max(.02f, visionCheckInterval);
        if (visualTargetKind == relevant && visionSensor.TryObserve(visualTarget, visualTargetShape,
            Position, visionRadius, ObstacleFilter(), movementBody, out Vector2 retainedPoint))
        { visibleTargetPoint = retainedPoint; return; }
        if (visualTargetKind != VisualTargetKind.None) ClearVisualContact(true);

        // Food keeps acquisition hysteresis. Returning ants acquire the nest at
        // the full configured radius so a shallow pass cannot miss the entrance.
        float acquisitionRadius = relevant == VisualTargetKind.Nest ? visionRadius : visionRadius * .9f;
        Component target = null;
        Collider2D targetShape = null;
        Vector2 targetPoint = Vector2.zero;
        if (relevant == VisualTargetKind.Nest)
        {
            // The existing nest object's anchor is its visible entrance. No scent
            // radius or assumed world coordinate is used as a visual target.
            Component nest = knownNest;
            if (visionSensor.TryObserve(nest, null, Position, acquisitionRadius,
                ObstacleFilter(), movementBody, out targetPoint)) target = nest;
        }
        else
        {
            float bestDistance = float.PositiveInfinity;
            int antLayerIndex = LayerMask.NameToLayer("Ant");
            int candidateMask = antLayerIndex >= 0 ? ~(1 << antLayerIndex) : Physics2D.AllLayers;
            int count = visionSensor.GatherCandidates(Position, acquisitionRadius, candidateMask, movementBody);
            for (int i = 0; i < count; i++)
            {
                Collider2D shape = visionSensor.GetCandidate(i);
                FoodSource food = shape.GetComponentInParent<FoodSource>();
                if (food == null || !food.IsAvailable || !visionSensor.TryObserve(food, shape,
                    Position, acquisitionRadius, ObstacleFilter(), movementBody, out Vector2 point)) continue;
                float distance = (point - Position).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                target = food;
                targetShape = shape;
                targetPoint = point;
            }
        }
        if (target == null) return;
        visualTargetKind = relevant;
        visualTarget = target;
        visualTargetShape = targetShape;
        visibleTargetPoint = targetPoint;
        LogVisionEvent(relevant == VisualTargetKind.Food ? "Food visually detected" : "Nest visually detected");
    }

    bool TryNavigateVisually()
    {
        if (visualTargetKind == VisualTargetKind.None) return false;
        if (!VisualTargetValid) { ClearVisualContact(true); return false; }
        if (!visualNavigationActive) LogVisionEvent("Visual navigation started");
        visualNavigationActive = true;
        if (visualTargetKind == VisualTargetKind.Nest && CheckNestArrival()) return true;
        Vector2 toTarget = visibleTargetPoint - Position;
        float distance = toTarget.magnitude;
        if (distance <= .00001f) return true; // Existing contact/arrival logic owns interaction.
        Vector2 direction = toTarget / distance;
        if (TrafficOwnsSteering)
        {
            taskNavigationDirection = direction;
            visualStepLimit = distance;
            MoveWithObstacles(direction);
            if (visualTargetKind == VisualTargetKind.Nest) CheckNestArrival();
            return true;
        }
        float requiredClearance = distance; // Visible border exits require the full body corridor.
        bool routeClear = ObstacleFreeDistance(direction, requiredClearance, out _) >= requiredClearance;
        if (isFollowingBorder)
        {
            if (!routeClear)
            {
                MoveAlongBorder(speed * Time.deltaTime);
                if (visualTargetKind == VisualTargetKind.Nest) CheckNestArrival();
                return true;
            }
            EndBorder("Visible target route clear");
        }
        SteerTowards(direction);
        visualStepLimit = distance;
        if (Vector2.Dot(currentDirection, direction) < .5f) return true;
        float step = Mathf.Min(speed * Time.deltaTime, distance);
        // A safe goal may be clear while the intermediate turning heading is not.
        // Turn in place rather than re-entering a detour against that old heading.
        if (!routeClear || ObstacleFreeDistance(currentDirection, step, out _) >= step)
            MoveWithObstacles(currentDirection);
        if (visualTargetKind == VisualTargetKind.Nest) CheckNestArrival();
        return true;
    }

    [Header("Navigation Event Diagnostics")]
    [SerializeField] private bool debugNavigationEvents;
    [SerializeField, Min(1)] private int navigationEventLogLimit = 200;
    [SerializeField, Range(10f, 180f)] private float navigationDirectionEventAngle = 45f;
    private int navigationEventsLogged, navigationEntrySequence;
    private bool navigationHasEntry;
    private float navigationDistanceSinceEntry;
    private Vector2 navigationReportedBorderHeading;
    private string navigationLastExitReason = "None";

    void TrackNavigationDiagnosticTravel(Vector2 from, Vector2 to)
    {
        // Independent of borderDistance: continues measuring Direct movement
        // after an exit, including the step before a scent reversal occurs.
        if (navigationHasEntry) navigationDistanceSinceEntry += Vector2.Distance(from, to);
    }

    void LogNavigationEvent(string eventName, bool foodReversal = false,
        bool directionChanged = false, bool sideChanged = false,
        Vector2 goalBefore = default, Vector2 goalAfter = default, float previousEntryDistance = 0f)
    {
        if (!debugNavigationEvents || navigationEventsLogged >= Mathf.Max(1, navigationEventLogLimit)) return;
        navigationEventsLogged++;
        Debug.Log($"[Navigation ant={GetEntityId()} t={Time.time:F3} entry={navigationEntrySequence}] " +
            $"event={eventName} behavior={currentState} mode={(visualNavigationActive ? isFollowingBorder ? "Visual/FollowingBorder" : "Visual" : isFollowingBorder ? "FollowingBorder" : "Direct")} " +
            $"exitReason=\"{navigationLastExitReason}\" foodScentReversal={foodReversal} " +
            $"borderDirectionChanged={directionChanged} borderSideChanged={sideChanged} " +
            $"side={(borderSide > 0 ? "Left" : borderSide < 0 ? "Right" : "None")} " +
            $"distanceSinceEntry={navigationDistanceSinceEntry:F3} borderDistance={borderDistance:F3} " +
            $"previousEntryDistance={previousEntryDistance:F3} position={Position.ToString("F3")} " +
            $"obstacle={(currentBorderObstacle != null ? currentBorderObstacle.name : "None")} " +
            $"borderHeading={borderHeading.ToString("F3")} attempts={failedBorderAttempts} gradient={gradientStatus} confirmation={gradientTime:F2} " +
            $"goalBefore={goalBefore.ToString("F3")} goalAfter={goalAfter.ToString("F3")}", this);
    }

    void ObserveNavigationDirectionEvent()
    {
        if (!debugNavigationEvents || !isFollowingBorder ||
            navigationEventsLogged >= Mathf.Max(1, navigationEventLogLimit)) return;
        // Compare with the last reported heading so gradual corner turns count,
        // without emitting one message for every small steering correction.
        if (Vector2.Angle(navigationReportedBorderHeading, borderHeading) < navigationDirectionEventAngle) return;
        navigationReportedBorderHeading = borderHeading;
        LogNavigationEvent("BorderDirectionChanged", directionChanged: true);
    }

    ContactFilter2D ObstacleFilter()
    {
        var filter = new ContactFilter2D();
        // Ant bodies and trigger volumes are never solid obstacles.
        int mask = (obstacleLayerMask.value | (portal != null ? 1 << 6 : 0)) & ~(1 << gameObject.layer);
        int antLayerIndex = LayerMask.NameToLayer("Ant");
        if (antLayerIndex >= 0) mask &= ~(1 << antLayerIndex);
        filter.SetLayerMask(mask);
        filter.useTriggers = false;
        return filter;
    }

    float ObstacleFreeDistance(Vector2 direction, float distance, out Vector2 hitPoint)
    {
        float free = SenseObstacle(direction, distance, out var hit);
        hitPoint = hit.collider != null ? hit.point : Position + direction * distance;
        return free;
    }

    float SenseObstacle(Vector2 direction, float distance, out RaycastHit2D nearest)
    {
        nearest = default;
        int count = WorldContext.Physics(this).CircleCast(Position, portal != null ? PortalRadius : Mathf.Max(.01f, physicalRadius), direction,
            distance + Mathf.Max(.001f, obstacleClearance), ObstacleFilter(), obstacleHits);
        float free = distance;
        for (int i = 0; i < count; i++)
        {
            var hit = obstacleHits[i];
            if (hit.collider == null || hit.collider.attachedRigidbody == movementBody ||
                hit.collider.GetComponentInParent<AntMovement>() != null) continue;
            float allowed = Mathf.Max(0f, hit.distance - Mathf.Max(.001f, obstacleClearance));
            if (allowed <= free) { free = allowed; nearest = hit; }
        }
        // Saturation is conservative: never risk skipping an unreported solid.
        return count == obstacleHits.Length ? 0f : free;
    }

    bool MovementEndpointAllowed(Vector2 point)
    {
        if (pheromoneGrid != null && !pheromoneGrid.IsInsideGrid(point)) return false;
        return portalSteering || excavationController != null && excavationController.ControlsMovement ||
            currentState != AntState.Exploring && currentState != AntState.PersistentSearch ||
            IsExplorationStepAllowed(Position, point);
    }

    void MoveWithObstacles(Vector2 requestedDirection)
    {
        desiredMovement = requestedDirection.normalized;
        executedMovement = Vector2.zero;
        if (desiredMovement.sqrMagnitude < .001f || speed <= 0f) return;
        float step = speed * Time.deltaTime;
        if(excavationTravelActive&&!isFollowingBorder)step=Mathf.Min(step,Vector2.Distance(Position,excavationTravelGoal));
        if (portalSteering && !isFollowingBorder) step = Mathf.Min(step, Vector2.Distance(Position, portalGoal));
        if (visualNavigationActive && !isFollowingBorder) step = Mathf.Min(step, visualStepLimit);
        if (TrafficOwnsSteering)
        {
            // Keep the detour state intact. The shared commit sweeps each traffic candidate.
            CommitAntAwareMovement(isFollowingBorder ? borderHeading : desiredMovement, step);
            return;
        }
        if (currentState == AntState.FollowingFoodTrail && !isFollowingBorder && !visualNavigationActive)
            step *= Mathf.Lerp(.25f, 1f, Mathf.Clamp01(Vector2.Dot(currentDirection, trailHeading)));
        float sensing = Mathf.Max(step, obstacleDetectionDistance);
        if (portalSteering && !isFollowingBorder)
            sensing = Mathf.Min(sensing, Mathf.Max(step, Vector2.Distance(Position, portalGoal)));
        if(excavationTravelActive&&!isFollowingBorder)sensing=Mathf.Min(sensing,Mathf.Max(step,Vector2.Distance(Position,excavationTravelGoal)));
        float forwardFree = ObstacleFreeDistance(desiredMovement, sensing, out obstacleHitPoint);
        forwardBlocked = forwardFree < sensing;
        hasObstacleHit = forwardBlocked;
        if (isFollowingBorder || forwardBlocked)
        {
            if (!isFollowingBorder)
            {
                SenseObstacle(desiredMovement, sensing, out var hit);
                if (hit.collider != null) BeginBorder(hit);
            }
            if (isFollowingBorder) { MoveAlongBorder(step); return; }
        }
        Vector2 selected = desiredMovement;
        if (forwardBlocked)
        {
            if (!avoidanceActive) avoidanceSide = Random.value < .5f ? -1 : 1;
            bool holdSide = avoidanceActive && Time.time < avoidanceUntil;
            if (!avoidanceActive) avoidanceUntil = Time.time + Mathf.Max(.1f, avoidanceSideHoldSeconds);
            avoidanceActive = true;
            float best = float.NegativeInfinity;
            selected = Vector2.zero;
            for (int sidePass = 0; sidePass < 2; sidePass++)
            {
                if (sidePass == 1 && holdSide) break;
                int side = sidePass == 0 ? avoidanceSide : -avoidanceSide;
                for (int angle = 15; angle <= 120; angle += 15)
                {
                    Vector2 candidate = Quaternion.Euler(0f, 0f, side * angle) * desiredMovement;
                    float free = ObstacleFreeDistance(candidate, sensing, out _);
                    if (free < step || !MovementEndpointAllowed(Position + candidate * step)) continue;
                    float score = free / sensing + Vector2.Dot(candidate, desiredMovement) * .6f + (side == avoidanceSide ? .25f : 0f);
                    if (score > best) { best = score; selected = candidate; }
                }
                if (selected.sqrMagnitude > 0f)
                {
                    if (avoidanceSide != side) avoidanceUntil = Time.time + Mathf.Max(.1f, avoidanceSideHoldSeconds);
                    avoidanceSide = side;
                    break;
                }
            }
            if (selected.sqrMagnitude < .001f)
            {
                if (Time.time >= nextObstacleFailure && !excavationTravelActive &&
                    (currentState == AntState.Exploring || currentState == AntState.PersistentSearch))
                {
                    nextObstacleFailure = Time.time + Mathf.Max(.1f, obstacleFailureInterval);
                    SearchFailed();
                    if (currentState == AntState.Exploring && explorationFrustration >= persistenceThreshold)
                        BeginPersistentSearch();
                }
                return;
            }
            // Smooth when possible; hard sweep below always protects the footprint.
            Vector2 smoothed = Vector3.RotateTowards(currentDirection, selected,
                explorationTurnSpeed * Mathf.Deg2Rad * Time.deltaTime, 0f);
            if (smoothed.sqrMagnitude > .001f && ObstacleFreeDistance(smoothed.normalized, step, out _) >= step)
                selected = smoothed.normalized;
        }
        else if (Time.time >= avoidanceUntil) avoidanceActive = false;

        CommitAntAwareMovement(selected, step);
    }


    private readonly Collider2D[] nearbyAntColliders = new Collider2D[64];
    private readonly Collider2D[] antSidestepSolids = new Collider2D[8];
    private readonly AntMovement[] nearbyAntOwners = new AntMovement[64];
    private readonly Vector2[] nearbyAntPositions = new Vector2[64];
    private readonly float[] nearbyAntRadii = new float[64];
    private int nearbyAntCount;
    private bool antMovementAdjusted, antMovementBlocked;
    private CircleCollider2D antFootprintCollider;

    float AntFootprintRadius()
    {
        if (antFootprintCollider == null) TryGetComponent(out antFootprintCollider);
        float radius = Mathf.Max(.01f, physicalRadius);
        if (antFootprintCollider != null && antFootprintCollider.enabled)
        {
            Vector3 scale = antFootprintCollider.transform.lossyScale;
            float shapeRadius = antFootprintCollider.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
            float offset = ((Vector2)antFootprintCollider.transform.TransformVector(antFootprintCollider.offset)).magnitude;
            radius = Mathf.Max(radius, shapeRadius + offset);
        }
        return radius;
    }

    bool GatherNearbyAnts(float step, float ownRadius)
    {
        var filter = new ContactFilter2D();
        int namedAntLayer = LayerMask.NameToLayer("Ant");
        int mask = antLayer.value;
        if (namedAntLayer >= 0) mask |= 1 << namedAntLayer;
        if (mask == 0) mask = 1 << gameObject.layer;
        filter.SetLayerMask(mask);
        filter.useTriggers = true; // Existing ant contact circles are triggers.
        int count = WorldContext.Physics(this).OverlapCircle(Position, Mathf.Max(antDetectionRadius, ownRadius) + step + ownRadius,
            filter, nearbyAntColliders);
        nearbyAntCount = 0;
        for (int i = 0; i < count; i++)
        {
            Collider2D collider = nearbyAntColliders[i];
            AntMovement other = collider.GetComponentInParent<AntMovement>();
            if (other == null || other == this) continue;
            int index = 0;
            while (index < nearbyAntCount && nearbyAntOwners[index] != other) index++;
            // Use authoritative body positions, including earlier ants' moves this tick.
            Vector2 center = other.Position;
            float radius = other.AntFootprintRadius();
            if (collider is CircleCollider2D circle)
            {
                Vector3 scale = circle.transform.lossyScale;
                float shapeRadius = circle.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
                radius = Mathf.Max(radius, shapeRadius + Vector2.Distance(
                    circle.transform.TransformPoint(circle.offset), other.transform.position));
            }
            else
                radius = Mathf.Max(radius, collider.bounds.extents.magnitude +
                    Vector2.Distance(collider.bounds.center, other.transform.position));
            if (index == nearbyAntCount)
            {
                nearbyAntOwners[index] = other;
                nearbyAntPositions[index] = center;
                nearbyAntRadii[index] = radius;
                nearbyAntCount++;
            }
            else nearbyAntRadii[index] = Mathf.Max(nearbyAntRadii[index], radius);
        }
        // A saturated query cannot certify safety; yield rather than ignore unseen peers.
        bool complete = count < nearbyAntColliders.Length;
        excavationController?.ObserveExcavationPeerQuery(complete ? nearbyAntCount : (int?)null);
        return complete;
    }

    Vector2 CoincidentAntSeparation(AntMovement other)
    {
        int ownId = GetEntityId().GetHashCode(), otherId = other.GetEntityId().GetHashCode();
        uint pair = unchecked((uint)Mathf.Min(ownId, otherId) * 2654435761u ^ (uint)Mathf.Max(ownId, otherId));
        float angle = (pair % 360u) * Mathf.Deg2Rad;
        Vector2 axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        return ownId < otherId ? axis : -axis;
    }

    float SafeAntTravel(Vector2 direction, float travel, float ownRadius, out AntMovement blocker)
    {
        blocker = null;
        for (int i = 0; i < nearbyAntCount; i++)
        {
            Vector2 delta = nearbyAntPositions[i] - Position;
            float combined = ownRadius + nearbyAntRadii[i] + Mathf.Max(.001f, antSeparationClearance);
            float squared = delta.sqrMagnitude;
            float projection = Vector2.Dot(delta, direction);
            if (squared < combined * combined)
            {
                // Existing overlaps may only separate, never deepen or teleport.
                if (projection > .00001f) { blocker = nearbyAntOwners[i]; return 0f; }
                continue;
            }
            if (projection <= 0f) continue;
            float lateralSquared = squared - projection * projection;
            if (lateralSquared >= combined * combined) continue;
            float contact = projection - Mathf.Sqrt(Mathf.Max(0f, combined * combined - lateralSquared));
            float allowed = Mathf.Max(0f, contact - .001f);
            if (allowed >= travel) continue;
            travel = allowed;
            blocker = nearbyAntOwners[i];
        }
        return travel;
    }

    bool SolidEndpointClear(Vector2 point, float radius = 0f)
    {
        radius = Mathf.Max(.01f, radius > 0f ? radius : physicalRadius);
        // Circle casts have a small grazing-contact tolerance. Check the final
        // footprint at traffic sidesteps and along excavated soil boundaries.
        int count = WorldContext.Physics(this).OverlapCircle(point, radius + .002f,
            ObstacleFilter(), antSidestepSolids);
        if (count == antSidestepSolids.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var solid = antSidestepSolids[i];
            if (solid.attachedRigidbody == movementBody || solid.GetComponentInParent<AntMovement>() != null) continue;
            if (Vector2.Distance(solid.ClosestPoint(point), point) < radius + .001f) return false;
        }
        return true;
    }

    [System.Flags]
    private enum MovementRestriction { None = 0, Terrain = 1, Ant = 2, Navigation = 4, QuerySaturated = 8 }

    float SafeLocalTravel(Vector2 direction, float step, float ownRadius) =>
        EvaluateLocalTravel(direction, step, ownRadius, out _, out _);

    float EvaluateLocalTravel(Vector2 direction, float step, float ownRadius,
        out MovementRestriction restriction, out AntMovement blocker)
    {
        float terrain = ObstacleFreeDistance(direction, step, out _);
        float ants = SafeAntTravel(direction, step, ownRadius, out blocker);
        restriction = terrain < step ? MovementRestriction.Terrain : MovementRestriction.None;
        if (blocker != null) restriction |= MovementRestriction.Ant;
        float travel = Mathf.Min(terrain, ants);
        if (travel > 0f)
        {
            bool clear = SolidEndpointClear(Position + direction * travel);
            if (!clear) restriction |= MovementRestriction.Terrain;
            for (int attempt = 0; attempt < 6 && !clear; attempt++)
            { travel *= .5f; clear = SolidEndpointClear(Position + direction * travel); }
            if (!clear) return 0f;
        }
        if (MovementEndpointAllowed(Position + direction * travel)) return travel;
        restriction |= MovementRestriction.Navigation;
        return 0f;
    }

    [Header("Food Trail Detection")]
    [SerializeField, Min(0f)] private float foodTrailDetectionRadius = 1.5f;
    [SerializeField, Min(0f)] private float foodTrailDetectionThreshold = .05f;
    [SerializeField, Min(.05f)] private float foodTrailDetectionInterval = .4f;
    [SerializeField] private bool logFoodTrailDetection;
    private float foodTrailDetectionTimer;
    private bool foodTrailNearby;
    private float strongestDetectedFoodTrail;
    private Vector2 detectedFoodTrailDirection;
    public bool FoodTrailNearby => foodTrailNearby;
    public float StrongestDetectedFoodTrail => strongestDetectedFoodTrail;
    public Vector2 DetectedFoodTrailDirection => detectedFoodTrailDirection;
    public string FoodTrailDetectionStatus => $"Eligible: {CanDetectFoodTrails}\nNearby trail: {foodTrailNearby}\nStrongest concentration: {strongestDetectedFoodTrail:F3}\nLocal direction: {detectedFoodTrailDirection.ToString("F2")}";

    private bool CanDetectFoodTrails => carriedFoodAmount > 0f && IsHomeSeeking || carriedFoodAmount <= 0f &&
        (currentState == AntState.Exploring || currentState == AntState.SearchingForUnexplored ||
         currentState == AntState.PersistentSearch || currentState == AntState.FollowingScent ||
         currentState == AntState.ReturningToFood || currentState == AntState.FollowingFoodTrail);

    void ClearFoodTrailDetection()
    {
        foodTrailNearby = false;
        strongestDetectedFoodTrail = 0f;
        detectedFoodTrailDirection = Vector2.zero;
        foodTrailDetectionTimer = 0f;
    }

    void UpdateFoodTrailDetection()
    {
        // Task-relevant trail sensing; vision still has first priority.
        if (!CanDetectFoodTrails || pheromoneGrid == null)
        { ClearFoodTrailDetection(); return; }
        foodTrailDetectionTimer -= Time.deltaTime;
        if (foodTrailDetectionTimer > 0f) return;
        foodTrailDetectionTimer = Mathf.Max(.05f, foodTrailDetectionInterval);
        bool wasNearby = foodTrailNearby;
        foodTrailNearby = pheromoneGrid.TrySenseFoodTrail(Position, foodTrailDetectionRadius,
            foodTrailDetectionThreshold, out strongestDetectedFoodTrail, out detectedFoodTrailDirection);
        if (foodTrailNearby) TryBeginFoodTrailFollowing();
        if (!logFoodTrailDetection || wasNearby == foodTrailNearby) return;
        if (foodTrailNearby)
            Debug.Log($"[FoodTrail ant={GetEntityId()}] detected strength={strongestDetectedFoodTrail:F3} " +
                $"direction={detectedFoodTrailDirection.ToString("F2")}", this);
        else
            Debug.Log($"[FoodTrail ant={GetEntityId()}] lost", this);
    }

    [Header("Food Trail Following")]
    [SerializeField, Min(0f)] private float foodTrailInitialHomeInfluence = 6f;
    [SerializeField, Min(0f)] private float foodTrailHomeInfluence = .35f;
    [SerializeField, Min(0f)] private float foodTrailDirectionalPersistence = 2.5f;
    [SerializeField, Min(0f)] private float foodTrailStrengthInfluence = 1f;
    [SerializeField, Min(.1f)] private float foodTrailSampleDistance = 1f;
    [SerializeField, Min(.1f)] private float foodTrailReacquisitionTimeout = 6f;
    private enum FoodTrailPhase { None, Approaching, Traveling, Reacquiring }
    private FoodTrailPhase trailPhase;
    private Vector2 trailHeading, trailLoopStart, trailLoopHeading, failedTrailPosition;
    private float trailSteeringTimer, trailRecoveryElapsed, trailTravelDistance, failedTrailUntil;
    private bool trailJoined, trailBorderRouteValid, trailLeftLoopStart, trailReturningHome, trailRejectedNestReturn;
    private AntState trailResumeState;
    private PheromoneGrid returnTrailGrid;
    private ulong returnTrailGeneration;
    private bool returnTrailSnapshotValid;

    void CaptureReturnTrailSnapshot()
    {
        returnTrailGrid = pheromoneGrid;
        returnTrailGeneration = pheromoneGrid != null ? pheromoneGrid.FoodTrailGeneration : 0;
        returnTrailSnapshotValid = true;
    }

    void EnsureReturnTrailSnapshot()
    {
        if (!returnTrailSnapshotValid || returnTrailGrid != pheromoneGrid) CaptureReturnTrailSnapshot();
    }

    float FollowingTrailStrength(Vector2 point) => trailReturningHome
        ? pheromoneGrid.GetEstablishedFoodTrailStrength(point, returnTrailGeneration)
        : pheromoneGrid.GetFoodTrailStrength(point);
    public string FoodTrailFollowingStatus => $"Route: {(trailReturningHome ? "Inbound" : "Outbound")}    Stage: {trailPhase}\nCommitted direction: {trailHeading.ToString("F2")}\nTravel: {trailTravelDistance:F1}    Recovery: {trailRecoveryElapsed:F1}s";

    void LogFoodTrailTransition(string message)
    {
        if (logFoodTrailDetection) Debug.Log($"[FoodTrail ant={GetEntityId()}] {message}", this);
    }

    float TrailSampleDistance => Mathf.Max(Mathf.Max(.1f, foodTrailSampleDistance), pheromoneGrid.cellSize);

    Vector2 TryBeginFoodTrailFollowing()
    {
        bool inbound = carriedFoodAmount > 0f && IsHomeSeeking;
        if (inbound) EnsureReturnTrailSnapshot();
        if (pheromoneGrid == null || isFollowingBorder || visualTargetKind != VisualTargetKind.None || currentState == AntState.FollowingFoodTrail ||
            (!inbound && (carriedFoodAmount > 0f || !IsFoodSearching))) return Vector2.zero;
        // Existing scent/memory tasks only yield to an established local ribbon.
        bool needsEstablishedRoute = inbound || currentState == AntState.FollowingScent || currentState == AntState.ReturningToFood;
        bool oldPolarity = trailReturningHome;
        trailReturningHome = inbound;
        Vector2 selected = Vector2.zero;
        if (needsEstablishedRoute && !TrySelectFoodTrailDirection(true, out selected))
        { trailReturningHome = oldPolarity; return Vector2.zero; }
        float retryRadius = Mathf.Max(foodTrailDetectionRadius, TrailSampleDistance * 2f);
        if (Time.time < failedTrailUntil && Vector2.Distance(Position, failedTrailPosition) <= retryRadius) return Vector2.zero;
        trailResumeState = currentState;
        StopScentInvestigation(false); // An established route outranks extended investigation.
        currentState = AntState.FollowingFoodTrail;
        trailPhase = FoodTrailPhase.Approaching;
        trailHeading = detectedFoodTrailDirection.sqrMagnitude > .001f ? detectedFoodTrailDirection : currentDirection;
        trailSteeringTimer = trailRecoveryElapsed = trailTravelDistance = 0f;
        trailJoined = trailBorderRouteValid = trailLeftLoopStart = false;
        boundaryTurning = sniffingAtBoundary = committedAfterSniff = false;
        LogFoodTrailTransition("Approaching food trail");
        return selected;
    }

    bool TrySelectFoodTrailDirection(bool initial, out Vector2 selected)
    {
        selected = Vector2.zero;
        trailRejectedNestReturn = false;
        float best = float.NegativeInfinity;
        float distance = TrailSampleDistance;
        Vector2 localNest = Vector2.zero;
        bool seesDepartureNest = !trailReturningHome && visionRadius > 0f &&
            visionSensor.TryObserve(NestVisualAnchor, null, Position, visionRadius, ObstacleFilter(), movementBody, out localNest);
        Vector2 outward = homeVector.sqrMagnitude > homeVectorExhaustionThreshold * homeVectorExhaustionThreshold
            ? homeVector.normalized * (trailReturningHome ? 1f : -1f) : currentDirection.normalized;
        if (initial && !trailReturningHome && homeVector.sqrMagnitude <= homeVectorExhaustionThreshold * homeVectorExhaustionThreshold && hasRememberedFood &&
            (rememberedFoodDestination + homeVector).sqrMagnitude > .001f)
            outward = (rememberedFoodDestination + homeVector).normalized;
        if (initial && seesDepartureNest && (Position - localNest).sqrMagnitude > nestArrivalRadius * nestArrivalRadius)
            outward = (Position - localNest).normalized;
        if (outward.sqrMagnitude < .001f) outward = Vector2.up;
        float homeWeight = initial ? foodTrailInitialHomeInfluence : Mathf.Lerp(foodTrailInitialHomeInfluence,
            foodTrailHomeInfluence, Mathf.Clamp01(trailTravelDistance / (distance * 3f)));
        for (int i = 0; i < 16; i++)
        {
            float angle = i * Mathf.PI / 8f;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float alignment = Vector2.Dot(direction, trailHeading);
            // A fresh return join must offer progress toward estimated home,
            // not merely win the score as the only route back along our deposits.
            if (initial && trailReturningHome && Vector2.Dot(direction, outward) <= .25f) continue;
            // Keep the chosen polarity; curves may turn toward home without a reversal.
            if (!initial && alignment < -.25f) continue;
            float near = FollowingTrailStrength(Position + direction * distance * .5f);
            float middle = FollowingTrailStrength(Position + direction * distance);
            float far = FollowingTrailStrength(Position + direction * distance * 1.5f);
            float threshold = Mathf.Max(.00001f, foodTrailDetectionThreshold);
            if (near < threshold || middle < threshold || far < threshold) continue;
            if (!MovementEndpointAllowed(Position + direction * distance) ||
                ObstacleFreeDistance(direction, distance, out _) < distance) continue;
            if (seesDepartureNest)
            {
                Vector2 away = Position - localNest;
                float towardDistance = Mathf.Clamp(Vector2.Dot(-away, direction), 0f, distance * 1.5f);
                bool reenters = away.magnitude > nestArrivalRadius &&
                    (away + direction * towardDistance).sqrMagnitude <= nestArrivalRadius * nestArrivalRadius;
                if (reenters || initial && away.sqrMagnitude > nestArrivalRadius * nestArrivalRadius && Vector2.Dot(direction, away) < 0f)
                { trailRejectedNestReturn = true; continue; }
            }
            float strength = (near + middle + far) / (3f * Mathf.Max(.00001f, pheromoneGrid.foodTrailMaxStrength));
            float persistence = initial ? .35f : foodTrailDirectionalPersistence;
            float score = 3f + strength * foodTrailStrengthInfluence + alignment * persistence +
                Vector2.Dot(direction, outward) * homeWeight;
            if (score <= best) continue;
            best = score;
            // Aim partway toward the next cell center to stay on the ribbon,
            // rather than chasing the strongest cell beside or behind the ant.
            Vector2 target = Position + direction * distance;
            Vector2 origin = pheromoneGrid.transform.position;
            Vector2 cell = (target - origin) / pheromoneGrid.cellSize;
            Vector2 center = origin + new Vector2(Mathf.Floor(cell.x) + .5f, Mathf.Floor(cell.y) + .5f) * pheromoneGrid.cellSize;
            Vector2 lateral = center - target;
            lateral -= direction * Vector2.Dot(lateral, direction);
            selected = (direction * distance + Vector2.ClampMagnitude(lateral * (trafficPassing ? .05f : .35f), distance * .2f)).normalized;
        }
        return selected.sqrMagnitude > .001f;
    }

    void SetFoodTrailTravel(bool initial, bool afterBorder = false)
    {
        bool recovered = trailPhase == FoodTrailPhase.Reacquiring || afterBorder;
        if (!trailJoined)
        {
            trailJoined = true;
            trailTravelDistance = 0f;
            trailLoopStart = Position;
            trailLoopHeading = trailHeading;
            trailLeftLoopStart = false;
            LogFoodTrailTransition("Initial trail direction selected");
        }
        if (trailPhase != FoodTrailPhase.Traveling || afterBorder)
            LogFoodTrailTransition(recovered && !initial ? "Food trail reacquired" : "Following food trail");
        trailPhase = FoodTrailPhase.Traveling;
        trailRecoveryElapsed = 0f;
    }

    void AbandonFoodTrail(string reason)
    {
        failedTrailPosition = Position;
        failedTrailUntil = Time.time + Mathf.Max(.1f, foodTrailReacquisitionTimeout) * 2f;
        if (isFollowingBorder) EndBorder("Food trail abandoned");
        trailPhase = FoodTrailPhase.None;
        trailBorderRouteValid = false;
        if (trailReturningHome)
        {
            currentState = AntState.ReturningToNest;
            nestScentCheckTimer = 0f;
        }
        else
        {
            currentState = trailResumeState == AntState.ReturningToFood ? AntState.ReturningToFood : AntState.Exploring;
            CheckForFoodScent();
            if (currentState == AntState.Exploring) ResumeExploration();
            if (trailHeading.sqrMagnitude > .001f)
                generalDirection = currentState == AntState.FollowingScent ? (Vector2)transform.InverseTransformDirection(trailHeading) : trailHeading;
        }
        scentCheckTimer = 0f;
        boundaryTurning = sniffingAtBoundary = committedAfterSniff = false;
        LogFoodTrailTransition("Food trail abandoned - fallback " + currentState + " (" + reason + ")");
    }

    void FollowFoodTrail()
    {
        if (trailReturningHome && carriedFoodAmount <= 0f) { AbandonFoodTrail("Load lost"); return; }
        if (!trailReturningHome && carriedFoodAmount > 0f) { currentState = AntState.ReturningToNest; return; }
        if (trailReturningHome && CheckNestArrival()) return;
        if (pheromoneGrid == null || pheromoneGrid.cellSize <= 0f) { AbandonFoodTrail("Grid unavailable"); return; }
        trailSteeringTimer -= Time.deltaTime;
        if (trailSteeringTimer <= 0f)
        {
            trailSteeringTimer = Mathf.Max(.05f, foodTrailDetectionInterval);
            // Keep local scent awareness without running scent steering or state changes.
            if (!trailReturningHome)
            {
                var sources = FoodScent.ActiveSources;
                float strongest = 0f;
                for (int i = 0; i < sources.Count; i++)
                {
                    if (!WorldContext.Same(this, sources[i])) continue;
                    float strength = sources[i].GetScentStrength(Position);
                    if (strength > strongest) { strongest = strength; trackedFoodScent = sources[i]; }
                }
            }
            bool localTrail = pheromoneGrid.TrySenseFoodTrail(Position, foodTrailDetectionRadius,
                foodTrailDetectionThreshold, out _, out Vector2 nearbyDirection,
                trailReturningHome ? returnTrailGeneration : ulong.MaxValue);
            bool onTrail = FollowingTrailStrength(Position) >= Mathf.Max(.00001f, foodTrailDetectionThreshold);
            bool viable = TrySelectFoodTrailDirection(!trailJoined, out Vector2 selected);
            if (!viable && trailRejectedNestReturn)
            { AbandonFoodTrail("Local trail leads back into visible nest"); return; }
            trailBorderRouteValid = viable && onTrail;
            if (viable && (onTrail || trailJoined))
            {
                trailHeading = selected;
                if (!isFollowingBorder) SetFoodTrailTravel(!trailJoined);
                else if (trailBorderRouteValid) trailRecoveryElapsed = 0f; // Productive boundary contact.
            }
            else if (!trailJoined && localTrail)
            {
                if (nearbyDirection.sqrMagnitude > .001f) trailHeading = nearbyDirection;
            }
            else
            {
                if (trailPhase != FoodTrailPhase.Reacquiring)
                {
                    trailPhase = FoodTrailPhase.Reacquiring;
                    trailRecoveryElapsed = 0f;
                    LogFoodTrailTransition("Food trail lost");
                }
                // Brief, forward-biased local search; never turn back to the old peak.
                if (localTrail && Vector2.Dot(nearbyDirection, trailHeading) > 0f)
                    trailHeading = (trailHeading * .8f + nearbyDirection * .2f).normalized;
            }
            generalDirection = trailHeading;
        }
        if (trailPhase != FoodTrailPhase.Traveling || isFollowingBorder && !trailBorderRouteValid)
        {
            trailRecoveryElapsed += Time.deltaTime;
            if (trailRecoveryElapsed >= Mathf.Max(.1f, foodTrailReacquisitionTimeout))
            { AbandonFoodTrail("No continuous local trail"); return; }
        }
        Vector2 before = Position;
        SteerTowards(trailHeading);
        MoveWithObstacles(currentDirection);
        if (trailJoined) trailTravelDistance += Vector2.Distance(before, Position);
        if (trailReturningHome && CheckNestArrival()) return;
        if (currentState != AntState.FollowingFoodTrail || !trailJoined || isFollowingBorder) return;
        float loopRadius = Mathf.Max(.5f, pheromoneGrid.cellSize);
        float displacement = Vector2.Distance(Position, trailLoopStart);
        if (displacement > loopRadius * 2f) trailLeftLoopStart = true;
        if (trailLeftLoopStart && trailTravelDistance >= Mathf.Max(8f, TrailSampleDistance * 6f) &&
            displacement < loopRadius && Vector2.Dot(trailHeading, trailLoopHeading) > .5f)
            AbandonFoodTrail("Likely trail circuit");
    }

    private bool foodTrailTripActive;
    private float foodTrailDistanceToNextDrop;

    void DepositFoodTrailForMovement(Vector2 from, Vector2 displacement, AntState movementState)
    {
        // Use the movement's starting behavior so the final nest-arrival segment
        // is recorded before EnterNest deposits the load. Border mode is orthogonal.
        bool loadedReturn = carriedFoodAmount > 0f &&
            (movementState == AntState.ReturningToNest || movementState == AntState.FollowingNestScent ||
             movementState == AntState.FollowingFoodTrail && trailReturningHome);
        if (!loadedReturn || pheromoneGrid == null || pheromoneGrid.cellSize <= 0f)
        {
            if (carriedFoodAmount <= 0f) returnTrailSnapshotValid = false;
            foodTrailTripActive = false;
            foodTrailDistanceToNextDrop = 0f;
            return;
        }
        EnsureReturnTrailSnapshot(); // Capture before this trip creates any new cells.
        float distance = displacement.magnitude;
        if (distance <= .00001f) return;
        if (!foodTrailTripActive)
        {
            foodTrailTripActive = true;
            foodTrailDistanceToNextDrop = 0f;
        }
        float spacing = Mathf.Max(.001f, pheromoneGrid.cellSize * .5f);
        Vector2 direction = displacement / distance;
        while (foodTrailDistanceToNextDrop <= distance)
        {
            pheromoneGrid.AddFoodTrailPheromone(from + direction * foodTrailDistanceToNextDrop,
                pheromoneGrid.foodTrailDepositStrength);
            foodTrailDistanceToNextDrop += spacing;
        }
        foodTrailDistanceToNextDrop -= distance;
    }

    void DepositExplorationForMovement(Vector2 displacement)
    {
        if (displacement.sqrMagnitude <= .00000001f || carriedFoodAmount > 0f || pheromoneGrid == null) return;
        // Both moving time and traveled distance are required, preventing buildup
        // from tiny clipped movements against a collider.
        explorationDropTimer += Time.deltaTime;
        depositionTravel += displacement.magnitude;
        float interval = Mathf.Max(.01f, explorationDropTime);
        if (explorationDropTimer < interval || depositionTravel < Mathf.Max(.05f, speed * interval * .5f)) return;
        pheromoneGrid.AddExplorationPheromone(Position, explorationDropAmount);
        explorationDropTimer = 0f;
        depositionTravel = 0f;
    }

    void OnDrawGizmosSelected()
    {
        DrawTrafficDebug();
        if (showActiveSniffRadius)
        {
            Gizmos.color = new Color(.7f, .4f, 1f, .5f);
            Gizmos.DrawWireSphere(Application.isPlaying ? new Vector3(Position.x, Position.y, transform.position.z) : transform.position, activeSensorySniffRadius);
        }
        if (showVisionRadius)
        {
            Gizmos.color = new Color(.3f, .8f, 1f, .7f);
            Vector3 eye = Application.isPlaying ? new Vector3(Position.x, Position.y, transform.position.z) : transform.position;
            Gizmos.DrawWireSphere(eye, visionRadius);
            if (Application.isPlaying && visualTargetKind != VisualTargetKind.None)
                Gizmos.DrawLine(eye, new Vector3(visibleTargetPoint.x, visibleTargetPoint.y, eye.z));
        }
        if (!showObstacleDebug) return;
        Vector3 origin = Application.isPlaying ? new Vector3(Position.x, Position.y, transform.position.z) : transform.position;
        Gizmos.color = Color.white;
        Gizmos.DrawWireSphere(origin, physicalRadius);
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(origin, origin + (Vector3)desiredMovement * obstacleDetectionDistance);
        Gizmos.DrawWireSphere(origin + (Vector3)desiredMovement * obstacleDetectionDistance, physicalRadius);
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(origin, origin + (Vector3)executedMovement * obstacleDetectionDistance);
        if (currentState == AntState.FollowingFoodTrail)
        {
            Gizmos.color = new Color(1f, .55f, .05f);
            Gizmos.DrawLine(origin, origin + (Vector3)trailHeading * foodTrailSampleDistance);
        }
        if (hasObstacleHit) { Gizmos.color = Color.red; Gizmos.DrawSphere(new Vector3(obstacleHitPoint.x, obstacleHitPoint.y, origin.z), .05f); }
        if (isFollowingBorder)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(new Vector3(borderStartPosition.x, borderStartPosition.y, origin.z), borderLoopPositionTolerance);
            Gizmos.DrawLine(origin, origin + (Vector3)borderNormal * obstacleDetectionDistance);
            Gizmos.DrawWireSphere(origin, physicalRadius + borderClearance);
        }
#if UNITY_EDITOR
        UnityEditor.Handles.Label(origin + Vector3.down * .3f,
            $"Border: {isFollowingBorder}  Avoidance: {avoidanceActive}  Side: {((isFollowingBorder ? borderSide : avoidanceSide) < 0 ? "Right" : "Left")}  Forward blocked: {forwardBlocked}");
#endif
    }

    [Header("Ant Avoidance")]
    public float antDetectionRadius = 0.8f;
    public float antAvoidanceStrength = 1.5f;
    public LayerMask antLayer;
    [SerializeField, Min(.001f)] private float antSeparationClearance = .02f;

    // Fraction of the visible frontier that must be unexplored to justify expansion.
    // Higher ambition lowers this requirement. Not a random probability.

    [Header("Exploration pheromone")]
    public float explorationDropTime = 0.5f;
    public float explorationDropAmount = 0.1f;

    [Header("Food scent")]
    public float scentCheckTime = 0.5f;
    public float scentTurnAngle = 45f;

    [Header("Nest return")]
    [Min(0f)] public float nestArrivalRadius = .3f;

    [Min(0.001f)] public float homeVectorExhaustionThreshold = 0.1f;

    [Header("Navigation Estimation")]
    [SerializeField, Range(0f, 20f)] private float maxDirectionErrorDegrees = 5f;
    [SerializeField, Range(0f, 0.3f)] private float maxDistanceErrorFraction = 0.1f;
    [SerializeField, Min(0.1f)] private float estimationUpdateInterval = 1f;

    [Header("Landmark Observation")]
    [SerializeField, Min(0.05f)] private float landmarkCheckInterval = 0.5f;

    [Header("Landmark Spatial Memory (Observation Only)")]
    [SerializeField, Range(0f, 20f)] private float landmarkBearingErrorDegrees = 3f;
    [SerializeField, Range(0f, 0.3f)] private float landmarkDistanceErrorFraction = 0.08f;
    [SerializeField, Min(0f)] private float landmarkUncertaintyPerUnit = 0.02f;
    [SerializeField, Min(0.1f)] private float landmarkIndependentBaseline = 2f;
    [SerializeField, Min(0.1f)] private float maximumLandmarkObservationUncertainty = 3f;

    private readonly AntLandmarkMemory landmarkMemory = new AntLandmarkMemory();
    private readonly List<LandmarkObservation> landmarkObservations = new List<LandmarkObservation>();
    private System.Random landmarkObservationRandom;
    private float landmarkPathUncertainty;
    private int landmarkObservationSequence;
    private int landmarkOrientationEpoch;
    private int landmarkJourney;
    private Quaternion lastLandmarkObservationRotation;
    private bool landmarkConfirmedNestArrival;
    public AntLandmarkMemory LandmarkMemory => landmarkMemory;
    public Vector2 PathIntegrationHomeVector => homeVector;
    public Vector2 DiagnosticNestPosition => nestPosition;
    private float lastLandmarkSampleTime = float.NegativeInfinity;

    // Diagnostic inference never updates movement or draws new random samples.
    public bool TryGetLandmarkHomeEstimate(LandmarkMapSnapshot map, out LandmarkHomeEstimate estimate)
    {
        estimate = default;
        if (!isActiveAndEnabled || Time.time - lastLandmarkSampleTime > Mathf.Max(0.05f, landmarkCheckInterval))
            return false;
        return map.TryEstimateHome(landmarkObservations, landmarkObservationSequence,
            maximumLandmarkObservationUncertainty, out estimate);
    }

    private readonly HashSet<Landmark> rememberedLandmarks = new HashSet<Landmark>();
    private readonly HashSet<Landmark> detectedLandmarks = new HashSet<Landmark>();
    private static readonly System.Predicate<Landmark> inactiveLandmark =
        landmark => landmark == null || !landmark.isActiveAndEnabled;
    private static readonly System.Predicate<Landmark> destroyedLandmark = landmark => landmark == null;
    private float landmarkCheckTimer;
    private int landmarkRegistrySession = -1;

    [Header("Temporary Exploration Diagnostics")]
    [SerializeField] private bool debugExplorationLoops = false;
    [SerializeField, Min(0.1f)] private float diagnosticWindowSeconds = 10f;
    [SerializeField, Min(0f)] private float diagnosticMinimumTravel = 8f;
    [SerializeField, Min(0f)] private float diagnosticMaximumNetDisplacement = 3f;
    [SerializeField, Min(1)] private int diagnosticSniffCycles = 6;
    [SerializeField, Min(1)] private int diagnosticMaxLogsPerAnt = 20;

    private bool diagnosticWindowStarted;
    private Vector2 diagnosticWindowStart;
    private float diagnosticWindowElapsed;
    private float diagnosticWindowTravel;
    private int diagnosticCyclesRemaining;
    private int diagnosticCycleNumber;
    private int diagnosticLogsEmitted;
    private int diagnosticBlockedSteps;
    private int diagnosticGridBlockedSteps;
    private int diagnosticRadiusBlockedSteps;

    private struct ExplorationDiagnosticDecision
    {
        public float rangeBefore, frontierFraction, requiredFraction;
        public Vector2 generalBefore, frontierHeading, frontierTarget, preFinalHeading;
        public int validSamples, arcLength;
        public bool frontierFound, persistentFallback, boundaryAtStart, boundaryWasActive;
        public bool nearLimit, frontierBeyondRange, expansionAttempted, expansionGranted;
        public bool frontierSegmentRejected, finalLookaheadRejected;
    }

    private bool DiagnosticCaptureActive => debugExplorationLoops && diagnosticCyclesRemaining > 0 &&
        diagnosticLogsEmitted < Mathf.Max(1, diagnosticMaxLogsPerAnt);

    [Header("Exploration Persistence")]
    [SerializeField, Range(0f, 1f)] private float explorationFrustration = 0f;
    [SerializeField, Range(0f, 1f)] private float failureGain = .16f;
    [SerializeField, Range(0f, 1f)] private float progressRelief = .15f;
    [SerializeField, Range(0f, 1f)] private float persistenceThreshold = .2f;
    [SerializeField, Range(0f, 1f)] private float abandonmentThreshold = .9f;
    [SerializeField, Min(.1f)] private float relocationDistance = 8f;
    [SerializeField, Min(.1f)] private float maximumRelocationDistance = 15f;
    private float committedRelocationDistance;
    [SerializeField, Min(.1f)] private float persistentDistanceLimit = 24f;
    [SerializeField, Min(1)] private int minimumProgressCells = 3;
    [SerializeField, Min(.1f)] private float progressWindowDistance = 6f;
    [SerializeField, Min(0f)] private float nestRestSeconds = 3f;
    [SerializeField, Min(.1f)] private float failedLocationRadius = 2f;
    [SerializeField, Min(1f)] private float failedMemorySeconds = 90f;
    [SerializeField, Range(1, 16)] private int failedMemoryCapacity = 6;
    private struct SearchFailure { public Vector2 position; public float expires; }
    private readonly List<SearchFailure> searchFailures = new List<SearchFailure>();
    private readonly HashSet<Vector2Int> discoveryCells = new HashSet<Vector2Int>();
    private int discoveries, failures, windowDiscoveries;
    private float searchDistance, legDistance, windowDistance, restTimer, boundaryPenaltyTime;
    private bool returningFrustrated, worthwhileFrontier;
    public string ExplorationStatus => $"Current state: {currentState}\nFrustration: {explorationFrustration:F2}\nSuccessful discoveries: {discoveries}\nFailed search attempts: {failures}\nPersistent search distance: {searchDistance:F1}\nRecent failed locations: {searchFailures.Count}\nReturn reason: {(returningFrustrated ? "Unproductive exploration" : carriedFoodAmount > 0f ? "Food delivery" : "None")}";

    float FailureProximity(Vector2 point)
    {
        float result = 0f;
        foreach (var failure in searchFailures)
            result += Mathf.Clamp01(1f - Vector2.Distance(point, failure.position) / Mathf.Max(.1f, failedLocationRadius));
        return result;
    }

    void SearchFailed()
    {
        failures++;
        bool revisit = FailureProximity(Position) > 0f;
        explorationFrustration = Mathf.Clamp01(explorationFrustration + Mathf.Max(.01f, failureGain) * (revisit ? 1.5f : 1f));
        if (!revisit)
        {
            while (searchFailures.Count >= Mathf.Clamp(failedMemoryCapacity, 1, 16)) searchFailures.RemoveAt(0);
            searchFailures.Add(new SearchFailure { position = Position, expires = Time.time + Mathf.Max(1f, failedMemorySeconds) });
        }
        if (explorationFrustration >= Mathf.Clamp01(abandonmentThreshold)) AbandonSearch();
    }

    void AbandonSearch()
    {
        if (carriedFoodAmount > 0f) return;
        RecordDigNavigationTrigger("AbandonSearch: exploration search abandoned; returning to nest", true);
        returningFrustrated = true;
        boundaryTurning = sniffingAtBoundary = committedAfterSniff = false;
        currentState = AntState.ReturningToNest;
        nestScentCheckTimer = 0f;
    }

    void ObserveProgress(Vector2 point, float distance)
    {
        if (distance <= .00001f || pheromoneGrid == null) return;
        Vector2 local = (point - (Vector2)pheromoneGrid.transform.position) / pheromoneGrid.cellSize;
        var cell = new Vector2Int(Mathf.FloorToInt(local.x), Mathf.FloorToInt(local.y));
        // Occupied cells only, sampled before pheromone deposition; no remote map.
        if (pheromoneGrid.IsInsideGrid(point) && pheromoneGrid.GetExplorationStrength(point) <= unexploredThreshold && discoveryCells.Add(cell))
        { discoveries++; windowDiscoveries++; }
        windowDistance += distance;
        if (windowDiscoveries >= Mathf.Max(1, minimumProgressCells))
        {
            explorationFrustration = Mathf.Clamp01(explorationFrustration - progressRelief);
            windowDiscoveries = 0; windowDistance = 0f; searchDistance = 0f;
            if (currentState == AntState.PersistentSearch) ResumeExploration();
        }
        else if (windowDistance >= Mathf.Max(.1f, progressWindowDistance))
        {
            windowDistance = 0f; windowDiscoveries = 0;
            if (currentState == AntState.Exploring && !isFollowingBorder)
            {
                SearchFailed();
                if (currentState == AntState.Exploring && explorationFrustration >= persistenceThreshold) BeginPersistentSearch();
            }
        }
    }

    void BeginPersistentSearch()
    {
        currentState = AntState.PersistentSearch;
        legDistance = 0f;
        committedRelocationDistance = Random.Range(Mathf.Max(.1f, relocationDistance), Mathf.Max(relocationDistance, maximumRelocationDistance));
        boundaryTurning = sniffingAtBoundary = committedAfterSniff = false;
        Vector2 position = Position;
        Vector2 heading = generalDirection.normalized;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < 16; i++)
        {
            Vector2 candidate = Quaternion.Euler(0f, 0f, i * 22.5f) * heading;
            Vector2 endpoint = position + candidate * Mathf.Max(.1f, relocationDistance);
            if (!IsExplorationStepAllowed(position, endpoint)) continue;
            float alignment = Vector2.Dot(candidate, heading);
            float score = .4f * alignment - .2f * Mathf.Abs(alignment) + Random.Range(0f, .3f) - 2f * FailureProximity(endpoint);
            if (score > bestScore) { bestScore = score; generalDirection = candidate; }
        }
        generalDirection = FindReachableExplorationDirection(position, generalDirection, Mathf.Min(relocationDistance, boundaryRecoveryDistance));
    }

    void PersistentSearch()
    {
        CheckForFoodScent();
        if (currentState != AntState.PersistentSearch) return;
        Vector2 position = Position;
        SteerTowards(Quaternion.Euler(0f, 0f, zigLeft ? zigZagAngle : -zigZagAngle) * generalDirection);
        Vector2 next = position + currentDirection * speed * Time.deltaTime;
        if (!TrafficOwnsSteering && !IsExplorationStepAllowed(position, next))
        {
            generalDirection = FindReachableExplorationDirection(position, generalDirection, Mathf.Min(relocationDistance, boundaryRecoveryDistance));
            if (Time.time >= boundaryPenaltyTime)
            {
                boundaryPenaltyTime = Time.time + Mathf.Max(1f, unexploredSearchTime);
                SearchFailed();
                if (currentState == AntState.PersistentSearch) StartSniffing();
            }
            return;
        }
        MoveWithObstacles(currentDirection);
        next = Position;
        float distance = Vector2.Distance(position, next);
        legDistance += distance; searchDistance += distance;
        ObserveProgress(next, distance);
        if (currentState != AntState.PersistentSearch) return;
        zigZagTimer += Time.deltaTime;
        if (zigZagTimer >= zigZagTime) { zigLeft = !zigLeft; zigZagTimer = 0f; }
        if (isFollowingBorder) return;
        if (searchDistance >= Mathf.Max(.1f, persistentDistanceLimit)) AbandonSearch();
        else if (legDistance >= committedRelocationDistance) StartSniffing();
    }

    private enum AntState { Exploring, SearchingForUnexplored, FollowingScent, Collecting, ReturningToNest, AtNest, ShouldBeHome, FollowingNestScent, ReturningToFood, PersistentSearch, Resting, FollowingFoodTrail, OrientingForReturn }
    private AntState currentState = AntState.Exploring;
    private PheromoneGrid pheromoneGrid;
    private Vector2 nestPosition;
    private Vector2 homeVector = Vector2.zero;
    private Quaternion directionEstimationRotation = Quaternion.identity;
    private float distanceEstimationScale = 1f;
    private float estimationUpdateTimer;
    private Vector2 generalDirection;
    private Vector2 currentDirection;
    private bool zigLeft = true;
    private float zigZagTimer;
    private float explorationDropTimer;
    private float unexploredSearchTimer;
    private float currentSniffDuration;
    private bool committedAfterSniff;
    private float postSniffTravelledDistance;
    private float scentCheckTimer;
    private float lastScentStrength;
    private NestScent nestScent;
    private NestStorage nestStorage;
    private float nestScentCheckTimer;
    private bool hasRememberedFood;
    private Vector2 rememberedFoodDestination;

    [Header("Collected food (runtime)")]
    [SerializeField] private float carriedFoodAmount;
    private FoodType carriedFoodType;
    public float CarriedFoodAmount => carriedFoodAmount;
    private FoodSource contactedFoodSource;
    private float collectionTimer;

    private Vector2 Position => movementBody != null ? movementBody.position : (Vector2)transform.position;

    void Awake()
    {
        // Existing serialized ants may predate the required membership component.
        if (!TryGetComponent<WorldLayerMember>(out _)) gameObject.AddComponent<WorldLayerMember>();
        movementBody = GetComponent<Rigidbody2D>();
        movementBody.bodyType = RigidbodyType2D.Kinematic;
        movementBody.gravityScale = 0f;
        movementBody.linearVelocity = Vector2.zero;
        movementBody.angularVelocity = 0f;
        movementBody.constraints = RigidbodyConstraints2D.FreezeRotation;
    }

    void Start()
    {
        BindWorld();
        generalDirection = Random.insideUnitCircle.normalized;
        if (generalDirection.sqrMagnitude < 0.01f) generalDirection = Vector2.up;
        UpdateZigZagDirection();
    }

    void FixedUpdate()
    {
        scentHandoff = false;
        portalSteering = false;
        if (InTransit) { passage.from.Advance(passage); return; }
        if (currentState != AntState.FollowingFoodTrail) trailPhase = FoodTrailPhase.None;
        searchFailures.RemoveAll(failure => failure.expires <= Time.time);
        UpdateMovementEstimation();
        desiredMovement = executedMovement = Vector2.zero;
        taskNavigationDirection = trafficMovementIntention = trafficActual = Vector2.zero;
        trafficEvaluated = trafficOwnedStep = trafficStepLimited = false;
        excavationTrafficHandover = false;
        trafficFollowingPeer = null;
        trafficRestriction = MovementRestriction.None;
        trafficBlocker = null;
        hasObstacleHit = forwardBlocked = false;
        Vector2 positionBeforeMovement = Position;
        AntState stateBeforeUpdate = currentState;
        if (isFollowingBorder && (currentState == AntState.Collecting || currentState == AntState.AtNest ||
            currentState == AntState.Resting || currentState == AntState.ShouldBeHome)) EndBorder("Behavior paused or completed");

        ValidateTrafficTask();
        if (currentState == AntState.OrientingForReturn)
        {
            // Only safety retreats and emergency separation may translate the body.
            CommitAntAwareMovementWithTrafficBudget(Vector2.zero, 0f, speed * Time.deltaTime, false);
            Vector2 retreat = Position - positionBeforeMovement;
            if (retreat.sqrMagnitude > 0f)
            {
                homeVector -= (Vector2)(directionEstimationRotation * retreat) * distanceEstimationScale;
                if (!orientToTrail) returnHeading = RelativeReturnHeading();
            }
            if (!trafficOwnedStep && !trafficPassing) OrientForReturn();
            return;
        }
        bool excavationStep = excavationController != null && excavationController.TryHandleFixedStep(Time.deltaTime);
        if (!excavationStep && HandlePortalStep())
        {
            ResetGradient("Portal steering");
            if (!Underground)
                DepositFoodTrailForMovement(positionBeforeMovement, Position - positionBeforeMovement, AntState.ReturningToNest);
            return;
        }
        if (excavationStep) ResetGradient("Excavation steering");
        else
        {
            UpdateVision();
            UpdateActiveSniff();
            if (TryNavigateVisually() || TryInvestigateScent())
                ResetGradient("Visual or investigation steering");
            else switch (currentState)
            {
                case AntState.Exploring: Explore(); break;
                case AntState.SearchingForUnexplored: SearchForUnexplored(); break;
                case AntState.FollowingScent: FollowScent(); break;
                case AntState.FollowingFoodTrail: FollowFoodTrail(); break;
                case AntState.Collecting: CollectFood(); break;
                case AntState.ReturningToNest: ReturnToNest(); break;
                case AntState.PersistentSearch: PersistentSearch(); break;
                case AntState.Resting:
                    restTimer -= Time.deltaTime;
                    if (restTimer <= 0f) ExitNest();
                    break;
                case AntState.AtNest: break;
                case AntState.ShouldBeHome:
                    if (!CheckNestArrival()) CheckForNestScent();
                    break;
                case AntState.FollowingNestScent: FollowNestScent(); break;
                case AntState.ReturningToFood: ReturnToFood(); break;
            }
        }

        if (!trafficEvaluated && !excavationTrafficHandover && (trafficPassing || trafficYielding || yieldTo != null || proceedingPast != null))
            ClearTrafficManeuver("Movement paused or task completed");

        // Track actual world displacement for every movement state in one place.
        // Stationary states contribute zero, without retaining movement history.
        Vector2 displacement = Position - positionBeforeMovement;
        DepositExplorationForMovement(displacement);
        AntState trailMovementState = stateBeforeUpdate == AntState.ShouldBeHome && visualNavigationActive &&
            visualTargetKind == VisualTargetKind.Nest ? AntState.ReturningToNest : stateBeforeUpdate;
        DepositFoodTrailForMovement(positionBeforeMovement, displacement, trailMovementState);
        // Rotating and scaling the displacement is equivalent to estimating its
        // direction and distance separately, without normalization or a square root.
        Vector2 estimatedDisplacement = (Vector2)(directionEstimationRotation * displacement) * distanceEstimationScale;
        Vector2 homeBeforeMovement = homeVector;
        homeVector -= estimatedDisplacement;
        if (Underground && portal != null) return;
        TrackLandmarkNavigationUncertainty(estimatedDisplacement);

        if (currentState == AntState.ReturningToNest)
        {
            // Check the estimated movement segment too, so a large frame step
            // cannot skip over exhaustion and cause repeated turns around zero.
            float fraction = estimatedDisplacement.sqrMagnitude > 0f
                ? Mathf.Clamp01(Vector2.Dot(homeBeforeMovement, estimatedDisplacement) / estimatedDisplacement.sqrMagnitude)
                : 0f;
            Vector2 closestEstimate = homeBeforeMovement - estimatedDisplacement * fraction;
            CheckHomeArrival(closestEstimate);
        }

        if (currentState == AntState.ReturningToFood)
        {
            Vector2 foodBeforeMovement = rememberedFoodDestination + homeBeforeMovement;
            float fraction = estimatedDisplacement.sqrMagnitude > 0f
                ? Mathf.Clamp01(Vector2.Dot(foodBeforeMovement, estimatedDisplacement) / estimatedDisplacement.sqrMagnitude)
                : 0f;
            if (HasReachedRememberedFood(foodBeforeMovement - estimatedDisplacement * fraction))
                ResumeExploration();
        }

        // Scent following moves along generalDirection rather than currentDirection.
        // Keep the steering heading aligned with that motion for a smooth return.
        if (!antMovementAdjusted && !scentHandoff && (currentState == AntState.FollowingScent || currentState == AntState.FollowingNestScent) && displacement.sqrMagnitude > 0f)
            currentDirection = displacement.normalized;

        // Finish tracking the arrival step before resetting navigation for a new trip.
        if (currentState == AntState.AtNest && stateBeforeUpdate != AntState.AtNest)
            EnterNest();

        TrackExplorationDiagnostics(stateBeforeUpdate, positionBeforeMovement, displacement);
        UpdateLandmarkDetection();
        UpdateFoodTrailDetection();
    }

    void OnDisable()
    {
        // Unity disables and enables scene members synchronously during migration.
        if (movingBetweenScenes) return;
        passage?.Cancel();
        ClearPortalWait();
        ResetLocalNavigation();
    }

    void ResetLocalNavigation()
    {
        investigationActive = false;
        ClearTrafficManeuver("Disabled");
        breadcrumbCount = 0;
        activeSniffTimer = 0f;
        ClearVisualContact(false);
        visionCheckTimer = 0f;
        ClearFoodTrailDetection();
        trailPhase = FoodTrailPhase.None;
        trailJoined = false;
        trailSteeringTimer = trailRecoveryElapsed = 0f;
        // Re-enabling an ant starts a new encounter, while retaining its memory.
        EndBorder("Disabled");
        lastLandmarkSampleTime = float.NegativeInfinity;
        detectedLandmarks.Clear();
    }

    void UpdateLandmarkDetection()
    {
        EnsureLandmarkMemorySession();

        landmarkCheckTimer -= Time.deltaTime;
        if (landmarkCheckTimer > 0f)
            return;
        landmarkCheckTimer = Mathf.Max(0.05f, landmarkCheckInterval);

        detectedLandmarks.RemoveWhere(inactiveLandmark);
        rememberedLandmarks.RemoveWhere(destroyedLandmark);
        landmarkObservations.Clear();
        landmarkObservationSequence++;
        lastLandmarkSampleTime = Time.time;
        if (lastLandmarkObservationRotation != directionEstimationRotation)
        {
            landmarkOrientationEpoch++;
            lastLandmarkObservationRotation = directionEstimationRotation;
        }
        Vector2 position = Position;
        IReadOnlyList<Landmark> landmarks = Landmark.ActiveLandmarks;
        for (int i = 0; i < landmarks.Count; i++)
        {
            Landmark landmark = landmarks[i];
            if (landmark == null || !landmark.isActiveAndEnabled || !WorldContext.Same(this, landmark))
                continue;

            if (!landmark.IsWithinDetectionRange(position))
            {
                detectedLandmarks.Remove(landmark);
                continue;
            }

            if (detectedLandmarks.Add(landmark))
                rememberedLandmarks.Add(landmark);
            LandmarkMemoryNode node = landmarkMemory.Remember(landmark);
            // Detection still uses collider geometry; observation uses one fixed feature.
            landmarkObservations.Add(CreateLandmarkObservation(node, (Vector2)landmark.transform.position - position));
        }

        LandmarkObservation? nestObservation = null;
        if (landmarkConfirmedNestArrival)
        {
            nestObservation = new LandmarkObservation(landmarkMemory.Nest, Vector2.zero,
                nestArrivalRadius * nestArrivalRadius, 0f, landmarkObservationSequence);
        }
        else if (nestScent != null && nestScent.GetScentStrength(position) > 0f)
        {
            // A sensed nest supplies a noisy relative observation, never a perfect anchor.
            nestObservation = CreateLandmarkObservation(landmarkMemory.Nest, nestPosition - position);
        }

        LandmarkObservationFrame frame = new LandmarkObservationFrame
        {
            sampleSequence = landmarkObservationSequence,
            journey = landmarkJourney,
            orientationEpoch = landmarkOrientationEpoch,
            estimatedObserverPosition = -homeVector,
            navigationUncertainty = landmarkPathUncertainty,
            confirmedNest = landmarkConfirmedNestArrival
        };
        landmarkMemory.Observe(landmarkObservations, nestObservation, frame, landmarkIndependentBaseline,
            maximumLandmarkObservationUncertainty);
        landmarkConfirmedNestArrival = false;
    }

    void EnsureLandmarkMemorySession()
    {
        if (landmarkRegistrySession == Landmark.RegistrySession)
            return;
        rememberedLandmarks.Clear();
        detectedLandmarks.Clear();
        landmarkMemory.Clear();
        landmarkObservations.Clear();
        landmarkPathUncertainty = 0f;
        landmarkObservationSequence = 0;
        lastLandmarkSampleTime = float.NegativeInfinity;
        landmarkOrientationEpoch = 0;
        landmarkJourney = 0;
        landmarkConfirmedNestArrival = false;
        lastLandmarkObservationRotation = directionEstimationRotation;
        landmarkRegistrySession = Landmark.RegistrySession;
        uint identifierHash = unchecked((uint)GetEntityId().GetHashCode() * 2654435761u);
        landmarkCheckTimer = (identifierHash % 997u) / 997f * Mathf.Max(0.05f, landmarkCheckInterval);
        // A private generator must not perturb UnityEngine.Random used by movement.
        landmarkObservationRandom = new System.Random(unchecked((int)identifierHash ^ landmarkRegistrySession * 397));
    }

    void TrackLandmarkNavigationUncertainty(Vector2 estimatedDisplacement)
    {
        EnsureLandmarkMemorySession();
        // Accumulate standard deviation conservatively: errors persist between
        // movement-estimation updates and are not independent every frame.
        float errorFraction = Mathf.Max(0f, maxDistanceErrorFraction) +
            Mathf.Max(0f, maxDirectionErrorDegrees) * Mathf.Deg2Rad;
        landmarkPathUncertainty += estimatedDisplacement.magnitude * errorFraction / Mathf.Sqrt(3f);
    }

    LandmarkObservation CreateLandmarkObservation(LandmarkMemoryNode node, Vector2 sensedOffset)
    {
        float distance = sensedOffset.magnitude;
        float bearingBound = Mathf.Max(0f, landmarkBearingErrorDegrees);
        float distanceBound = Mathf.Clamp(landmarkDistanceErrorFraction, 0f, 0.3f);
        float bearingError = ((float)landmarkObservationRandom.NextDouble() * 2f - 1f) * bearingBound;
        float distanceError = ((float)landmarkObservationRandom.NextDouble() * 2f - 1f) * distanceBound;
        Vector2 estimated = (Vector2)(directionEstimationRotation *
            (Quaternion.Euler(0f, 0f, bearingError) * sensedOffset)) * (1f + distanceError);
        float bearingRadians = bearingBound * Mathf.Deg2Rad;
        float growth = Mathf.Max(0f, landmarkUncertaintyPerUnit);
        float variance = 0.0025f + distance * distance *
            ((distanceBound * distanceBound + bearingRadians * bearingRadians) / 3f + growth * growth);
        float sharedBearing = Mathf.Max(0f, maxDirectionErrorDegrees) * Mathf.Deg2Rad;
        return new LandmarkObservation(node, estimated, variance, sharedBearing * sharedBearing / 3f,
            landmarkObservationSequence);
    }

    void ConfirmLandmarkNestArrival()
    {
        EnsureLandmarkMemorySession();
        landmarkJourney++;
        landmarkPathUncertainty = Mathf.Max(0f, nestArrivalRadius);
        landmarkConfirmedNestArrival = true;
        // Observe at the actual confirmed entry frame, not after walking away.
        landmarkCheckTimer = 0f;
    }

    void EnterNest()
    {
        ClearVisualContact(false);
        if (isFollowingBorder) EndBorder("Nest reached");
        ConfirmLandmarkNestArrival();
        DepositFood();
        if (returningFrustrated && carriedFoodAmount <= 0f)
        {
            explorationFrustration = 0f;
            restTimer = Mathf.Max(0f, nestRestSeconds);
            currentState = AntState.Resting;
            return;
        }
        if (carriedFoodAmount <= 0f)
            ExitNest();
    }

    void DepositFood()
    {
        if (carriedFoodAmount <= 0f)
            return;

        if (carriedFoodType != FoodType.Sugar || nestStorage == null ||
            !nestStorage.DepositSugar(carriedFoodAmount))
        {
            // Remain at the nest with the load intact if storage is not configured.
            Debug.LogWarning("Ant could not deposit sugar. Add an enabled NestStorage to the nest.", this);
            return;
        }

        carriedFoodAmount = 0f;
        carriedFoodType = default;
    }

    void ExitNest()
    {
        // Arrival establishes a fresh estimated origin; do not teleport the ant.
        homeVector = Vector2.zero;
        returningFrustrated = false;
        explorationFrustration = searchDistance = legDistance = windowDistance = 0f;
        windowDiscoveries = 0;
        discoveryCells.Clear();
        generalDirection = Random.insideUnitCircle.normalized;
        if (generalDirection.sqrMagnitude < .01f) generalDirection = Vector2.up;
        currentDirection = generalDirection;
        boundaryTurning = false;
        sniffingAtBoundary = false;
        committedAfterSniff = false;
        zigZagTimer = 0f;
        explorationDropTimer = depositionTravel = 0f;
        scentCheckTimer = 0f;
        nestScentCheckTimer = 0f;
        SelectMode();
    }

    void SelectMode()
    {
        if (hasRememberedFood)
            currentState = AntState.ReturningToFood;
        else
            ResumeExploration();
    }

    bool HasReachedRememberedFood(Vector2 remainingEstimate)
    {
        float threshold = Mathf.Max(0.001f, homeVectorExhaustionThreshold);
        return remainingEstimate.sqrMagnitude <= threshold * threshold;
    }

    void ReturnToFood()
    {
        CheckForFoodScent();
        if (currentState == AntState.FollowingScent)
        {
            // Scent following translates in local space; keep the current heading.
            generalDirection = transform.InverseTransformDirection(currentDirection);
            return;
        }

        // homeVector is the negative estimated displacement from this trip's origin.
        Vector2 remainingEstimate = rememberedFoodDestination + homeVector;
        if (HasReachedRememberedFood(remainingEstimate))
        {
            ResumeExploration();
            return;
        }

        SteerTowards(remainingEstimate.normalized);
        MoveWithObstacles(currentDirection);
    }

    void ResumeExploration()
    {
        generalDirection = currentDirection;
        currentState = AntState.Exploring;
    }

    void UpdateMovementEstimation()
    {
        // Accurate mode consumes no random samples, including after Inspector edits.
        if (maxDirectionErrorDegrees <= 0f && maxDistanceErrorFraction <= 0f)
        {
            directionEstimationRotation = Quaternion.identity;
            distanceEstimationScale = 1f;
            estimationUpdateTimer = 0f;
            return;
        }

        if (currentState == AntState.AtNest || currentState == AntState.ShouldBeHome)
            return;

        estimationUpdateTimer -= Time.deltaTime;
        if (estimationUpdateTimer > 0f)
            return;

        // Each ant holds these measurements constant until its next update.
        directionEstimationRotation = maxDirectionErrorDegrees > 0f
            ? Quaternion.Euler(0f, 0f, Random.Range(-maxDirectionErrorDegrees, maxDirectionErrorDegrees))
            : Quaternion.identity;
        distanceEstimationScale = maxDistanceErrorFraction > 0f
            ? 1f + Random.Range(-maxDistanceErrorFraction, maxDistanceErrorFraction)
            : 1f;
        estimationUpdateTimer = Mathf.Max(0.1f, estimationUpdateInterval);
    }

    void ReturnToNest()
    {
        if (CheckNestArrival() || CheckForNestScent() || CheckHomeArrival(homeVector))
            return;

        SteerTowards(homeVector.normalized);
        MoveWithObstacles(currentDirection);
    }

    bool CheckHomeArrival(Vector2 estimate)
    {
        // Actual nest coordinates verify arrival only; steering uses the estimate.
        if (CheckNestArrival())
            return true;

        float threshold = Mathf.Max(0.001f, homeVectorExhaustionThreshold);
        if (estimate.sqrMagnitude <= threshold * threshold)
        {
            RecordDigNavigationTrigger("CheckHomeArrival: estimated home vector exhausted", true);
            currentState = AntState.ShouldBeHome;
            return true;
        }

        return false;
    }

    bool CheckNestArrival()
    {
        if (portal != null)
        {
            if (carriedFoodAmount > 0 || !portal.AtRim(this)) return false;
            currentState = AntState.AtNest;
            return true;
        }
        Vector2 entrance = NestVisualAnchor != null ? (Vector2)NestVisualAnchor.transform.position : nestPosition;
        if (Vector2.Distance(Position, entrance) > nestArrivalRadius)
            return false;

        currentState = AntState.AtNest;
        return true;
    }

    float GetNestScentStrength()
    {
        return nestScent != null ? nestScent.GetScentStrength(Position) : 0f;
    }

    bool CheckForNestScent()
    {
        nestScentCheckTimer -= Time.deltaTime;
        if (nestScentCheckTimer > 0f)
            return false;
        nestScentCheckTimer = scentCheckTime;

        float strength = GetNestScentStrength();
        if (strength <= 0f)
            return false;

        // Scent goals use local space; preserve the returning ant's world heading.
        generalDirection = transform.InverseTransformDirection(currentDirection);
        lastScentStrength = strength;
        scentCheckTimer = 0f;
        currentState = AntState.FollowingNestScent;
        return true;
    }

    void FollowNestScent()
    {
        if (CheckNestArrival())
            return;

        float strength = GetNestScentStrength();
        if (strength > 0f)
        {
            MoveWithObstacles(transform.TransformDirection(generalDirection));
            if (CheckNestArrival())
                return;
            strength = GetNestScentStrength();
        }

        if (strength <= 0f)
        {
            currentDirection = transform.TransformDirection(generalDirection);
            currentState = AntState.ReturningToNest;
            CheckHomeArrival(homeVector);
            return;
        }

        scentCheckTimer += Time.deltaTime;
        if (scentCheckTimer < scentCheckTime) return;
        UpdateScentDirection(strength);
    }

    void UpdateZigZagDirection()
    {
        currentDirection = Quaternion.Euler(0f, 0f, zigLeft ? zigZagAngle : -zigZagAngle) * generalDirection;
    }
    void SteerTowards(Vector2 desiredDirection)
    {
        if (desiredDirection.sqrMagnitude < 0.001f)
            return;

        taskNavigationDirection = desiredDirection.normalized;
        if (TrafficOwnsSteering) return;

        // Vector3.RotateTowards can choose an out-of-plane axis for exactly
        // opposite headings. Projecting back to XY then erases the entire turn.
        Vector2 desired = desiredDirection.normalized;
        float cross = currentDirection.x * desired.y - currentDirection.y * desired.x;
        if (Vector2.Dot(currentDirection, desired) < -.9999f && Mathf.Abs(cross) < .000001f)
        {
            float turn = Mathf.Clamp(explorationTurnSpeed * Time.deltaTime, 0f, 180f);
            currentDirection = (Vector2)(Quaternion.Euler(0f, 0f, turn) * currentDirection);
            return;
        }
        Vector3 rotated = Vector3.RotateTowards(
            currentDirection,
            desiredDirection.normalized,
            explorationTurnSpeed * Mathf.Deg2Rad * Time.deltaTime,
            0f
        );

        currentDirection = new Vector2(
            rotated.x,
            rotated.y
        ).normalized;
    }
    void OnTriggerEnter2D(Collider2D other)
    {
        if (InTransit || Underground || !isActiveAndEnabled) return;
        if (carriedFoodAmount > 0f || currentState == AntState.Collecting || currentState == AntState.ReturningToNest ||
            currentState == AntState.AtNest || currentState == AntState.Resting || currentState == AntState.ShouldBeHome ||
            currentState == AntState.FollowingNestScent)
            return;


        // Collider overlap is physical contact; scent alone never starts collection.
        FoodSource source = other.GetComponentInParent<FoodSource>();
        if (source == null || !source.IsAvailable || !WorldContext.Same(this, source))
            return;

        contactedFoodSource = source;
        if (isFollowingBorder) EndBorder("Food reached");
        collectionTimer = 0f;
        carriedFoodAmount = 0f;
        currentState = AntState.Collecting;
    }

    void CollectFood()
    {
        // A removed source cannot be collected. RequestFood handles sources that
        // become unavailable or are depleted by another ant during the wait.
        if (contactedFoodSource == null)
        {
            carriedFoodAmount = 0f;
            currentState = AntState.Exploring;
            return;
        }

        collectionTimer += Time.deltaTime;
        if (collectionTimer < contactedFoodSource.CollectionTime)
            return;

        carriedFoodAmount = contactedFoodSource.RequestFood();
        if (carriedFoodAmount > 0f)
        {
            carriedFoodType = contactedFoodSource.FoodType;
            CaptureReturnTrailSnapshot();
            if (!hasRememberedFood)
            {
                rememberedFoodDestination = -homeVector;
                hasRememberedFood = true;
            }
        }
        contactedFoodSource = null;
        if (carriedFoodAmount <= 0f) { currentState = AntState.Exploring; return; }

        // Use the established inbound join, including its snapshot and failed-segment memory.
        ClearVisualContact(false);
        currentState = AntState.ReturningToNest;
        returnHeading = pheromoneGrid != null && pheromoneGrid.TrySenseFoodTrail(Position,
            foodTrailDetectionRadius, foodTrailDetectionThreshold, out _, out detectedFoodTrailDirection,
            returnTrailGeneration) ? TryBeginFoodTrailFollowing() : Vector2.zero;
        orientToTrail = currentState == AntState.FollowingFoodTrail;
        currentState = AntState.OrientingForReturn;
        currentDirection = generalDirection = transform.up;
        if (orientToTrail) trailHeading = returnHeading;
        else returnHeading = RelativeReturnHeading();
        trafficIntention = returnHeading;
    }

    Vector2 RelativeReturnHeading() => homeVector.sqrMagnitude > .000001f ? homeVector.normalized : currentDirection;
    float ReturnAngle => Mathf.Atan2(returnHeading.y, returnHeading.x) * Mathf.Rad2Deg - 90f;
    float RemainingReturnAngle => Mathf.Abs(Mathf.DeltaAngle(movementBody.rotation, ReturnAngle));

    void OrientForReturn()
    {
        // Local +Y is sprite forward. The centered circular footprint is invariant under rotation.
        float angle = Mathf.MoveTowardsAngle(movementBody.rotation, ReturnAngle,
            Mathf.Max(1f, returnOrientationSpeed) * Time.deltaTime);
        transform.rotation = Quaternion.Euler(0f, 0f, angle);
        movementBody.rotation = angle;
        currentDirection = generalDirection = transform.up;
        if (RemainingReturnAngle > returnAlignmentTolerance) return;

        // Recheck just once at handoff. An expired trail can only fall back to PI.
        if (orientToTrail && (pheromoneGrid == null || pheromoneGrid != returnTrailGrid ||
            !TrySelectFoodTrailDirection(true, out Vector2 route) || Vector2.Dot(route, returnHeading) < .99f))
        {
            orientToTrail = trailReturningHome = false;
            returnHeading = RelativeReturnHeading();
            if (RemainingReturnAngle > returnAlignmentTolerance) return;
        }
        currentState = orientToTrail ? AntState.FollowingFoodTrail : AntState.ReturningToNest;
        if (!orientToTrail) return;
        trailHeading = returnHeading;
        trailPhase = FoodTrailPhase.Approaching;
        if (FollowingTrailStrength(Position) >= Mathf.Max(.00001f, foodTrailDetectionThreshold))
            SetFoodTrailTravel(true);
        trailSteeringTimer = Mathf.Max(.05f, foodTrailDetectionInterval) + Time.deltaTime;
    }

    void Explore()
    {
        Vector2 position = Position;

        // While leaving a boundary, aim directly at the chosen frontier.
        // Ordinary zig-zagging resumes after a short successful move.
        Vector2 desiredDirection = boundaryTurning
            ? generalDirection
            : (Vector2)(Quaternion.Euler(0f, 0f,
                zigLeft ? zigZagAngle : -zigZagAngle) * generalDirection);

        SteerTowards(desiredDirection);

        Vector2 nextPosition = position + currentDirection * speed * Time.deltaTime;
        bool blocked = !TrafficOwnsSteering && !IsExplorationStepAllowed(position, nextPosition);

        if (blocked)
        {
            RecordDigNavigationTrigger("Explore: exploration distance/grid boundary blocked movement", false);
            RecordExplorationDiagnosticBlock(position, nextPosition);
            if (!boundaryTurning)
            {
                // Stop and use the existing frontier scan instead of heading home.
                sniffingAtBoundary = true;
                StartSniffing();
            }
            else
            {
                if (Time.time >= boundaryPenaltyTime)
                {
                    boundaryPenaltyTime = Time.time + Mathf.Max(1f, unexploredSearchTime);
                    SearchFailed();
                    if (currentState == AntState.ReturningToNest) return;
                    if (explorationFrustration >= persistenceThreshold)
                    { BeginPersistentSearch(); return; }
                }
                // Keep turning while stationary, using both grid and radius bounds.
                generalDirection = FindReachableExplorationDirection(
                    position, generalDirection, boundaryRecoveryDistance);
            }
            return;
        }

        MoveWithObstacles(currentDirection);
        nextPosition = Position;
        if (yieldTo != null && position == nextPosition) return;
        ObserveProgress(nextPosition, Vector2.Distance(position, nextPosition));
        if (currentState != AntState.Exploring) return;
        if (committedAfterSniff)
            postSniffTravelledDistance += Vector2.Distance(position, Position);

        if (boundaryTurning)
        {
            if (Vector2.Distance(boundaryTurnStart, nextPosition) >= boundaryRecoveryDistance)
            {
                boundaryTurning = false;
                if (!avoidanceActive && !isFollowingBorder && !antMovementAdjusted) generalDirection = currentDirection;
                zigZagTimer = 0f;
            }
        }
        else
        {
            zigZagTimer += Time.deltaTime;
            if (zigZagTimer >= zigZagTime)
            {
                zigLeft = !zigLeft;
                zigZagTimer = 0f;
            }
        }

        CheckForFoodScent();
        if (currentState == AntState.FollowingScent) return;


        if (isFollowingBorder) return;
        if (committedAfterSniff)
        {
            if (postSniffTravelledDistance < postSniffTravelDistance)
                return;
            committedAfterSniff = false;
        }

        if (!boundaryTurning && IsSurroundedByExploredTerritory())
            StartSniffing();
    }

    bool IsSurroundedByExploredTerritory()
    {
        Vector2 position = Position;
        Vector2[] directions = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
        foreach (Vector2 direction in directions)
        {
            Vector2 sample = position + direction * surroundingsCheckDistance;
            if (!pheromoneGrid.IsInsideGrid(sample)) continue;
            if (pheromoneGrid.GetExplorationStrength(sample) <= unexploredThreshold)
                return false;
        }
        return true;
    }

    void StartSniffing()
    {
        currentState = AntState.SearchingForUnexplored;
        unexploredSearchTimer = 0f;
        currentSniffDuration = unexploredSearchTime * Random.Range(0.8f, 1.2f);
        committedAfterSniff = false;
    }

    void SearchForUnexplored()
    {
        CheckForFoodScent();
        if (currentState == AntState.FollowingScent) return;
        unexploredSearchTimer += Time.deltaTime;
        if (unexploredSearchTimer < currentSniffDuration) return;
        TryStartActiveSniff();
        if (investigationActive) return;
        ChooseFrontierDirection();
        if (!worthwhileFrontier)
        {
            SearchFailed();
            if (currentState == AntState.ReturningToNest) return;
            if (explorationFrustration >= persistenceThreshold || searchDistance > 0f)
            { BeginPersistentSearch(); return; }
        }
        boundaryTurning = sniffingAtBoundary;
        if (boundaryTurning) boundaryTurnStart = Position;
        sniffingAtBoundary = false;
        currentState = AntState.Exploring;
        zigZagTimer = 0f;
        committedAfterSniff = true;
        postSniffTravelledDistance = 0f;
    }

    // Scan a circular perimeter. Consecutive unexplored samples form frontier arcs.
    // The first and last samples are neighbors, so arcs can wrap across angle zero.
    void ChooseFrontierDirection()
    {
        bool captureDiagnostic = DiagnosticCaptureActive;
        ExplorationDiagnosticDecision diagnostic = default;
        if (captureDiagnostic)
        {
            diagnostic.rangeBefore = maxExplorationDistance;
            diagnostic.generalBefore = generalDirection;
            diagnostic.boundaryAtStart = sniffingAtBoundary;
            diagnostic.boundaryWasActive = boundaryTurning;
        }
        int sampleCount = 128;
        float radius = Mathf.Max(1, sniffDepth) * pheromoneGrid.cellSize;
        Vector2 position = Position;
        bool[] open = new bool[sampleCount];
        Vector2[] points = new Vector2[sampleCount];
        int validCount = 0;

        for (int i = 0; i < sampleCount; i++)
        {
            float angle = 2f * Mathf.PI * i / sampleCount;
            Vector2 offset = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
            Vector2 point = position + offset;
            points[i] = point;
            if (!pheromoneGrid.IsInsideGrid(point)) continue;
            validCount++;
            open[i] = pheromoneGrid.GetExplorationStrength(point) <= unexploredThreshold;
        }

        Vector2 bestDirection = generalDirection;
        Vector2 bestTarget = position;
        float bestScore = float.NegativeInfinity;
        int bestRunLength = 0;
        bool found = false;
        Vector2 inwardDirection = (nestPosition - position).normalized;
        if (inwardDirection.sqrMagnitude < 0.01f) inwardDirection = -generalDirection;
        Vector2 bestInwardDirection = inwardDirection;
        float bestInwardScore = float.NegativeInfinity;

        // Starting after a blocked sample makes each arc appear exactly once,
        // including arcs crossing the 0/360-degree seam.
        int start = 0;
        while (start < sampleCount && open[start]) start++;
        bool allOpen = start == sampleCount;
        int first = allOpen ? 0 : (start + 1) % sampleCount;
        int inspected = 0;
        while (inspected < sampleCount)
        {
            int index = (first + inspected) % sampleCount;
            if (!open[index]) { inspected++; continue; }
            int length = 0;
            while (inspected + length < sampleCount && open[(first + inspected + length) % sampleCount])
                length++;

            // Aim at the center sample of the arc, rather than a fixed compass heading.
            int midpoint = (first + inspected + (length - 1) / 2) % sampleCount;
            Vector2 target = points[midpoint];
            Vector2 direction = (target - position).normalized;


            float alignment = Vector2.Dot(generalDirection.normalized, direction);

            // Prefer moderate turns over going perfectly straight.
            float sidewaysPreference = 1f + (1f - Mathf.Abs(alignment)) * 0.5f;

            // Preserve the existing penalty for reversing direction.
            float backwardPenalty = alignment < 0f
                ? 1f + alignment * reverseDirectionPenalty
                : 1f;

            float score = Mathf.Pow(length, 1.5f)
                * sidewaysPreference
                * backwardPenalty
                * Random.Range(0.85f, 1.15f);

            if (score > bestScore)
            {
                bestScore = score;
                bestDirection = direction;
                bestTarget = target;
                bestRunLength = length;
                found = true;
            }
            // Keep a viable inward candidate for when expansion is not permitted.
            if (Vector2.Dot(direction, position - nestPosition) <= 0f && score > bestInwardScore)
            {
                bestInwardScore = score;
                bestInwardDirection = direction;
            }
            inspected += length;
        }

        if (captureDiagnostic)
        {
            diagnostic.frontierFound = found;
            diagnostic.persistentFallback = !found || validCount == 0;
            diagnostic.frontierHeading = bestDirection;
            diagnostic.frontierTarget = bestTarget;
            diagnostic.validSamples = validCount;
            diagnostic.arcLength = bestRunLength;
        }

        if (!found || validCount == 0)
        {
            // Explored territory alone is not a reason to turn back toward home.
            // Retain this heading across sniffs until a frontier or boundary changes it.
            bestDirection = generalDirection;
        }
        else
        {
            float distanceFromNest = Vector2.Distance(position, nestPosition);

            bool nearLimit =
                distanceFromNest >= maxExplorationDistance
                - explorationRangeIncrease
                - pheromoneGrid.cellSize;

            bool frontierBeyondRange =
                Vector2.Distance(bestTarget, nestPosition) > maxExplorationDistance;

            float requiredFraction = Mathf.Lerp(0.9f, 0.1f, expansionAmbition);
            float frontierFraction = (float)bestRunLength / sampleCount;

            if (captureDiagnostic)
            {
                diagnostic.nearLimit = nearLimit;
                diagnostic.frontierBeyondRange = frontierBeyondRange;
                diagnostic.frontierFraction = frontierFraction;
                diagnostic.requiredFraction = requiredFraction;
                // A beyond-range frontier near the limit proposes expansion;
                // the existing fraction/cap checks determine whether it is granted.
                diagnostic.expansionAttempted = nearLimit && frontierBeyondRange;
            }

            // Expand only when a sufficiently attractive frontier
            // exists beyond the current personal range.
            if (nearLimit &&
                frontierBeyondRange &&
                frontierFraction >= requiredFraction &&
                maxExplorationDistance < maximumExplorationDistance)
            {
                float oldRange = maxExplorationDistance;

                maxExplorationDistance = Mathf.Min(
                    maximumExplorationDistance,
                    maxExplorationDistance + explorationRangeIncrease
                );
                if (captureDiagnostic)
                    diagnostic.expansionGranted = maxExplorationDistance > oldRange;
            }

            // Check whether the selected heading is now reachable.
            Vector2 testPosition =
                position + bestDirection * postSniffTravelDistance;

            bool reachable = IsExplorationStepAllowed(position, testPosition);
            if (captureDiagnostic)
                diagnostic.frontierSegmentRejected = !reachable;

            if (!reachable)
            {
                // Prefer an inward-facing unexplored frontier if available.
                bestDirection = bestInwardScore > float.NegativeInfinity
                    ? bestInwardDirection
                    : inwardDirection;
            }
        }

        if (sniffingAtBoundary)
        {
            // A distant sensing point can lie beyond the personal range;
            // only the first short segment of the chosen heading must be reachable.
            // Search every unexplored sample, favoring directions belonging to
            // wider arcs and avoiding a straight reversal where possible.
            Vector2 radialOut = (position - nestPosition).normalized;
            float chosenScore = float.NegativeInfinity;
            Vector2 chosenDirection = bestDirection;
            int[] arcSize = new int[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                if (!open[i]) continue;
                int size = 1;
                for (int j = 1; j < sampleCount && open[(i + j) % sampleCount]; j++) size++;
                for (int j = 1; j < sampleCount && open[(i - j + sampleCount) % sampleCount]; j++) size++;
                arcSize[i] = Mathf.Min(size, sampleCount);
            }

            for (int i = 0; i < sampleCount; i++)
            {
                if (!open[i]) continue;
                Vector2 direction = (points[i] - position).normalized;
                // Require a slight inward component, not just a tangent,
                // so curved radius boundaries don't trap the scout.
                if (Vector2.Dot(direction, radialOut) > -0.1f) continue;
                Vector2 testPosition = position + direction * boundaryRecoveryDistance;
                if (!IsExplorationStepAllowed(position, testPosition))
                    continue;

                float alignment = Vector2.Dot(currentDirection.normalized, direction);
                float turnPreference = 1f + (1f - Mathf.Abs(alignment)) * 0.5f;
                float reversePenalty = alignment < 0f ? 1f + alignment * reverseDirectionPenalty : 1f;
                float score = Mathf.Pow(arcSize[i], 1.5f) * turnPreference * reversePenalty;
                if (score > chosenScore)
                {
                    chosenScore = score;
                    chosenDirection = direction;
                }
            }
            bestDirection = chosenDirection;
        }

        // Validate every result, including all-explored and inward fallbacks.
        if (captureDiagnostic)
        {
            diagnostic.preFinalHeading = bestDirection;
            float lookAhead = Mathf.Max(Mathf.Max(0.001f, speed * Time.deltaTime),
                sniffingAtBoundary ? boundaryRecoveryDistance : postSniffTravelDistance);
            diagnostic.finalLookaheadRejected = !IsExplorationHeadingReachable(
                position, bestDirection.normalized, lookAhead, true);
        }
        Vector2 reachableDirection = FindReachableExplorationDirection(
            position, bestDirection,
            sniffingAtBoundary ? boundaryRecoveryDistance : postSniffTravelDistance);
        if (Vector2.Dot(reachableDirection, bestDirection.normalized) < 0.999f)
            sniffingAtBoundary = true;
        Vector2 sensedTarget = position + reachableDirection * radius;
        worthwhileFrontier = found && validCount > 0 &&
            Vector2.Dot(reachableDirection, bestDirection.normalized) > .999f &&
            IsExplorationStepAllowed(position, position + reachableDirection * postSniffTravelDistance) &&
            pheromoneGrid.IsInsideGrid(sensedTarget) &&
            pheromoneGrid.GetExplorationStrength(sensedTarget) <= unexploredThreshold &&
            FailureProximity(position + reachableDirection * postSniffTravelDistance) < .5f;
        generalDirection = reachableDirection;
        if (captureDiagnostic)
            LogExplorationDiagnosticDecision(diagnostic, reachableDirection);
    }

    bool IsExplorationStepAllowed(Vector2 position, Vector2 nextPosition)
    {
        if (pheromoneGrid != null && !pheromoneGrid.IsInsideGrid(nextPosition))
        {
            RecordDigNavigationTrigger("Exploration step rejected: outside pheromone grid", false);
            return false;
        }

        float radiusSquared = maxExplorationDistance * maxExplorationDistance;
        float currentDistanceSquared = (position - nestPosition).sqrMagnitude;
        float nextDistanceSquared = (nextPosition - nestPosition).sqrMagnitude;
        bool allowed = currentDistanceSquared > radiusSquared
            ? nextDistanceSquared < currentDistanceSquared
            : nextDistanceSquared <= radiusSquared;
        if (!allowed) RecordDigNavigationTrigger("Exploration step rejected: maximum exploration distance", false);
        return allowed;
    }

    Vector2 FindReachableExplorationDirection(Vector2 position, Vector2 preferredDirection, float travelDistance)
    {
        Vector2 preferred = preferredDirection.sqrMagnitude > 0.001f
            ? preferredDirection.normalized
            : currentDirection.normalized;
        float stepDistance = Mathf.Max(0.001f, speed * Time.deltaTime);
        float lookAhead = Mathf.Max(stepDistance, travelDistance);
        // If an outward heading is blocked while already outside the radius,
        // favor meaningful inward recovery over almost-tangential progress.
        Vector2 recoveryPreference = (position - nestPosition).sqrMagnitude > maxExplorationDistance * maxExplorationDistance
            ? (nestPosition - position).normalized
            : preferred;

        // Prefer the unchanged heading. Search only when bounds reject it.
        // A second, short-step pass handles tight corners or a very small radius.
        for (int pass = 0; pass < 2; pass++)
        {
            float distance = pass == 0 ? lookAhead : stepDistance;
            if (IsExplorationHeadingReachable(position, preferred, distance, pass == 0))
                return preferred;

            Vector2 best = Vector2.zero;
            float bestAlignment = float.NegativeInfinity;
            const int recoverySamples = 32;
            for (int i = 0; i < recoverySamples; i++)
            {
                float angle = 2f * Mathf.PI * i / recoverySamples;
                Vector2 direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                if (!IsExplorationHeadingReachable(position, direction, distance, pass == 0))
                    continue;

                float alignment = Vector2.Dot(recoveryPreference, direction);
                if (alignment > bestAlignment)
                {
                    bestAlignment = alignment;
                    best = direction;
                }
            }

            if (best.sqrMagnitude > 0f)
                return best;
        }

        // No legal sampled step exists; do not invent an unchecked heading.
        return Vector2.zero;
    }

    bool IsExplorationHeadingReachable(Vector2 position, Vector2 direction, float distance, bool checkZigZagClearance)
    {
        if (!IsExplorationStepAllowed(position, position + direction * distance))
            return false;
        if (!checkZigZagClearance)
            return true;

        // Leave room to resume ordinary zigzagging instead of hugging the edge
        // and immediately blocking again when boundary recovery finishes.
        Vector2 left = Quaternion.Euler(0f, 0f, zigZagAngle) * direction;
        Vector2 right = Quaternion.Euler(0f, 0f, -zigZagAngle) * direction;
        return IsExplorationStepAllowed(position, position + left * distance) &&
            IsExplorationStepAllowed(position, position + right * distance);
    }

    // Temporary observation only: these methods never write movement/navigation state.
    void TrackExplorationDiagnostics(AntState stateBeforeUpdate, Vector2 positionBeforeMovement, Vector2 displacement)
    {
        bool wasExploring = stateBeforeUpdate == AntState.PersistentSearch || stateBeforeUpdate == AntState.Exploring || stateBeforeUpdate == AntState.SearchingForUnexplored;
        bool isExploring = currentState == AntState.PersistentSearch || currentState == AntState.Exploring || currentState == AntState.SearchingForUnexplored;
        if (!debugExplorationLoops || diagnosticLogsEmitted >= Mathf.Max(1, diagnosticMaxLogsPerAnt) ||
            !wasExploring || !isExploring)
        {
            diagnosticWindowStarted = false;
            diagnosticCyclesRemaining = 0;
            ResetExplorationDiagnosticBlocks();
            return;
        }

        if (!diagnosticWindowStarted)
        {
            diagnosticWindowStarted = true;
            diagnosticWindowStart = positionBeforeMovement;
            diagnosticWindowElapsed = 0f;
            diagnosticWindowTravel = 0f;
        }

        // Include sniffing pauses in elapsed time, but only actual displacement in travel.
        diagnosticWindowElapsed += Time.deltaTime;
        diagnosticWindowTravel += displacement.magnitude;
        if (diagnosticWindowElapsed < Mathf.Max(0.1f, diagnosticWindowSeconds))
            return;

        Vector2 position = Position;
        float netDisplacement = Vector2.Distance(diagnosticWindowStart, position);
        if (DiagnosticCaptureActive)
        {
            // Also report prolonged recovery with no completed sniff cycles.
            LogExplorationDiagnostic($"window elapsed={diagnosticWindowElapsed:F2} travel={diagnosticWindowTravel:F2} " +
                $"net={netDisplacement:F2} position={position.ToString("F3")} " +
                $"movement={currentDirection.ToString("F3")} range={maxExplorationDistance:F2} " +
                $"nestDistance={Vector2.Distance(position, nestPosition):F2} boundaryTurning={boundaryTurning} " +
                $"committed={committedAfterSniff} commitmentTravel={postSniffTravelledDistance:F2} " +
                $"blockedStepsSinceDecision={diagnosticBlockedSteps} grid={diagnosticGridBlockedSteps} radius={diagnosticRadiusBlockedSteps}");
        }
        else if (diagnosticWindowTravel >= Mathf.Max(0f, diagnosticMinimumTravel) &&
            netDisplacement <= Mathf.Max(0f, diagnosticMaximumNetDisplacement))
        {
            diagnosticCyclesRemaining = Mathf.Max(1, diagnosticSniffCycles);
            diagnosticCycleNumber = 0;
            ResetExplorationDiagnosticBlocks();
            LogExplorationDiagnostic($"possible loop elapsed={diagnosticWindowElapsed:F2} travel={diagnosticWindowTravel:F2} " +
                $"net={netDisplacement:F2} start={diagnosticWindowStart.ToString("F3")} position={position.ToString("F3")} " +
                $"range={maxExplorationDistance:F2} maximumRange={maximumExplorationDistance:F2} " +
                $"nestDistance={Vector2.Distance(position, nestPosition):F2} movement={currentDirection.ToString("F3")} " +
                $"sniffRadius={Mathf.Max(1, sniffDepth) * pheromoneGrid.cellSize:F2} " +
                $"gridOrigin={pheromoneGrid.transform.position.ToString("F3")} " +
                $"gridCells=({pheromoneGrid.width},{pheromoneGrid.height}) cellSize={pheromoneGrid.cellSize:F2}");
        }

        diagnosticWindowStart = position;
        diagnosticWindowElapsed = 0f;
        diagnosticWindowTravel = 0f;
    }

    void RecordExplorationDiagnosticBlock(Vector2 position, Vector2 nextPosition)
    {
        if (!DiagnosticCaptureActive)
            return;

        diagnosticBlockedSteps++;
        if (!pheromoneGrid.IsInsideGrid(nextPosition))
            diagnosticGridBlockedSteps++;
        float currentDistanceSquared = (position - nestPosition).sqrMagnitude;
        float nextDistanceSquared = (nextPosition - nestPosition).sqrMagnitude;
        float radiusSquared = maxExplorationDistance * maxExplorationDistance;
        if (currentDistanceSquared > radiusSquared
            ? nextDistanceSquared >= currentDistanceSquared
            : nextDistanceSquared > radiusSquared)
            diagnosticRadiusBlockedSteps++;
    }

    void LogExplorationDiagnosticDecision(ExplorationDiagnosticDecision decision, Vector2 finalHeading)
    {
        if (!DiagnosticCaptureActive)
            return;

        diagnosticCycleNumber++;
        Vector2 position = Position;
        bool finalAdjusted = Vector2.Dot(finalHeading, decision.preFinalHeading.normalized) < 0.999f;
        LogExplorationDiagnostic($"sniff cycle={diagnosticCycleNumber} remainingAfter={diagnosticCyclesRemaining - 1} " +
            $"position={position.ToString("F3")} nestDistance={Vector2.Distance(position, nestPosition):F2} " +
            $"range={decision.rangeBefore:F2}->{maxExplorationDistance:F2} " +
            $"movement={currentDirection.ToString("F3")} generalBefore={decision.generalBefore.ToString("F3")} " +
            $"frontier={decision.frontierHeading.ToString("F3")} preFinal={decision.preFinalHeading.ToString("F3")} final={finalHeading.ToString("F3")} " +
            $"frontierFound={decision.frontierFound} persistentFallback={decision.persistentFallback} " +
            $"target={decision.frontierTarget.ToString("F3")} targetNestDistance={Vector2.Distance(decision.frontierTarget, nestPosition):F2} " +
            $"validSamples={decision.validSamples}/128 arcLength={decision.arcLength} " +
            $"boundaryAtStart={decision.boundaryAtStart} boundaryWasActive={decision.boundaryWasActive} boundaryTriggered={sniffingAtBoundary} " +
            $"reachabilityFailed={decision.frontierSegmentRejected || decision.finalLookaheadRejected} " +
            $"frontierSegmentRejected={decision.frontierSegmentRejected} finalLookaheadRejected={decision.finalLookaheadRejected} finalAdjusted={finalAdjusted} " +
            $"expansionAttempted={decision.expansionAttempted} expansionGranted={decision.expansionGranted} " +
            $"nearLimit={decision.nearLimit} frontierBeyondRange={decision.frontierBeyondRange} " +
            $"frontierFraction={decision.frontierFraction:F3} requiredFraction={decision.requiredFraction:F3} " +
            $"blockedStepsSinceDecision={diagnosticBlockedSteps} grid={diagnosticGridBlockedSteps} radius={diagnosticRadiusBlockedSteps}");
        diagnosticCyclesRemaining--;
        ResetExplorationDiagnosticBlocks();
    }

    void ResetExplorationDiagnosticBlocks()
    {
        diagnosticBlockedSteps = 0;
        diagnosticGridBlockedSteps = 0;
        diagnosticRadiusBlockedSteps = 0;
    }

    void LogExplorationDiagnostic(string message)
    {
        if (!debugExplorationLoops || diagnosticLogsEmitted >= Mathf.Max(1, diagnosticMaxLogsPerAnt))
            return;

        diagnosticLogsEmitted++;
        Debug.Log($"[ExploreLoop ant={GetEntityId()} t={Time.time:F2}] {message}", this);
    }

    private float minimumBorderFoodScent;
    private FoodScent borderFoodScentSource;
    private Vector2 scentCandidate, confirmationHeading;
    private float gradientTime, gradientFree, borderTurn;
    private bool scentHandoff;
    private string gradientStatus, borderEntry;
    private bool ValidFoodSignal => trackedFoodScent != null && trackedFoodScent.isActiveAndEnabled &&
        trackedFoodScent.scentRadius > 0 && WorldContext.Same(this, trackedFoodScent) &&
        (!trackedFoodScent.TryGetComponent<FoodSource>(out var food) || !food.IsDepleted);
    private bool WeakRecoveryReady(float strength) => trackedFoodScent.scentStrength > 0f &&
        minimumBorderFoodScent <= trackedFoodScent.scentStrength * .25f &&
        strength >= minimumBorderFoodScent + trackedFoodScent.scentStrength * .1f;

    void ResetGradient(string reason)
    {
        gradientStatus = reason;
        gradientTime = 0;
        confirmationHeading = Vector2.zero;
    }

    void ResumeFoodHeading(Vector2 heading, string reason)
    {
        EndBorder(reason);
        generalDirection = transform.InverseTransformDirection(heading);
        currentDirection = heading;
        scentHandoff = true;
    }

    float GradientProbe(float step) => Mathf.Max(step, Mathf.Max(obstacleDetectionDistance,
        Mathf.Min(borderExitClearance, speed * scentCheckTime)));

    // Called after the sole movement commit, so both the sample and the baseline
    // belong to the endpoint. The next tick starts direct navigation.
    void ConfirmFoodGradient(float step)
    {
        scentCandidate = Vector2.zero;
        gradientFree = 0;
        if (TrafficOwnsSteering || trafficOwnedStep || antMovementAdjusted || antMovementBlocked)
        { ResetGradient("Traffic"); return; }
        if (!ValidFoodSignal) { ResetGradient("Source unavailable"); return; }
        float strength = trackedFoodScent.GetScentStrength(Position);
        if (borderFoodScentSource != trackedFoodScent)
        {
            ResetGradient("Source changed");
            borderFoodScentSource = trackedFoodScent;
            minimumBorderFoodScent = strength;
        }
        scentCandidate = BorderGoal(requireScentGradient: true);
        if (strength <= 0 || scentCandidate.sqrMagnitude < .001f ||
            trackedFoodScent.GetScentStrength(Position + scentCandidate * Mathf.Max(.05f, physicalRadius)) <= strength)
        { ResetGradient("No local increase"); return; }
        // A shallow diagonal back along a long wall can clear the lookahead
        // while pointing straight back into the same surface farther along.
        if (Vector2.Dot(scentCandidate, borderHeading) < 0f && Vector2.Dot(scentCandidate, borderNormal) < 0f)
        { ResetGradient("Back toward followed surface"); return; }
        // Match direct obstacle sensing and cover at least one comparison interval
        // (bounded by the usual exit probe). Never shorten below direct sensing.
        float required = GradientProbe(step);
        gradientFree = ObstacleFreeDistance(scentCandidate, required, out _);
        if (gradientFree < required) { ResetGradient("Blocked corridor"); return; }
        if (!MovementEndpointAllowed(Position + scentCandidate * step))
        { ResetGradient("Invalid endpoint"); return; }
        // Compare against the first sample, so incremental drift cannot accumulate.
        if (Vector2.Dot(confirmationHeading, scentCandidate) < .94f) // About 20 degrees.
        {
            ResetGradient("Direction changed");
            confirmationHeading = scentCandidate;
        }
        gradientTime += Time.deltaTime;
        if (borderDistance < Mathf.Max(.25f, physicalRadius * 2f)) { gradientStatus = "Minimum travel"; return; }
        if (gradientTime < Mathf.Max(.05f, borderExitConfirmation)) { gradientStatus = "Confirming"; return; }
        gradientStatus = "Confirmed";
        ResumeFoodHeading(scentCandidate, "Clear food scent gradient");
    }

    bool TryExitBorderOnFoodScentRecovery(float currentStrength)
    {
        if (!isFollowingBorder || currentState != AntState.FollowingScent || !ValidFoodSignal ||
            TrafficOwnsSteering || trafficOwnedStep || visualNavigationActive || investigationActive || portalSteering || excavationTravelActive)
            return false;
        // Do not combine a minimum from one source with another source's scale.
        if (borderFoodScentSource != trackedFoodScent)
        {
            ResetGradient("Source changed");
            borderFoodScentSource = trackedFoodScent;
            minimumBorderFoodScent = currentStrength;
            return false;
        }
        minimumBorderFoodScent = Mathf.Min(minimumBorderFoodScent, currentStrength);
        if (!WeakRecoveryReady(currentStrength)) return false;

        Vector2 recoveredDirection = BorderGoal(requireScentGradient: true);
        if (recoveredDirection.sqrMagnitude < .001f) return false; // Never reuse the old heading.
        float clearance = Mathf.Max(obstacleDetectionDistance, borderExitClearance);
        if (ObstacleFreeDistance(recoveredDirection, clearance, out _) < clearance) return false;
        ResumeFoodHeading(recoveredDirection, "Food scent recovered");
        return true;
    }

    void CheckForFoodScent()
    {
        if (Time.time < foodApproachSuppressedUntil) return;
        var foodSources = FoodScent.ActiveSources;
        Vector2 position = Position;
        foreach (FoodScent food in foodSources)
        {
            if (!WorldContext.Same(this, food)) continue;
            float strength = food.GetScentStrength(position);
            if (strength <= 0f) continue;
            trackedFoodScent = food;
            currentState = AntState.FollowingScent;
            lastScentStrength = strength;
            scentCheckTimer = 0f;
            return;
        }
    }

    void FollowScent()
    {
        if (isFollowingBorder && !ValidFoodSignal)
        {
            EndBorder("Tracked food unavailable");
            trackedFoodScent = null;
            ResumeExploration();
            CheckForFoodScent();
            if (currentState == AntState.FollowingScent)
                generalDirection = transform.InverseTransformDirection(currentDirection);
            return;
        }
        // Keep the existing scent goal; only execution is collision constrained.
        MoveWithObstacles(transform.TransformDirection(generalDirection));
        if (currentState != AntState.FollowingScent) return;
        scentCheckTimer += Time.deltaTime;
        if (scentCheckTimer >= scentCheckTime)
        {
            float currentScent = GetCurrentFoodScent();
            if (TryExitBorderOnFoodScentRecovery(currentScent)) return;
            UpdateScentDirection(currentScent);
        }
        if (!isFollowingBorder) return;
        if (speed <= 0 || visualNavigationActive || investigationActive || portalSteering || excavationTravelActive)
            ResetGradient("Steering suspended");
        else ConfirmFoodGradient(speed * Time.deltaTime);
    }

    void UpdateScentDirection(float currentScent)
    {
        if (isFollowingBorder)
        { lastScentStrength = currentScent; scentCheckTimer = 0f; return; }
        if (currentScent > lastScentStrength)
        {
            lastScentStrength = currentScent;
        }
        else
        {
            Vector2 goalBeforeReversal = transform.TransformDirection(generalDirection);
            generalDirection = Quaternion.Euler(0f, 0f, scentTurnAngle) * -generalDirection;
            if (currentState == AntState.FollowingScent)
                LogNavigationEvent("FoodScentReversal", foodReversal: true,
                    goalBefore: goalBeforeReversal, goalAfter: transform.TransformDirection(generalDirection));
            lastScentStrength = currentScent;
        }
        scentCheckTimer = 0f;
    }

    float GetCurrentFoodScent()
    {
        if (isFollowingBorder) return ValidFoodSignal ? trackedFoodScent.GetScentStrength(Position) : 0f;
        float strongest = 0f;
        var foodSources = FoodScent.ActiveSources;
        foreach (FoodScent food in foodSources)
            if (WorldContext.Same(this, food)) strongest = Mathf.Max(strongest, food.GetScentStrength(Position));
        return strongest;
    }

    [Header("Border Following")]
    [SerializeField, Min(.01f)] private float borderClearance = .1f;
    [SerializeField, Min(0f)] private float borderCorrectionStrength = 2f;
    [SerializeField, Min(.1f)] private float borderExitClearance = 1.5f;
    [SerializeField, Min(.05f)] private float borderExitConfirmation = .3f;
    [SerializeField, Min(.01f)] private float borderHomeProgressTolerance = .15f;
    private float borderEntryHomeDistance;
    [SerializeField, Min(.1f)] private float borderMinimumLoopDistance = 6f;
    [SerializeField, Min(.1f)] private float borderLoopPositionTolerance = .6f;
    [SerializeField, Range(0f, 90f)] private float borderLoopHeadingTolerance = 55f;
    [SerializeField, Min(.1f)] private float failedDetourMemorySeconds = 15f;
    private bool isFollowingBorder, borderLeftStart, borderReversed, borderAnchorPending;
    // +1 keeps the wall on the left; -1 keeps it on the right.
    private int borderSide, failedBorderSide, failedBorderAttempts;
    private Vector2 borderStartPosition, borderStartDirection, borderNormal, borderHeading;
    private Vector2 borderGoalDirection, failedBorderPosition;
    private float borderDistance, borderClearTime, borderGoalCheckTime, borderStalledTime;
    private float failedBorderUntil, foodApproachSuppressedUntil;
    private Collider2D currentBorderObstacle;
    private FoodScent trackedFoodScent;
    private string lastDetourResult = "None";
    private AntState borderBehavior;
    public string NavigationStatus
    {
        get
        {
            string mode = currentState == AntState.OrientingForReturn ? "In-place turn" :
                isFollowingBorder ? "FollowingBorder" : "Direct";
            string status = $"Behavior: {currentState}\nNavigation: {(visualNavigationActive ? "Visual / " : "")}{mode}" +
                $"\nFailed attempts: {failedBorderAttempts}\nLast exit: {navigationLastExitReason}";
            if (currentState == AntState.OrientingForReturn)
                return status + $"\nStrategy: {(orientToTrail ? "Food Trail" : "Path Integration")}" +
                    $"\nReturn heading: {returnHeading:F2}\nRemaining: {RemainingReturnAngle:F1}°" +
                    $"\nInterrupted by traffic: {trafficOwnedStep || trafficPassing}";
            if (!isFollowingBorder) return status;
            status += $"\nEntry: {borderEntry}, now {borderBehavior}\nFollowing side: {(borderSide > 0 ? "Left" : "Right")}" +
                $"\nCurrent obstacle: {(currentBorderObstacle != null ? currentBorderObstacle.name : "None")}" +
                $"\nBorder travel: {borderDistance:F2}\nAnchor: {(borderAnchorPending ? "pending" : "set")}, distance {Vector2.Distance(Position,borderStartPosition):F2}" +
                $"\nLoop armed: {BorderLoopArmed}, net turn {borderTurn:F0}°";
            if (currentState != AntState.FollowingScent || visualNavigationActive || investigationActive || portalSteering || excavationTravelActive)
                return status + $"\nGoal: {borderGoalDirection:F2}, clear for {borderClearTime:F2}s";
            if (!ValidFoodSignal) return status + "\nTracked food unavailable";
            float value = trackedFoodScent.GetScentStrength(Position);
            return status + $"\nFood: {value:F4}, sampled minimum: {minimumBorderFoodScent:F4}" +
                $"\nWeak thresholds met: {WeakRecoveryReady(value)}\nGradient candidate: {scentCandidate:F3}" +
                $"\nSwept clearance: {gradientFree:F2} / {GradientProbe(speed * Time.fixedDeltaTime):F2}" +
                $"\nGradient exit: {gradientStatus} ({gradientTime:F2} / {borderExitConfirmation:F2}s)";
        }
    }
    private bool CompactCircuit => Mathf.Abs(borderTurn) >= 360f - Mathf.Min(55f, borderLoopHeadingTolerance) &&
        borderDistance >= Mathf.Max(.25f, physicalRadius * 4f);
    private bool BorderLoopArmed => isFollowingBorder && !borderAnchorPending &&
        (CompactCircuit || borderLeftStart && borderDistance >= Mathf.Max(.1f, borderMinimumLoopDistance));
    private static Vector2 LeftNormal(Vector2 vector) => new Vector2(-vector.y, vector.x);

    void BeginBorder(RaycastHit2D hit)
    {
        CommitFoodInvestigationToBorder();
        int previousSide = borderSide;
        float previousEntryDistance = navigationDistanceSinceEntry;
        borderNormal = hit.normal;
        Vector2 tangent = LeftNormal(borderNormal);
        float probe = Mathf.Max(.1f, obstacleDetectionDistance);
        float leftFree = ObstacleFreeDistance(tangent, probe, out _);
        float rightFree = ObstacleFreeDistance(-tangent, probe, out _);
        float leftScore = leftFree + Vector2.Dot(tangent, desiredMovement) * .2f;
        float rightScore = rightFree - Vector2.Dot(tangent, desiredMovement) * .2f;
        bool retry = Time.time < failedBorderUntil &&
            Vector2.Distance(Position, failedBorderPosition) < Mathf.Max(1f, borderLoopPositionTolerance * 3f);
        borderSide = retry ? -failedBorderSide : Mathf.Approximately(leftScore, rightScore)
            ? (Random.value < .5f ? 1 : -1) : leftScore > rightScore ? 1 : -1;
        if (!retry) failedBorderAttempts = 0;
        isFollowingBorder = avoidanceActive = true;
        borderEntry = portalSteering ? "Portal" : excavationTravelActive ? "Excavation" :
            visualNavigationActive ? "Visual" : investigationActive ? "Investigation" : currentState.ToString();
        ResetGradient("Entry");
        borderTurn = 0;
        borderBehavior = currentState;
        currentBorderObstacle = hit.collider;
        borderStartPosition = Position;
        borderEntryHomeDistance = homeVector.magnitude;
        borderHeading = borderStartDirection = tangent * borderSide;
        borderGoalDirection = desiredMovement;
        borderFoodScentSource = trackedFoodScent;
        minimumBorderFoodScent = ValidFoodSignal
            ? trackedFoodScent.GetScentStrength(Position) : float.PositiveInfinity;
        borderDistance = borderClearTime = borderStalledTime = borderGoalCheckTime = 0f;
        borderLeftStart = borderReversed = false;
        borderAnchorPending = true;
        lastDetourResult = "In progress";
        navigationEntrySequence++;
        navigationHasEntry = true;
        navigationDistanceSinceEntry = 0f;
        navigationReportedBorderHeading = borderHeading;
        LogNavigationEvent("BorderEntered", sideChanged: previousSide != 0 && previousSide != borderSide,
            previousEntryDistance: previousEntryDistance);
    }

    void EndBorder(string result)
    {
        bool wasFollowing = isFollowingBorder;
        if (wasFollowing) navigationLastExitReason = result;
        isFollowingBorder = avoidanceActive = false;
        // Log after the mode changes, before clearing the collider reference.
        if (wasFollowing) LogNavigationEvent("BorderExited");
        currentBorderObstacle = null;
        borderFoodScentSource = null;
        borderAnchorPending = borderLeftStart = false;
        borderGoalDirection = scentCandidate = Vector2.zero;
        borderClearTime = borderGoalCheckTime = gradientFree = 0;
        ResetGradient("Inactive");
        lastDetourResult = result;
        scentCheckTimer = 0f;
        if (currentState == AntState.FollowingScent && ValidFoodSignal)
            lastScentStrength = trackedFoodScent.GetScentStrength(Position);
        else if (currentState == AntState.FollowingNestScent)
            lastScentStrength = GetNestScentStrength();
    }

    Vector2 BorderGoal(bool requireScentGradient = false)
    {
        if (portalSteering) return (portalGoal - Position).normalized;
        if (excavationTravelActive) return (excavationTravelGoal-Position).normalized;
        if (visualNavigationActive && VisualTargetValid) return (visibleTargetPoint - Position).normalized;
        if (investigationActive) return investigationDirection;
        if (currentState == AntState.FollowingFoodTrail) return trailHeading;
        if (currentState == AntState.ReturningToNest) return homeVector.normalized;
        if (currentState == AntState.ReturningToFood) return (rememberedFoodDestination + homeVector).normalized;
        if (currentState != AntState.FollowingScent && currentState != AntState.FollowingNestScent)
            return generalDirection.normalized;
        if (currentState == AntState.FollowingScent && !ValidFoodSignal) return Vector2.zero;
        // Four local antenna samples, never the food source's coordinates.
        float sample = Mathf.Max(.05f, physicalRadius);
        Vector2 gradient = new Vector2(
            BorderScent(Position + Vector2.right * sample) - BorderScent(Position - Vector2.right * sample),
            BorderScent(Position + Vector2.up * sample) - BorderScent(Position - Vector2.up * sample));
        return gradient.sqrMagnitude > .00000001f ? gradient.normalized
            : requireScentGradient ? Vector2.zero : borderGoalDirection;
    }

    float BorderScent(Vector2 point)
    {
        return currentState == AntState.FollowingNestScent
            ? nestScent != null ? nestScent.GetScentStrength(point) : 0f
            : trackedFoodScent.GetScentStrength(point);
    }

    void FailBorder(string reason)
    {
        if (investigationActive) StopScentInvestigation(true);
        failedBorderPosition = borderStartPosition;
        failedBorderSide = borderSide;
        failedBorderUntil = Time.time + Mathf.Max(.1f, failedDetourMemorySeconds);
        failedBorderAttempts++;
        EndBorder(reason);
        if (portalSteering) return;
        if (excavationTravelActive) { excavationController.NotifyCycleBorderFailure(reason); return; }
        if (currentState == AntState.Exploring || currentState == AntState.PersistentSearch)
        {
            SearchFailed();
            if (currentState == AntState.Exploring) BeginPersistentSearch();
        }
        else if (carriedFoodAmount <= 0f &&
            (currentState == AntState.FollowingScent || currentState == AntState.ReturningToFood))
        {
            if (failedBorderAttempts >= 2)
            {
                // Temporary rejection of this approach, not permanent food knowledge.
                foodApproachSuppressedUntil = failedBorderUntil;
                generalDirection = currentDirection = borderHeading;
                currentState = AntState.Exploring;
            }
        }
        else if (currentState == AntState.FollowingFoodTrail)
            AbandonFoodTrail("Unsuccessful obstacle detour");
        // Homing ants always keep their return goal and any carried food.
    }

    void MoveAlongBorder(float step)
    {
        if (borderBehavior != currentState)
        { borderBehavior = currentState; borderGoalCheckTime = borderClearTime = 0f; ResetGradient("Behavior changed"); }
        borderGoalCheckTime -= Time.deltaTime;
        if (excavationTravelActive || currentState == AntState.ReturningToNest || currentState == AntState.FollowingFoodTrail || borderGoalCheckTime <= 0f)
        {
            borderGoalDirection = BorderGoal();
            borderGoalCheckTime = Mathf.Max(.05f, scentCheckTime);
        }
        float exitDistance = Mathf.Max(step, Mathf.Max(obstacleDetectionDistance, borderExitClearance));
        bool goalClear = borderGoalDirection.sqrMagnitude > .001f &&
            ObstacleFreeDistance(borderGoalDirection, exitDistance, out _) >= exitDistance &&
            MovementEndpointAllowed(Position + borderGoalDirection * step);
        if (goalClear && visualNavigationActive && VisualTargetValid)
        {
            float visibleDistance = Vector2.Distance(Position, visibleTargetPoint);
            if (visibleDistance > exitDistance)
                goalClear = ObstacleFreeDistance(borderGoalDirection, visibleDistance, out _) >= visibleDistance;
        }
        if(excavationTravelActive&&goalClear)goalClear=ExcavationNavigationSegmentClear(Position,excavationTravelGoal);
        borderClearTime = goalClear ? borderClearTime + Time.deltaTime : 0f;
        if (excavationTravelActive && goalClear && borderDistance >= Mathf.Max(.25f,physicalRadius*2f) && borderClearTime >= Mathf.Max(.05f,borderExitConfirmation))
        {
            Vector2 goal=borderGoalDirection;EndBorder("Dirt transportation route clear");ExecuteBorderStep(goal,step);return;
        }
        // Only PI-based homing may use this exit. Food seeking keeps its
        // separate scent-recovery handoff and never uses a goal-clear exit.
        bool behaviorSteering = !portalSteering && !excavationTravelActive && !visualNavigationActive && !investigationActive;
        if (behaviorSteering && currentState == AntState.ReturningToNest && goalClear &&
            borderDistance >= Mathf.Max(.25f, physicalRadius * 2f) &&
            borderClearTime >= Mathf.Max(.05f, borderExitConfirmation) &&
            homeVector.magnitude + Mathf.Max(.01f, borderHomeProgressTolerance) <= borderEntryHomeDistance)
        {
            Vector2 goal = borderGoalDirection;
            EndBorder("Useful route found");
            ExecuteBorderStep(goal, step);
            return;
        }

        if (behaviorSteering && currentState == AntState.FollowingFoodTrail && trailBorderRouteValid && goalClear &&
            borderDistance >= Mathf.Max(.25f, physicalRadius * 2f) &&
            borderClearTime >= Mathf.Max(.05f, borderExitConfirmation))
        {
            EndBorder("Food trail reacquired");
            SetFoodTrailTravel(false, afterBorder: true);
            ExecuteBorderStep(trailHeading, step);
            return;
        }

        if (investigationActive && goalClear && borderDistance >= Mathf.Max(.25f, physicalRadius * 2f) &&
            borderClearTime >= Mathf.Max(.05f, borderExitConfirmation))
        {
            EndBorder("Investigation route clear");
            ExecuteBorderStep(investigationDirection, step);
            return;
        }
        float preferredClearance = PreferredBorderTrafficClearance();
        float sense = Mathf.Max(obstacleDetectionDistance, preferredClearance + physicalRadius + .2f);
        RaycastHit2D surface = default;
        float nearest = float.PositiveInfinity;
        // Side diagonals reacquire convex corners and rounded ends locally.
        for (int i = 0; i < 3; i++)
        {
            Vector2 probe = Quaternion.Euler(0f, 0f, borderSide * (45f + 45f * i)) * borderHeading;
            SenseObstacle(probe, sense, out var hit);
            if (hit.collider != null && hit.distance < nearest)
            { nearest = hit.distance; surface = hit; }
        }
        // At the outer edge of sensing, the normal can fall between all three
        // probes. Recheck the last inward direction before curling in free space.
        if (surface.collider == null && borderNormal.sqrMagnitude > .001f)
            SenseObstacle(-borderNormal, sense + step, out surface);
        float forwardFree = SenseObstacle(borderHeading, Mathf.Max(step, physicalRadius + preferredClearance), out var front);
        if (front.collider != null && forwardFree < step + obstacleClearance) surface = front;
        Vector2 intended;
        float gap = float.PositiveInfinity;
        if (surface.collider != null)
        {
            currentBorderObstacle = surface.collider; // Preserve the attempt across collider changes.
            borderNormal = surface.normal;
            Vector2 tangent = LeftNormal(borderNormal) * borderSide;
            gap = Vector2.Dot(Position - surface.point, borderNormal) - physicalRadius;
            float correction = Mathf.Clamp((preferredClearance - gap) * borderCorrectionStrength, -.65f, .65f);
            intended = (tangent + borderNormal * correction).normalized;
        }
        else
            intended = Quaternion.Euler(0f, 0f, borderSide * 30f) * borderHeading;

        // Prefer settled contact, but arm even if repeated curls never find it.
        if (borderAnchorPending && borderDistance >= physicalRadius &&
            (gap <= preferredClearance + .15f || borderDistance >= sense))
        {
            borderAnchorPending = false;
            borderStartPosition = Position;
            borderStartDirection = borderHeading;
            borderTurn = 0;
            borderLeftStart = false;
        }

        Vector2 selected = Vector2.zero;
        float best = float.NegativeInfinity;
        for (int i = 0; i < 13; i++)
        {
            float angle = i == 0 ? 0f : ((i + 1) / 2) * 30f * (i % 2 == 1 ? 1f : -1f);
            Vector2 candidate = Quaternion.Euler(0f, 0f, angle) * intended;
            float free = ObstacleFreeDistance(candidate, Mathf.Max(step, physicalRadius), out _);
            if (free < step || !MovementEndpointAllowed(Position + candidate * step)) continue;
            float score = Vector2.Dot(candidate, intended) + .35f * Vector2.Dot(candidate, borderHeading);
            if (score > best) { best = score; selected = candidate; }
        }
        Vector2 before = Position;
        if (selected.sqrMagnitude > .001f) ExecuteBorderStep(selected, step);
        else antMovementBlocked = false; // No traffic commit this tick. Do not inherit a prior wait.
        float traveled = Vector2.Distance(before, Position);
        borderDistance += traveled;
        float fromStart = Vector2.Distance(Position, borderStartPosition);
        if (fromStart > Mathf.Max(.1f, borderLoopPositionTolerance) * 2f) borderLeftStart = true;
        if (traveled > .00001f)
        {
            Vector2 nextHeading = antMovementAdjusted ? selected : executedMovement;
            if (!antMovementAdjusted && !borderAnchorPending)
                borderTurn += Vector2.SignedAngle(borderHeading, nextHeading);
            borderHeading = nextHeading;
            borderStalledTime = 0f;
        }
        else if (!antMovementBlocked)
        {
            borderStalledTime += Time.deltaTime;
            if (borderStalledTime >= Mathf.Max(.1f, obstacleFailureInterval))
            {
                borderStalledTime = 0f;
                if (!borderReversed)
                {
                    borderReversed = true;
                    borderSide = -borderSide;
                    borderHeading = -borderHeading;
                    borderTurn = 0;
                    borderStartPosition = Position;
                    ResetGradient("Reversed");
                    borderLeftStart = false;
                    borderStartDirection = borderHeading;
                    navigationReportedBorderHeading = borderHeading;
                    LogNavigationEvent("BorderSideReversed", directionChanged: true, sideChanged: true);
                }
                else FailBorder("Locally blocked after retreat");
            }
        }
        ObserveNavigationDirectionEvent();
        // A clear cached goal alone does not imply a usable exit. Each authority
        // above has already had its opportunity to take a confirmed route.
        float returnTolerance = Mathf.Max(.1f, borderLoopPositionTolerance);
        if (!borderLeftStart) returnTolerance = Mathf.Min(returnTolerance, physicalRadius * 2f);
        if (BorderLoopArmed && traveled > .00001f && !antMovementAdjusted &&
            fromStart <= returnTolerance &&
            Vector2.Dot(borderHeading, borderStartDirection) >= Mathf.Cos(borderLoopHeadingTolerance * Mathf.Deg2Rad))
            FailBorder("Likely unsuccessful loop");
    }

    void ExecuteBorderStep(Vector2 heading, float step)
    {
        CommitAntAwareMovement(heading, step);
    }
}
