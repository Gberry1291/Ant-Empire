using UnityEngine;

public partial class AntMovement
{
    [Header("Local Traffic")]
    [SerializeField, Min(.1f)] private float passingCommitmentDuration = 2f;
    [SerializeField, Min(.01f)] private float sameDirectionFollowingDistance = .35f;
    [SerializeField, Min(.01f)] private float preferredTrafficLaneOffset = .2f;
    [SerializeField, Min(.001f)] private float outerObstacleLaneMargin = .04f;
    [SerializeField, Min(.02f)] private float trafficYieldDuration = .25f;
    [SerializeField] private bool logTrafficEvents;
    [SerializeField] private bool showTrafficDirections;
    private bool trafficPassing, trafficYielding;
    private AntMovement trafficPeer;
    private Vector2 trafficReference, trafficStart, trafficIntention, trafficActual;
    private float trafficElapsed, trafficYieldRemaining, trafficRetryRemaining;
    private AntState trafficTask;
    private VisualTargetKind trafficVisualTask;
    private int trafficReportedLane;
    public string TrafficStatus => $"Traffic: {(trafficYielding ? "Yielding" : trafficPassing ? "Passing right" : "Normal")}\nIntention: {trafficIntention.ToString("F2")}    Executed: {trafficActual.ToString("F2")}\nManeuver: {trafficElapsed:F1}s    Border lane: {(isFollowingBorder ? borderSide < 0 ? "Inner (wall right)" : "Outer (wall left)" : "None")}";

    void LogTraffic(string message)
    { if (logTrafficEvents) Debug.Log($"[Traffic ant={GetEntityId()}] {message}", this); }

    void ClearTrafficManeuver(string reason)
    {
        if (trafficPassing || trafficYielding) LogTraffic(reason + " - resuming navigation");
        trafficPassing = trafficYielding = false;
        trafficPeer = null;
        trafficElapsed = trafficYieldRemaining = trafficRetryRemaining = 0f;
    }

    void ValidateTrafficTask()
    {
        if (trafficTask != currentState || trafficVisualTask != visualTargetKind ||
            currentState == AntState.Collecting || currentState == AntState.Resting || currentState == AntState.AtNest)
        {
            ClearTrafficManeuver("Task changed or arrived");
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
            if (visualNavigationActive && VisualTargetValid) goal = visibleTargetPoint - Position;
            else if (investigationActive) goal = investigationDirection;
            else if (currentState == AntState.FollowingFoodTrail) goal = trailHeading;
            else if (currentState == AntState.ReturningToNest) goal = homeVector;
            else if (currentState == AntState.ReturningToFood) goal = rememberedFoodDestination + homeVector;
            else if (currentState == AntState.FollowingScent || currentState == AntState.FollowingNestScent)
                goal = transform.TransformDirection(generalDirection);
        }
        return goal.sqrMagnitude > .001f ? goal.normalized : fallback.normalized;
    }

    bool TrafficStationary => speed <= 0f || !investigationActive && !visualNavigationActive && (currentState == AntState.Collecting || currentState == AntState.AtNest ||
        currentState == AntState.Resting || currentState == AntState.SearchingForUnexplored || currentState == AntState.ShouldBeHome);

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

