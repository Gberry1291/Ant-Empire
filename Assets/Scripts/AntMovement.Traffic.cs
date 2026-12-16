using UnityEngine;

public partial class AntMovement
{
    [Header("Local Traffic")]
    [SerializeField, Min(.1f)] private float passingCommitmentDuration = 2f;
    [SerializeField, Min(.01f)] private float sameDirectionFollowingDistance = .35f;
    [SerializeField, Min(.01f)] private float preferredTrafficLaneOffset = .2f;
    [SerializeField, Min(.001f)] private float outerObstacleLaneMargin = .04f;
    [SerializeField, Min(.02f)] private float trafficYieldDuration = .25f;
    [SerializeField, Min(.5f)] private float trafficRetreatTimeout = 6f;
    [SerializeField] private bool logTrafficEvents;
    private bool trafficRetreating;
    private const int MaxRetreatRequestDepth = 8;
    private AntMovement retreatRoot, retreatRequester, retreatSpaceRequest;
    private int retreatGeneration, retreatRootGeneration, retreatDepth;
    private AntMovement RetreatPriority => retreatRoot != null ? retreatRoot.trafficPeer : null;
    private float trafficStall, retreatElapsed, retreatDistance;
    private Vector2 retreatDirection, retreatPocket;
    private bool retreatPocketSelected;
    private readonly Vector2[] trafficBreadcrumbs = new Vector2[32];
    private int breadcrumbHead, breadcrumbCount;
    [SerializeField] private bool showTrafficDirections;
    private bool trafficPassing, trafficYielding;
    private AntMovement trafficPeer, trafficFollowingPeer, previousFollowingPeer;
    private float followingStall;
    private bool previousFollowingMoved;
    private Vector2 trafficReference, trafficStart, trafficIntention, trafficActual;
    private Vector2 taskNavigationDirection, trafficManeuverHeading, trafficMovementIntention;
    private bool trafficEvaluated, trafficOwnedStep, trafficStepLimited;
    private bool excavationTrafficHandover;
    private bool excavationSeparating;
    private MovementRestriction trafficRestriction;
    private AntMovement trafficBlocker;
    private string trafficEndReason = "None";
    private float trafficElapsed, trafficRetryRemaining;
    private AntState trafficTask;
    private VisualTargetKind trafficVisualTask;
    private int trafficReportedLane;
    public bool IsLoaded => CarriedFoodAmount > 0f || (excavationController != null && excavationController.CarryingDirt);

    bool HasTrafficPriority(AntMovement peer) =>
        IsLoaded != peer.IsLoaded ? IsLoaded : GetEntityId().GetHashCode() < peer.GetEntityId().GetHashCode();

    private bool TrafficOwnsSteering => trafficPassing;
    private bool HasExcavationClearanceCommitment => trafficYielding || trafficRetreating ||
        retreatRequester != null || retreatSpaceRequest != null ||
        (trafficPeer != null && (trafficPeer.trafficRetreating ||
            (!trafficPeer.TrafficStationary && !HasTrafficPriority(trafficPeer))));

