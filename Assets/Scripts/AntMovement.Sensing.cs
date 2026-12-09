using UnityEngine;

public partial class AntMovement
{
    [Header("Active Sensory Sniffing")]
    [SerializeField, Min(.1f)] private float activeSensorySniffRadius = 4f;
    [SerializeField, Min(.1f)] private float activeSniffInterval = 3f;
    [SerializeField, Min(.0001f)] private float activeSniffThreshold = .02f;
    [SerializeField, Min(.1f)] private float sensoryInvestigationTimeout = 6f;
    [SerializeField] private bool showActiveSniffRadius;
    [SerializeField] private bool logSensoryEvents;
    private readonly ActiveSniffSensor activeSniffSensor = new ActiveSniffSensor();
    private enum SensoryChannel { Food, Nest, Trail }
    private SensoryChannel investigationChannel;
    private bool investigationActive;
    private FoodScent investigationFoodScent;
    private Vector2 investigationDirection, failedInvestigationPosition, failedInvestigationDirection;
    private float activeSniffTimer, investigationElapsed, investigationTravel, failedInvestigationUntil;
    public string ActiveSensingStatus => $"Active investigation: {investigationActive}\nChannel: {investigationChannel}    Distance: {investigationTravel:F1}";

    bool IsHomeSeeking => currentState == AntState.ReturningToNest || currentState == AntState.FollowingNestScent || currentState == AntState.ShouldBeHome || currentState == AntState.FollowingFoodTrail && trailReturningHome;
    bool IsFoodSearching => carriedFoodAmount <= 0f && (currentState == AntState.Exploring ||
        currentState == AntState.SearchingForUnexplored || currentState == AntState.PersistentSearch ||
        currentState == AntState.ReturningToFood || currentState == AntState.FollowingScent);

    void UpdateActiveSniff()
    {
        activeSniffTimer -= Time.deltaTime;
        if (visualTargetKind != VisualTargetKind.None)
        { if (investigationActive) StopScentInvestigation(false); return; }
        if (investigationActive) return;
        // Existing stationary exploration sniff completes on its own timer.
        if (currentState != AntState.SearchingForUnexplored) TryStartActiveSniff();
    }

    void TryStartActiveSniff()
    {
        if (isFollowingBorder || currentState == AntState.FollowingFoodTrail || activeSniffTimer > 0f || investigationActive || visualTargetKind != VisualTargetKind.None ||
            (!IsHomeSeeking && !IsFoodSearching)) return;
        activeSniffTimer = Mathf.Max(.1f, activeSniffInterval);
        bool home = IsHomeSeeking;
        if (home ? GetNestScentStrength() > 0f : ActiveSniffSensor.FoodStrengthAt(Position, movementBody) > 0f) return;
        activeSniffSensor.Prepare(Position, activeSensorySniffRadius, ObstacleFilter(), movementBody);
        Vector2 direction;
        float strength;
        SensoryChannel channel = home ? SensoryChannel.Nest : SensoryChannel.Food;
        bool found = activeSniffSensor.Sample(channel == SensoryChannel.Nest ? 1 : 0,
            nestScent, pheromoneGrid, activeSniffThreshold, out strength, out direction);
        if (!found && !home && currentState != AntState.FollowingScent && currentState != AntState.ReturningToFood && pheromoneGrid != null)
        {
            channel = SensoryChannel.Trail;
            found = activeSniffSensor.Sample(2, null, pheromoneGrid,
                Mathf.Max(activeSniffThreshold, foodTrailDetectionThreshold), out strength, out direction);
        }
        if (!found || direction.sqrMagnitude < .001f) return;
        if (Time.time < failedInvestigationUntil && Vector2.Distance(Position, failedInvestigationPosition) < activeSensorySniffRadius * .5f &&
            Vector2.Dot(direction, failedInvestigationDirection) > .8f) return;
        investigationActive = true;
        investigationChannel = channel;
        investigationFoodScent = channel == SensoryChannel.Food ? activeSniffSensor.DetectedFoodScent : null;
        investigationDirection = direction;
        investigationElapsed = investigationTravel = 0f;
        if (logSensoryEvents) Debug.Log($"[Sniff ant={GetEntityId()}] investigating {channel}, sampled strength={strength:F3}", this);
    }

    void StopScentInvestigation(bool failed)
    {
        if (!investigationActive) return;
        investigationActive = false;
        activeSniffTimer = Mathf.Max(.1f, activeSniffInterval);
        if (failed)
        {
            failedInvestigationPosition = Position;
            failedInvestigationDirection = investigationDirection;
            failedInvestigationUntil = Time.time + activeSniffInterval * 2f;
        }
        if (logSensoryEvents) Debug.Log($"[Sniff ant={GetEntityId()}] investigation {(failed ? "expired" : "completed")}", this);
    }