    void CommitAntAwareMovement(Vector2 heading, float step)
    {
        ValidateTrafficTask();
        antMovementAdjusted = antMovementBlocked = false;
        trafficActual = Vector2.zero;
        trafficIntention = NavigationIntention(heading);
        float dt = Mathf.Max(.0001f, Time.deltaTime);
        float ownRadius = AntFootprintRadius();
        trafficRetryRemaining = Mathf.Max(0f, trafficRetryRemaining - dt);
        if (!GatherNearbyAnts(step, ownRadius))
        { antMovementAdjusted = antMovementBlocked = true; return; }

        int encounter = -1;
        float closest = float.PositiveInfinity, followScale = 1f;
        Vector2 escape = Vector2.zero;
        bool peerPresent = false;
        for (int i = 0; i < nearbyAntCount; i++)
        {
            AntMovement peer = nearbyAntOwners[i];
            Vector2 delta = nearbyAntPositions[i] - Position;
            float distance = delta.magnitude;
            float combined = ownRadius + nearbyAntRadii[i] + antSeparationClearance;
            if (peer == trafficPeer && distance < combined + Mathf.Max(antDetectionRadius, sameDirectionFollowingDistance))
                peerPresent = Vector2.Dot(delta, trafficReference) > -combined;
            if (distance < combined - .0001f)
            {
                Vector2 away = distance > .0001f ? -delta / distance : CoincidentAntSeparation(peer);
                escape += away * (combined - distance + .05f);
            }
            float ahead = Vector2.Dot(delta, trafficIntention);
            float across = Mathf.Abs(Vector2.Dot(delta, new Vector2(trafficIntention.y, -trafficIntention.x)));
            if (ahead < 0f || ahead > combined + Mathf.Max(antDetectionRadius, step * 2f) || across > combined + .04f) continue;
            Vector2 peerIntention = peer.trafficIntention.sqrMagnitude > .001f
                ? peer.trafficIntention : peer.NavigationIntention(peer.currentDirection);
            bool sameDirection = !peer.TrafficStationary && Vector2.Dot(trafficIntention, peerIntention) > .7f;
            if (sameDirection)
            {
                float gap = Mathf.Max(0f, ahead - combined);
                float spacing = Mathf.Max(.01f, sameDirectionFollowingDistance);
                // Follow without lateral pressure. Physical safety still clamps
                // the complete segment even when the leader stops this tick.
                followScale = Mathf.Min(followScale, Mathf.Clamp01(gap / spacing));
                continue;
            }
            if (distance < closest) { closest = distance; encounter = i; }
        }
        if (trafficPassing)
        {
            trafficElapsed += dt;
            if (!peerPresent || trafficPeer == null || Vector2.Dot(trafficIntention, trafficReference) < .25f)
                ClearTrafficManeuver("Passing completed or route changed");
            else if (trafficElapsed >= Mathf.Max(.1f, passingCommitmentDuration) ||
                Vector2.Distance(Position, trafficStart) > Mathf.Max(antDetectionRadius * 3f, ownRadius * 8f))
            {
                ClearTrafficManeuver("Passing timed out");
                trafficRetryRemaining = Mathf.Max(.02f, trafficYieldDuration);
            }
        }
        if (!trafficPassing && encounter >= 0 && trafficRetryRemaining <= 0f)
        {
            trafficPassing = true;
            trafficPeer = nearbyAntOwners[encounter];
            trafficReference = trafficIntention;
            trafficStart = Position;
            trafficElapsed = 0f;
            LogTraffic("Passing started (keep right)");
        }

        if (trafficYielding && trafficYieldRemaining > 0f && peerPresent && escape.sqrMagnitude < .000001f)
        {
            trafficYieldRemaining = Mathf.Max(0f, trafficYieldRemaining - dt);
            antMovementAdjusted = antMovementBlocked = true;
            return;
        }
        Vector2 chosen = heading.normalized;
        float requestedStep = step;
        step *= followScale;
        if (trafficPassing)
        {
            Vector2 right = new Vector2(trafficReference.y, -trafficReference.x);
            float separation = ownRadius + trafficPeer.AntFootprintRadius() + antSeparationClearance;
            float lateral = Vector2.Dot(Position - trafficPeer.Position, right);
            float laneTarget = Mathf.Max(preferredTrafficLaneOffset, separation * .6f);
            float pressure = Mathf.Clamp01((laneTarget - lateral) / Mathf.Max(.01f, laneTarget));
            Vector2 target = (trafficReference + right * pressure * Mathf.Max(0f, antAvoidanceStrength)).normalized;
            chosen = Vector3.RotateTowards(currentDirection, target, explorationTurnSpeed * Mathf.Deg2Rad * dt, 0f);
            chosen.Normalize();
            antMovementAdjusted = true;
        }
        if (escape.sqrMagnitude > .000001f)
        {
            // Never rotate the original navigation intention to escape an overlap.
            // The sweep only permits outward/tangential displacement until separated.
            chosen = escape.normalized;
            step = Mathf.Min(requestedStep, Mathf.Max(.01f, escape.magnitude));
            antMovementAdjusted = true;
        }
        if (followScale < .999f) antMovementAdjusted = true;
        float travel = SafeLocalTravel(chosen, step, ownRadius);
        if (travel < step * .9f && nearbyAntCount > 0)
        {
            Vector2 reference = trafficPassing ? trafficReference : trafficIntention;
            AntMovement conflict = trafficPeer != null ? trafficPeer : encounter >= 0 ? nearbyAntOwners[encounter] : null;
            bool priority = conflict == null || GetEntityId().GetHashCode() < conflict.GetEntityId().GetHashCode();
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
            // In a one-ant-wide corridor the lower-priority ant can back out
            // without reversing its navigation goal or forcing its peer into a wall.
            if (!priority && trafficPassing && (travel < step * .5f || Vector2.Dot(chosen, reference) < .1f))
            {
                float retreat = SafeLocalTravel(-reference, step, ownRadius);
                if (retreat > travel || retreat >= step * .9f) { chosen = -reference; travel = retreat; }
            }
            antMovementAdjusted = true;
        }
        bool blocked = travel <= .00001f || followScale < .01f;
        if (blocked)
        {
            if (!trafficYielding) { trafficYielding = true; trafficYieldRemaining = trafficYieldDuration; LogTraffic("Yielding"); }
            trafficYieldRemaining = Mathf.Max(0f, trafficYieldRemaining - dt);
            antMovementBlocked = nearbyAntCount > 0;
            return;
        }
        if (trafficYielding) { trafficYielding = false; LogTraffic("Resuming movement"); }
        travel = SafeLocalTravel(chosen, travel, ownRadius);
        if (travel <= .00001f) { antMovementBlocked = nearbyAntCount > 0; return; }
        Vector2 destination = Position + chosen * travel;
        TrackNavigationDiagnosticTravel(Position, destination);
        movementBody.position = destination;
        trafficActual = executedMovement = currentDirection = chosen;
    }

    void DrawTrafficDebug()
    {
        if (!showTrafficDirections) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(transform.position, (Vector2)transform.position + trafficIntention * .75f);
        Gizmos.color = Color.magenta;
        Gizmos.DrawLine(transform.position, (Vector2)transform.position + trafficActual * .6f);
    }
}