    internal void HandoverExcavationTraffic()
    {
        // Drop the route bearing while keeping the reference and peer of any clearance maneuver.
        taskNavigationDirection = desiredMovement = Vector2.zero;
        excavationTravelGoal = Vector2.zero;
        if (trafficPassing && !HasExcavationClearanceCommitment)
            ClearTrafficManeuver("Return ended; reevaluating pass for local excavation search");
        else
            // Arrival uses this physics tick without issuing a movement command.
            excavationTrafficHandover = trafficPassing || trafficYielding;
    }
    internal bool ExcavationTrafficSteering => TrafficOwnsSteering;
    internal bool ExcavationTrafficActive => trafficOwnedStep || trafficFollowingPeer != null;
    internal float TrafficProgressGrace => Mathf.Max(passingCommitmentDuration, trafficRetreating ? trafficRetreatTimeout : 0f) + trafficYieldDuration;
    private string TrafficMode => trafficYielding ? "Waiting for peer to pass" :
        trafficRetreating ? (trafficBlocker != null ? "Waiting for retreat space" : "Retreating") :
        trafficPassing ? "Passing right" : trafficFollowingPeer != null ? "Following" : "Normal";
    public string TrafficStatus =>
        $"Traffic: {TrafficMode}    " +
        $"Authority: {(trafficOwnedStep || trafficFollowingPeer != null ? "Traffic" : isFollowingBorder ? "Border" : "Task")}\n" +
        $"Load: {(IsLoaded ? "Loaded" : "Empty")}    Right of way: {(trafficPeer == null ? "None" : HasTrafficPriority(trafficPeer) ? "Own" : "Peer")}\n" +
        $"Navigation: {trafficIntention:F2}    Movement: {trafficMovementIntention:F2}    Executed: {trafficActual:F2}\n" +
        $"Peer: {TrafficPeerLabel(trafficPeer != null ? trafficPeer : trafficFollowingPeer)}    Maneuver: {trafficElapsed:F1}s    Last end: {trafficEndReason}\n" +
        $"Retreat: {retreatElapsed:F1}s / {retreatDistance:F2} units    Direction: {retreatDirection:F2}\n" +
        $"Retreat request: {TrafficPeerLabel(retreatSpaceRequest)}    Request priority: {TrafficPeerLabel(RetreatPriority)}    Depth: {retreatDepth}\n" +
        $"Safety: {trafficRestriction}    Blocker: {TrafficPeerLabel(trafficBlocker)}    Step constrained: {trafficStepLimited}    Excavation progress paused: {excavationController != null && excavationController.TrafficProgressSuspended}";

    static string TrafficPeerLabel(AntMovement peer) => peer != null ? peer.GetEntityId().ToString() : "None";

    void LogTraffic(string message)
    { if (logTrafficEvents) Debug.Log($"[Traffic ant={GetEntityId()}] {message}", this); }

    internal void ClearTrafficManeuver(string reason)
    {
        if (trafficPassing || trafficYielding)
        {
            trafficEndReason = reason;
            excavationController?.RecordReturnTrafficEvent(false, trafficPeer, reason);
            LogTraffic(reason);
        }
        trafficPassing = trafficYielding = false;
        trafficPeer = trafficFollowingPeer = previousFollowingPeer = null;
        followingStall = 0f;
        trafficManeuverHeading = Vector2.zero;
        trafficElapsed = trafficStall = trafficRetryRemaining = 0f;
        trafficRetreating = retreatPocketSelected = false;
        retreatElapsed = retreatDistance = 0f;
        retreatDirection = Vector2.zero;
        retreatRoot = retreatRequester = retreatSpaceRequest = null;
        retreatDepth = 0;
        retreatGeneration++;
    }

    void ValidateTrafficTask()
    {
        if ((trafficPeer != null && !WorldContext.Same(this, trafficPeer)) ||
            (previousFollowingPeer != null && !WorldContext.Same(this, previousFollowingPeer)) ||
            (retreatRoot != null && !WorldContext.Same(this, retreatRoot)) ||
            (retreatRequester != null && !WorldContext.Same(this, retreatRequester)))
            ClearTrafficManeuver("Peer changed world");
        if (trafficTask != currentState || trafficVisualTask != visualTargetKind ||
            currentState == AntState.Collecting || currentState == AntState.Resting || currentState == AntState.AtNest)
        {
            ClearTrafficManeuver("Task changed or arrived");
            breadcrumbCount = 0;
            trafficActual = Vector2.zero;
        }
        trafficTask = currentState;
        trafficVisualTask = visualTargetKind;
        if (!isFollowingBorder) trafficReportedLane = 0;
    }

    Vector2 NavigationIntention(Vector2 fallback)
    {
        Vector2 goal = fallback;
        if (!isFollowingBorder)
        {
            // Advertise the committed departure bearing to approaching peers while
            // keeping the usual loaded right of way. The worker requests no travel.
            if (currentState == AntState.OrientingForReturn) goal = returnHeading;
            else if (taskNavigationDirection.sqrMagnitude > .001f) goal = taskNavigationDirection;
            else if (visualNavigationActive && VisualTargetValid) goal = visibleTargetPoint - Position;
            else if (investigationActive) goal = investigationDirection;
            else if (currentState == AntState.FollowingFoodTrail) goal = trailHeading;
            else if (currentState == AntState.ReturningToNest) goal = homeVector;
            else if (currentState == AntState.ReturningToFood) goal = rememberedFoodDestination + homeVector;
            else if (currentState == AntState.FollowingScent || currentState == AntState.FollowingNestScent)
                goal = transform.TransformDirection(generalDirection);
        }
        return goal.sqrMagnitude > .001f ? goal.normalized : fallback.normalized;
    }

