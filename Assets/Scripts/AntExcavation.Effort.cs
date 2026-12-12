using System.Collections.Generic;
using UnityEngine;

public sealed partial class AntExcavation
{
    [SerializeField, Tooltip("Tunnel only. Join the oldest active effort in this underground terrain regardless of trail visibility or congestion.")]
    private bool alwaysJoinExistingEffort = true;
    private bool awaitingTrail;
    public bool JoinedExistingEffort => effort != null && joinedEffort;

    private void CoordinateTunnel()
    {
        if (effort != null || !alwaysJoinExistingEffort) return;
        var active = terrain.ActiveExcavationEffort;
        if (active == null) return;
        ResetFrontSearch("Seeking local excavation trail");
        seekIndependentEffort = false;
        awaitingTrail = true;
        SetExcavationEffort(active, true, "Joined active effort in this underground world");
    }

    // The world provides membership only. Acquire a local marker before searching for soil.
    private bool WaitForLocalTrail(float deltaTime)
    {
        if (!awaitingTrail) return false;
        frontScanRemaining -= deltaTime;
        if (frontScanRemaining <= 0f)
        {
            if (TrySenseLocalMarker(effort, out var marker))
            {
                localFrontier = marker.Position;
                awaitingTrail = false;
                return false;
            }
            frontScanRemaining = workingSpaceReevaluationInterval;
        }
        movement.StepExcavationSearchTraffic(movement.ExcavationCurrentHeading, deltaTime, 0f, false);
        return true;
    }

    [SerializeField, Min(0f), Tooltip("Local sensing radius for active directional excavation markers in Dig Mode.")]
    private float excavationTrailSensingRange = 2f;
    [SerializeField, Min(.5f), Tooltip("Seconds without a reachable target or approach progress before a joining ant can seek an independent effort.")]
    private float excavationEffortPatience = 8f;

    private readonly List<UndergroundTerrain.ExcavationMarker> sensedMarkers =
        new List<UndergroundTerrain.ExcavationMarker>();
    private ExcavationEffort effort;
    public System.Guid? ExcavationEffortId => effort?.Id;
    public Vector2 ExcavationEffortOrigin => effort?.Origin ?? Vector2.zero;
    public Vector2 ExcavationEffortDirection => effort?.Direction ?? Vector2.zero;
    public Vector2 ExcavationEffortFrontier => effort?.Frontier ?? Vector2.zero;
    public int ExcavationEffortParticipants => effort?.Participants ?? 0;
    private Vector2 localFrontier, trailGoal;
    private bool joinedEffort, followingExcavationTrail, seekIndependentEffort;
    private float unableToParticipateSince = -1f, bestTrailDistance;
    private string effortResult = "Not started", selectionReason = "None";

    private bool TrySenseLocalMarker(ExcavationEffort requiredEffort, out UndergroundTerrain.ExcavationMarker choice)
    {
        terrain.SenseExcavationMarkers(movement.ExcavationPosition, excavationTrailSensingRange, sensedMarkers);

        float nearest = float.PositiveInfinity;
        choice = default;
        foreach (var marker in sensedMarkers)
        {
            if (requiredEffort != null && marker.Effort != requiredEffort) continue;
            float distance = (marker.Position - movement.ExcavationPosition).sqrMagnitude;
            if (distance >= nearest || !movement.ExcavationNavigationSegmentClear(movement.ExcavationPosition, marker.Position))
                continue;
            nearest = distance;
            choice = marker;
        }

        return choice.Effort != null;
    }

    private void SenseExcavationEffort()
    {
        if (effort != null || !TrySenseLocalMarker(null, out var choice)) return;
        localFrontier = choice.Position;
        SetExcavationEffort(choice.Effort, true, "Joined a locally reachable active trail");
    }

    private void SetExcavationEffort(ExcavationEffort selected, bool joined, string reason)
    {
        effort = selected;
        effort.Join();
        joinedEffort = joined;
        unableToParticipateSince = -1f;
        effortResult = reason;
    }

    private void EndExcavationEffort(string reason)
    {
        awaitingTrail = false;
        ResetFrontSearch("None");
        followingExcavationTrail = false;
        if (effort == null) return;
        var previous = effort;
        previous.Leave();
        effort = null;
        unableToParticipateSince = -1f;
        effortResult = reason;
    }

    private void AdvanceExcavationEffort(Vector2Int cell, Vector2 workingPosition)
    {
        if (effort == null) return;
        Vector2 center = terrain.CellToWorldCenter(cell);
        effort.Advance(center);
        terrain.MarkExcavation(effort, workingPosition);
        terrain.MarkExcavation(effort, center);
        float progress = Mathf.Max(0f, effort.Progress(localFrontier) - effort.Progress(center));
        localFrontier = center + effort.Direction * progress;
    }

    private bool TryFollowLocalExcavationTrail()
    {
        terrain.SenseExcavationMarkers(movement.ExcavationPosition, excavationTrailSensingRange, sensedMarkers);
        Vector2 position = movement.ExcavationPosition;
        float minimumStep = Mathf.Max(terrain.CellSize, movement.ExcavationRadius);
        float progress = effort.Progress(position) + minimumStep;
        Vector2 goal = position;
        foreach (var marker in sensedMarkers)
        {
            if (marker.Effort != effort || effort.Progress(marker.Position) <= progress ||
                !movement.ExcavationNavigationSegmentClear(position, marker.Position) ||
                !movement.ExcavationStanceReachable(marker.Position)) continue;
            progress = effort.Progress(marker.Position);
            goal = marker.Position;
        }

        if (goal == position)
        {
            followingExcavationTrail = false;
            return false;
        }

        float distance = Vector2.Distance(position, goal);
        if (!followingExcavationTrail || goal != trailGoal || distance < bestTrailDistance - .01f)
        {
            if (followingExcavationTrail && (goal == trailGoal || effort.Progress(goal) > effort.Progress(trailGoal)))
                unableToParticipateSince = Time.time;
            trailGoal = goal;
            bestTrailDistance = distance;
        }
        followingExcavationTrail = true;
        if (progress > effort.Progress(localFrontier)) localFrontier = goal;


        return true;
    }

    private void ObserveEffortSelectionFailure(string reason)
    {
        if (alwaysJoinExistingEffort || effort == null || !joinedEffort) return;
        if (unableToParticipateSince < 0f) unableToParticipateSince = Time.time;
        if (Time.time - unableToParticipateSince < excavationEffortPatience) return;
        EndExcavationEffort("Participation patience expired: " + reason);
        // Give the next valid reservation a chance to establish an independent effort.
        seekIndependentEffort = true;
    }

    private string ExcavationEffortStatus
    {
        get
        {
            float progress = 0f;
            if (targetTerrain != null && targetTerrain.Data.TryGetCell(target.x, target.y, out var soil))
                progress = soil.ExcavationProgress / soil.RequiredExcavationWork;
            return $"effort={effort?.Id.ToString() ?? "None"} origin={effort?.Origin:F3} direction={effort?.Direction:F3} " +
                $"frontier={effort?.Frontier:F3} localFrontier={localFrontier:F3} membership={(effort == null ? "None" : joinedEffort ? "Joined" : "Created")} " +
                $"participants={effort?.Participants ?? 0} selectedCell={(hasTarget ? target.ToString() : "None")} " +
                $"progress={progress:P0} duration={excavationDuration:F2}s selection={selectionReason} effortReason={effortResult}";
        }
    }
}