    void CommitFoodInvestigationToBorder()
    {
        if (!investigationActive || investigationChannel != SensoryChannel.Food || investigationFoodScent == null || !IsFoodSearching) return;
        // Keep the locally sensed source and intention, not a precise destination.
        // Perimeter navigation now owns movement; its recovery samples must keep running.
        trackedFoodScent = investigationFoodScent;
        currentState = AntState.FollowingScent;
        generalDirection = transform.InverseTransformDirection(investigationDirection);
        lastScentStrength = trackedFoodScent.GetScentStrength(Position);
        scentCheckTimer = 0f;
        StopScentInvestigation(false);
    }

    bool TryInvestigateScent()
    {
        if (!investigationActive) return false;
        bool home = IsHomeSeeking;
        if ((investigationChannel == SensoryChannel.Nest) != home || (!home && !IsFoodSearching))
        { StopScentInvestigation(false); return false; }
        if (home && GetNestScentStrength() > 0f)
        {
            StopScentInvestigation(false);
            nestScentCheckTimer = 0f;
            CheckForNestScent();
            return false;
        }
        if (!home && ActiveSniffSensor.FoodStrengthAt(Position, movementBody) > 0f)
        {
            StopScentInvestigation(false);
            CheckForFoodScent();
            if (currentState == AntState.FollowingScent) generalDirection = transform.InverseTransformDirection(currentDirection);
            return false;
        }
        if (investigationChannel == SensoryChannel.Trail && pheromoneGrid != null &&
            pheromoneGrid.TrySenseFoodTrail(Position, foodTrailDetectionRadius, foodTrailDetectionThreshold,
                out strongestDetectedFoodTrail, out detectedFoodTrailDirection))
        {
            StopScentInvestigation(false);
            foodTrailNearby = true;
            TryBeginFoodTrailFollowing();
            return false;
        }
        investigationElapsed += Time.deltaTime;
        if (investigationElapsed >= Mathf.Max(.1f, sensoryInvestigationTimeout) || investigationTravel >= activeSensorySniffRadius * 1.5f)
        {
            StopScentInvestigation(true);
            if (!home && (currentState == AntState.Exploring || currentState == AntState.PersistentSearch)) SearchFailed();
            return false;
        }
        Vector2 before = Position;
        SteerTowards(investigationDirection);
        MoveWithObstacles(currentDirection);
        investigationTravel += Vector2.Distance(before, Position);
        return true;
    }
}

/// <summary>Bounded local scalar samples; never returns a source coordinate.</summary>
public sealed class ActiveSniffSensor
{
    private readonly Vector2[] points = new Vector2[49];
    private readonly bool[] clear = new bool[49];
    private Rigidbody2D observerBody;
    private readonly RaycastHit2D[] hits = new RaycastHit2D[32];
    public void Prepare(Vector2 origin, float radius, ContactFilter2D filter, Rigidbody2D observer)
    {
        observerBody = observer;
        points[0] = origin; clear[0] = true; filter.useTriggers = false;
        for (int i = 1; i < points.Length; i++)
        {
            int ring = (i - 1) / 16 + 1;
            float angle = (i - 1) % 16 * Mathf.PI / 8f;
            points[i] = origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Mathf.Max(0f, radius) * ring / 3f;
            int count = WorldContext.Physics(observerBody).Linecast(origin, points[i], filter, hits);
            clear[i] = count < hits.Length;
            for (int j = 0; j < count; j++)
                if (hits[j].collider != null && hits[j].collider.attachedRigidbody != observer &&
                    hits[j].collider.GetComponentInParent<AntMovement>() == null) clear[i] = false;
        }
    }
    public FoodScent DetectedFoodScent { get; private set; }
    public static float FoodStrengthAt(Vector2 point, Rigidbody2D observer = null) => FoodStrengthAt(point, observer, out _);
    private static float FoodStrengthAt(Vector2 point, Rigidbody2D observer, out FoodScent strongest)
    {
        strongest = null;
        float best = 0f;
        var sources = FoodScent.ActiveSources;
        for (int i = 0; i < sources.Count; i++)
        {
            if (!WorldContext.Same(observer, sources[i])) continue;
            float value = sources[i].GetScentStrength(point);
            if (value > best) { best = value; strongest = sources[i]; }
        }
        return best;
    }
    public bool Sample(int channel, NestScent nest, PheromoneGrid grid, float threshold, out float strength, out Vector2 direction)
    {
        strength = 0f; direction = Vector2.zero; DetectedFoodScent = null;
        for (int i = 1; i < points.Length; i++)
        {
            if (!clear[i]) continue;
            FoodScent source = null;
            float value = channel == 0 ? FoodStrengthAt(points[i], observerBody, out source) : channel == 1
                ? WorldContext.Same(observerBody, nest) ? nest.GetScentStrength(points[i]) : 0f
                : WorldContext.Same(observerBody, grid) ? grid.GetFoodTrailStrength(points[i]) : 0f;
            if (value < Mathf.Max(.000001f, threshold) || value <= strength) continue;
            strength = value; direction = (points[i] - points[0]).normalized; DetectedFoodScent = source;
        }
        return strength > 0f;
    }
}