    bool TrafficStationary
    {
        get
        {
            if (InTransit || speed <= 0f) return true;
            if (excavationController != null && excavationController.ControlsMovement)
                return excavationController.IsDigging || excavationController.EntranceBlinkActive;
            return !investigationActive && !visualNavigationActive &&
                (currentState == AntState.Collecting || currentState == AntState.AtNest ||
                 currentState == AntState.Resting || currentState == AntState.SearchingForUnexplored ||
                 currentState == AntState.ShouldBeHome);
        }
    }

    float PreferredBorderTrafficClearance()
    {
        if (trafficReportedLane != borderSide)
        {
            trafficReportedLane = borderSide;
            LogTraffic(borderSide < 0 ? "Inner obstacle lane (wall right)" : "Outer obstacle lane (wall left)");
        }
        if (borderSide < 0) return borderClearance;
        float extra = AntFootprintRadius() * 2f + Mathf.Max(outerObstacleLaneMargin, antSeparationClearance);
        // A second wall may make the outer lane impossible. Keep the original
        // corridor clearance there; final traffic safety supplies single-file yielding.
        if (borderNormal.sqrMagnitude > .001f && ObstacleFreeDistance(borderNormal, extra, out _) < extra)
            return borderClearance;
        return borderClearance + extra;
    }

    void CommitAntAwareMovement(Vector2 heading, float step) =>
        CommitAntAwareMovementWithTrafficBudget(heading, step, 0f, false);

    void CommitAntAwareMovementWithTrafficBudget(Vector2 heading, float step,
        float excavationTrafficBudget, bool excavationLateralStep)
    {
        ValidateTrafficTask();
        trafficEvaluated = true;
        bool continuing = TrafficOwnsSteering;
        trafficOwnedStep = continuing;
        trafficFollowingPeer = null;
        antMovementAdjusted = antMovementBlocked = false;
        trafficActual = Vector2.zero;
        trafficStepLimited = false;
        trafficRestriction = MovementRestriction.None;
        trafficBlocker = null;
        trafficMovementIntention = heading.normalized;
        trafficIntention = NavigationIntention(heading);
        float dt = Mathf.Max(.0001f, Time.fixedDeltaTime);
        float ownRadius = AntFootprintRadius();
        if (previousFollowingPeer != null) followingStall = previousFollowingMoved ? 0f : followingStall + dt;
        previousFollowingMoved = false;
        trafficRetryRemaining = Mathf.Max(0f, trafficRetryRemaining - dt);
        if (trafficPassing) trafficElapsed += dt;
        if (trafficRetreating) retreatElapsed += dt;
        if (!GatherNearbyAnts(Mathf.Max(step, excavationTrafficBudget), ownRadius))
        {
            retreatSpaceRequest = null;
            if (trafficPassing && (trafficRetreating ? retreatElapsed >= trafficRetreatTimeout : trafficElapsed >= passingCommitmentDuration))
            {
                ClearTrafficManeuver("Traffic timed out with saturated peer query");
                trafficRetryRemaining = Mathf.Max(.02f, trafficYieldDuration);
            }
            antMovementAdjusted = antMovementBlocked = true;
            trafficStepLimited = true;
            trafficRestriction = MovementRestriction.QuerySaturated;
            return;
        }

        bool emptyFrontSearch = !IsLoaded && excavationController != null &&
            excavationController.SearchingExcavationFront;
        bool nearPortal = portalSteering || (portal != null &&
            Vector2.Distance(Position, portal.Center) <= portal.Reach(this) + antDetectionRadius);
        int encounter = -1;
        float closest = float.PositiveInfinity, followScale = 1f, followLimit = step;
        Vector2 escape = Vector2.zero;
        bool peerPresent = false;
        AntMovement spaceRequester = null;
        for (int i = 0; i < nearbyAntCount; i++)
        {
            AntMovement peer = nearbyAntOwners[i];
            if (CanAcceptRetreatRequest(peer) && (spaceRequester == null || peer.RetreatPriority.HasTrafficPriority(spaceRequester.RetreatPriority)))
                spaceRequester = peer;
            Vector2 delta = nearbyAntPositions[i] - Position;
            float distance = delta.magnitude;
            float combined = ownRadius + nearbyAntRadii[i] + antSeparationClearance;
            if (peer == trafficPeer && distance < combined + Mathf.Max(antDetectionRadius, sameDirectionFollowingDistance))
            {
                // A curved retreat can change bearing before either ant passes.
                peerPresent = trafficRetreating
                    ? !trafficYielding || Vector2.Dot(delta, retreatDirection) < combined
                    : Vector2.Dot(delta, trafficReference) > -combined;
            }
            if (distance < combined - .0001f)
            {
                Vector2 away = distance > .0001f ? -delta / distance : CoincidentAntSeparation(peer);
                escape += away * (combined - distance + .05f);
            }
            // Retain separation and retreat requests, without initiating a pass.
            if (currentState == AntState.OrientingForReturn) continue;
            float ahead = Vector2.Dot(delta, trafficIntention);
            float across = Mathf.Abs(Vector2.Dot(delta, new Vector2(trafficIntention.y, -trafficIntention.x)));
            if (ahead < 0f || ahead > combined + Mathf.Max(antDetectionRadius, step * 2f) || across > combined + .04f) continue;
            Vector2 peerIntention = peer.trafficIntention.sqrMagnitude > .001f
                ? peer.trafficIntention : peer.NavigationIntention(peer.currentDirection);
            float alignment = peer == previousFollowingPeer ? .6f : .75f;
            bool sameDirection = !peer.TrafficStationary && Vector2.Dot(trafficIntention, peerIntention) > alignment;
            // A clear sidestep can leave a queue even when its new bearing no
            // longer matches the searcher it was following along the front.
            if (emptyFrontSearch && excavationLateralStep && !peer.IsLoaded && !peer.trafficPassing &&
                peer.excavationController != null && peer.excavationController.SearchingExcavationFront &&
                (sameDirection || Vector2.Dot(excavationController.ExcavationFrontDirection, peerIntention) > .75f))
            {
                if (previousFollowingPeer == peer)
                    LogTraffic("Following released for a clear excavation sidestep");
                continue;
            }
            // Two radial approaches can be side by side. Use the actual
            // contact distance so neither mistakes the other for a leader.
            if (nearPortal && sameDirection && across >= combined) continue;
            if (sameDirection)
            {
                float gap = Mathf.Max(0f, ahead - combined);
                float spacing = Mathf.Max(.01f, sameDirectionFollowingDistance);
                // Follow without lateral pressure. Physical safety still clamps
                // the complete segment even when the leader stops this tick.
                float buffer = Mathf.Min(spacing * .25f, combined * .25f);
                // A stalled follower may close the comfort gap. The physical
                // sweep still protects separation, including at crossing angles.
                if (portalSteering || peer == previousFollowingPeer && followingStall >= trafficYieldDuration && (nearPortal || IsLoaded && !peer.IsLoaded))
                {
                    float contact = ahead - Mathf.Sqrt(Mathf.Max(0f, combined * combined - across * across));
                    gap = Mathf.Max(0f, contact);
                    buffer = 0f;
                }
                followLimit = Mathf.Min(followLimit, Mathf.Max(0f, gap - buffer));
                float scale = Mathf.Clamp01((gap - buffer) / spacing);
                if (scale < followScale) trafficFollowingPeer = peer;
                followScale = Mathf.Min(followScale, scale);
                continue;
            }
            // A front search chooses its own opening around stationary diggers.
            // The physical sweep below still treats them as obstacles.
            if (excavationController != null && excavationController.SearchingExcavationFront &&
                peer.excavationController != null && peer.excavationController.IsDigging) continue;
            if (distance < closest) { closest = distance; encounter = i; }
        }
        if (trafficRetreating && !RetreatEncounterValid())
        {
            ClearTrafficManeuver("Retreat encounter ended");
            trafficRetryRemaining = trafficYieldDuration;
        }
        if (spaceRequester != null && !trafficRetreating)
        {
            ClearTrafficManeuver("Giving retreat space");
            trafficPassing = true;
            trafficPeer = spaceRequester;
            trafficReference = trafficIntention;
            trafficStart = Position;
            BeginRetreat();
            retreatRoot = spaceRequester.retreatRoot;
            retreatRootGeneration = spaceRequester.retreatRootGeneration;
            retreatRequester = spaceRequester;
            retreatDepth = spaceRequester.retreatDepth + 1;
            retreatDirection = spaceRequester.retreatDirection;
            peerPresent = true;
        }
        if (previousFollowingPeer != trafficFollowingPeer) followingStall = 0f;
        previousFollowingPeer = trafficFollowingPeer;
        if (trafficPassing)
        {
            // Near an entrance the visible bearing can turn quickly; finish
            // stale passing references before they carry us past that objective.
            float referenceLimit = visualNavigationActive && visualTargetKind == VisualTargetKind.Nest ? .866f : .25f;
            if (trafficPeer == null || !trafficPeer.gameObject.activeInHierarchy)
                ClearTrafficManeuver("Traffic peer removed");
            else if (emptyFrontSearch && !HasExcavationClearanceCommitment && !trafficPeer.IsLoaded &&
                trafficPeer.excavationController != null && trafficPeer.excavationController.IsDigging)
                ClearTrafficManeuver("Passing peer started digging; resuming local search");
            else if (!peerPresent && retreatRequester == null)
            {
                Vector2 delta = trafficPeer.Position - Position;
                float clearance = ownRadius + trafficPeer.AntFootprintRadius() + antSeparationClearance;
                bool passed = trafficRetreating
                    ? trafficYielding && Vector2.Dot(delta, retreatDirection) >= clearance
                    : Vector2.Dot(delta, trafficReference) <= -clearance;
                ClearTrafficManeuver(passed ? (trafficRetreating ? "Retreat peer passed" : "Passing peer cleared") : "Traffic peer left range");
            }
            else if (!trafficRetreating && !trafficYielding && !excavationTravelActive && !emptyFrontSearch && Vector2.Dot(trafficIntention, trafficReference) < referenceLimit)
                ClearTrafficManeuver("Passing route changed");
            else if ((trafficRetreating ? retreatElapsed >= trafficRetreatTimeout : trafficElapsed >= passingCommitmentDuration) ||
                !trafficRetreating && Vector2.Distance(Position, trafficStart) > Mathf.Max(antDetectionRadius * 3f, ownRadius * 8f))
            {
                ClearTrafficManeuver(trafficRetreating ? "Retreat timed out" : "Passing timed out");
                trafficRetryRemaining = Mathf.Max(.02f, trafficYieldDuration);
            }
        }
        if (!trafficPassing && !continuing && encounter >= 0 && trafficFollowingPeer == null && trafficRetryRemaining <= 0f)
        {
            trafficPassing = true;
            trafficPeer = nearbyAntOwners[encounter];
            trafficReference = trafficIntention;
            trafficManeuverHeading = currentDirection.sqrMagnitude > .001f ? currentDirection : trafficReference;
            trafficStart = Position;
            trafficElapsed = 0f;
            excavationController?.RecordReturnTrafficEvent(true, trafficPeer, "Passing started");
            if (logTrafficEvents) LogTraffic($"Passing started (keep right), peer={trafficPeer.GetEntityId()}");
        }

        // Let the task reacquire its heading on its next tick after a handoff.
        if (continuing && !trafficPassing)
        {
            trafficMovementIntention = Vector2.zero;
            return;
        }
        trafficOwnedStep |= trafficPassing;
        if (currentState == AntState.OrientingForReturn && !trafficPassing)
        {
            if (escape.sqrMagnitude <= .000001f) return;
            trafficOwnedStep = true;
        }
        if (trafficPassing)
        {
            step = Mathf.Max(step, excavationTrafficBudget);
            // Following regulates the route step. A pass has its own heading and
            // must be able to probe a full safe step, even with a third ant ahead.
            followScale = 1f;
            trafficFollowingPeer = null;
        }
        retreatSpaceRequest = null;
        if (trafficYielding && trafficPassing && (trafficRetreating || !HasTrafficPriority(trafficPeer)) && escape.sqrMagnitude < .000001f)
        {
            trafficMovementIntention = Vector2.zero;
            antMovementAdjusted = antMovementBlocked = true;
            return;
        }
        Vector2 chosen = heading.normalized;
        float requestedStep = step;
        step = Mathf.Min(step * followScale, trafficPassing ? step : followLimit);
        if (trafficRetreating)
        {
            chosen = ChooseRetreatHeading(ownRadius, ref step);
            antMovementAdjusted = true;
        }
        else if (trafficPassing)
        {
            Vector2 right = new Vector2(trafficReference.y, -trafficReference.x);
            float separation = ownRadius + trafficPeer.AntFootprintRadius() + antSeparationClearance;
            float lateral = Vector2.Dot(Position - trafficPeer.Position, right);
            bool mustYield = !trafficPeer.TrafficStationary && !HasTrafficPriority(trafficPeer);
            if (mustYield && lateral >= separation && escape.sqrMagnitude < .000001f)
            {
                if (!trafficYielding) LogTraffic("Moved aside, waiting for peer");
                trafficYielding = true;
                trafficMovementIntention = Vector2.zero;
                antMovementAdjusted = antMovementBlocked = true;
                return;
            }
            trafficYielding = false;
            float laneTarget = Mathf.Max(preferredTrafficLaneOffset, separation * (mustYield ? 1.1f : .6f));
            float pressure = Mathf.Clamp01((laneTarget - lateral) / Mathf.Max(.01f, laneTarget));
            Vector2 target = (trafficReference + right * pressure * Mathf.Max(0f, antAvoidanceStrength)).normalized;
            float turnBudget = Mathf.Max(0f, explorationTurnSpeed) * dt;
            float turn = Mathf.Clamp(Vector2.SignedAngle(trafficManeuverHeading, target), -turnBudget, turnBudget);
            chosen = Quaternion.Euler(0f, 0f, turn) * trafficManeuverHeading;
            if (trafficPeer.trafficRetreating && !trafficPeer.retreatPocketSelected && trafficPeer.RetreatPriority == this)
                chosen = (trafficPeer.Position - Position).normalized;
            trafficManeuverHeading = chosen;
            antMovementAdjusted = true;
        }
        if (escape.sqrMagnitude > .000001f)
        {
            // Never rotate the original navigation intention to escape an overlap.
            // The sweep only permits outward/tangential displacement until separated.
            chosen = escape.normalized;
            step = Mathf.Min(Mathf.Max(requestedStep, excavationTrafficBudget), Mathf.Max(.01f, escape.magnitude));
            antMovementAdjusted = true;
        }
        if (followScale < .999f) antMovementAdjusted = true;
        float travel = EvaluateLocalTravel(chosen, step, ownRadius, out trafficRestriction, out trafficBlocker);
        if (!trafficRetreating && travel < step * .9f && (trafficPassing || !emptyFrontSearch && trafficFollowingPeer == null && trafficBlocker != null || escape.sqrMagnitude > .000001f))
        {
            Vector2 reference = trafficPassing ? trafficReference : trafficIntention;
            AntMovement conflict = trafficPeer != null ? trafficPeer : encounter >= 0 ? nearbyAntOwners[encounter] : null;
            bool priority = conflict == null || HasTrafficPriority(conflict);
            float best = travel / Mathf.Max(.001f, step) + .2f * Vector2.Dot(chosen, reference);
            // A bounded emergency fan around the unchanged reference. Only the
            // local priority ant tries the alternate side; its peer keeps right/yields.
            for (int i = 0; i < 8; i++)
            {
                bool left = i % 2 != 0;
                if (left && !priority && escape.sqrMagnitude < .000001f) continue;
                float angle = (i / 2 + 1) * 35f * (left ? 1f : -1f);
                Vector2 candidate = Quaternion.Euler(0, 0, angle) * reference;
                float candidateTravel = SafeLocalTravel(candidate, step, ownRadius);
                float score = candidateTravel / Mathf.Max(.001f, step) + .2f * Vector2.Dot(candidate, reference) + (left ? 0f : .03f);
                if (candidateTravel > .00001f && score > best)
                { best = score; chosen = candidate; travel = candidateTravel; }
            }
            Vector2 peerHeading = conflict != null ? conflict.NavigationIntention(conflict.currentDirection) : Vector2.zero;
            bool headOn = Vector2.Dot(reference, peerHeading) < -.4f;
            if (!priority && trafficPassing && headOn &&
                (travel < step * .5f || Vector2.Dot(chosen, reference) < .1f))
            {
                trafficStall += dt;
                travel = 0f;
                if (trafficStall >= trafficYieldDuration)
                {
                    BeginRetreat();
                    chosen = ChooseRetreatHeading(ownRadius, ref step);
                    travel = EvaluateLocalTravel(chosen, step, ownRadius, out trafficRestriction, out trafficBlocker);
                }
            }
            else trafficStall = 0f;
            antMovementAdjusted = true;
        }
        if (!trafficRetreating && travel >= step * .9f) trafficStall = 0f;
        if (trafficRetreating && !retreatPocketSelected && travel < step * .9f &&
            trafficBlocker != null && Vector2.Dot(trafficBlocker.Position - Position, retreatDirection) > 0f)
            retreatSpaceRequest = trafficBlocker;
        bool blocked = travel <= .00001f || followScale < .01f &&
            (excavationTrafficBudget <= 0f || escape.sqrMagnitude <= .000001f);
        trafficMovementIntention = chosen;
        trafficStepLimited = travel < step - .00001f;
        bool separating = !blocked && emptyFrontSearch && escape.sqrMagnitude > .000001f;
        if (separating && !excavationSeparating) LogTraffic("Safe separation at excavation front");
        excavationSeparating = separating;
        if (blocked)
        {
            antMovementBlocked = trafficBlocker != null || trafficFollowingPeer != null;
            return;
        }
        Vector2 destination = Position + chosen * travel;
        TrackNavigationDiagnosticTravel(Position, destination);
        if (trafficRetreating) retreatDistance += travel;
        else if (!trafficPassing) RememberTrafficPosition(Position, ownRadius);
        movementBody.position = destination;
        previousFollowingMoved = trafficFollowingPeer != null && travel > requestedStep * .1f;
        trafficActual = executedMovement = chosen;
        if (!antMovementAdjusted) currentDirection = chosen;
    }

    void RememberTrafficPosition(Vector2 position, float radius)
    {
        if (breadcrumbCount > 0 && Vector2.Distance(position, trafficBreadcrumbs[breadcrumbHead]) < radius * .5f) return;
        breadcrumbHead = (breadcrumbHead + 1) % trafficBreadcrumbs.Length;
        trafficBreadcrumbs[breadcrumbHead] = position;
        breadcrumbCount = Mathf.Min(breadcrumbCount + 1, trafficBreadcrumbs.Length);
    }

    void BeginRetreat()
    {
        trafficRetreating = true;
        retreatRoot = this;
        retreatRootGeneration = retreatGeneration;
        retreatDirection = -trafficReference;
        excavationController?.RecordReturnTrafficEvent(true, trafficPeer, "Committed retreat");
        LogTraffic("Committed retreat");
    }

    bool RetreatEncounterValid()
    {
        if (retreatRoot == null || !retreatRoot.trafficRetreating ||
            retreatRoot.retreatGeneration != retreatRootGeneration) return false;
        AntMovement priority = RetreatPriority;
        if (priority == null || !priority.gameObject.activeInHierarchy || priority.TrafficStationary ||
            !priority.HasTrafficPriority(retreatRoot)) return false;
        return retreatRequester == null ? retreatDepth == 0 :
            retreatRequester.trafficRetreating && retreatRequester.retreatRoot == retreatRoot &&
            retreatRequester.retreatRootGeneration == retreatRootGeneration && retreatRequester.retreatDepth + 1 == retreatDepth;
    }

    bool CanAcceptRetreatRequest(AntMovement requester)
    {
        if (TrafficStationary || trafficRetreating || trafficRetryRemaining > 0f ||
            requester.retreatSpaceRequest != this || requester.retreatDepth >= MaxRetreatRequestDepth ||
            !requester.RetreatEncounterValid()) return false;
        AntMovement priority = requester.RetreatPriority;
        return priority.HasTrafficPriority(this);
    }

    Vector2 ChooseRetreatHeading(float ownRadius, ref float step)
    {
        float separation = ownRadius + trafficPeer.AntFootprintRadius() + Mathf.Max(.001f, antSeparationClearance);
        if (retreatPocketSelected)
        {
            Vector2 remaining = retreatPocket - Position;
            if (remaining.sqrMagnitude <= .000001f)
            {
                if (!trafficYielding) LogTraffic("Retreated into passing space");
                trafficYielding = true;
            }
            step = Mathf.Min(step, remaining.magnitude);
            return remaining.normalized;
        }

        Vector2 backwards = retreatDirection;
        while (breadcrumbCount > 0)
        {
            Vector2 delta = trafficBreadcrumbs[breadcrumbHead] - Position;
            if (delta.sqrMagnitude > .000004f)
            {
                backwards = delta.normalized;
                if (Vector2.Dot(backwards, retreatDirection) > -.1f) break;
            }
            breadcrumbHead = (breadcrumbHead + trafficBreadcrumbs.Length - 1) % trafficBreadcrumbs.Length;
            breadcrumbCount--;
            backwards = retreatDirection;
        }

        Vector2 side = new Vector2(-backwards.y, backwards.x);
        float offset = separation + .015f;
        for (int i = 0; i < 2; i++, side = -side)
        {
            if (SafeLocalTravel(side, offset, ownRadius) < offset) continue;
            Vector2 pocket = Position + side * offset;
            if (RetreatPocketReserved(pocket, ownRadius)) continue;
            float peerRadius = trafficPeer.AntFootprintRadius();
            if (!SolidEndpointClear(pocket, ownRadius) ||
                !SolidEndpointClear(Position, peerRadius) ||
                !SolidEndpointClear(Position + backwards * peerRadius, peerRadius)) continue;
            retreatPocket = pocket;
            retreatPocketSelected = true;
            retreatDirection = backwards;
            step = Mathf.Min(step, offset);
            return side;
        }

        // A newly spawned ant may have no usable history. Probe a small local
        // turn only when terrain blocks the reverse step. An ant blocker gets a request instead.
        if (breadcrumbCount == 0 &&
            EvaluateLocalTravel(backwards, step, ownRadius, out MovementRestriction cause, out _) < step * .5f &&
            cause == MovementRestriction.Terrain)
        {
            float best = 0f;
            Vector2 turn = backwards;
            for (int i = 0; i < 4; i++)
            {
                float angle = (i / 2 + 1) * (i % 2 == 0 ? 30f : -30f);
                Vector2 candidate = Quaternion.Euler(0f, 0f, angle) * backwards;
                float distance = SafeLocalTravel(candidate, step, ownRadius);
                if (distance <= best) continue;
                best = distance;
                turn = candidate;
            }
            backwards = turn;
        }
        retreatDirection = backwards;
        if (breadcrumbCount > 0) step = Mathf.Min(step, Vector2.Distance(Position, trafficBreadcrumbs[breadcrumbHead]));
        return backwards;
    }

    bool RetreatPocketReserved(Vector2 pocket, float ownRadius)
    {
        for (int i = 0; i < nearbyAntCount; i++)
        {
            AntMovement peer = nearbyAntOwners[i];
            if (!peer.retreatPocketSelected) continue;
            float spacing = ownRadius + nearbyAntRadii[i] + antSeparationClearance;
            if ((peer.retreatPocket - pocket).sqrMagnitude < spacing * spacing) return true;
        }
        return false;
    }

    void DrawTrafficDebug()
    {
        if (!showTrafficDirections) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(transform.position, transform.position + (Vector3)trafficIntention * .75f);
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(transform.position, transform.position + (Vector3)trafficMovementIntention * .7f);
        if (trafficRetreating)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawLine(transform.position, transform.position + (Vector3)retreatDirection * .8f);
        }
        Gizmos.color = Color.magenta;
        Gizmos.DrawLine(transform.position, transform.position + (Vector3)trafficActual * .6f);
    }
}
