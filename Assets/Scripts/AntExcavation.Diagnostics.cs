using UnityEngine;

public enum ExcavationRejectionReason
{
    None, NotSolidOrOutside, Protected, ExposedNeighborNotOpen, NonAdjacentFace,
    FaceSideClearanceFailed, CurrentFootprintBlocked, OtherAntBlocking,
    CurrentOverlapBufferFull, NearbyAntBufferFull, ApproachSweepBufferFull, ApproachSweepBlocked, WorkingPositionBlocked, WorkingOverlapBufferFull, InteractionBlocked, InteractionBufferFull, InteractionOutOfRange,
    CurrentCellNotExcavated, NoLocalSolidSoil, ReservedByAnotherAnt, ForwardOnly, ReservationFailed, PendingTrafficRetreat, ReservationLost
}

// Inspector diagnostics and navigation trigger counters.
public sealed partial class AntExcavation
{
    private Vector2Int lastReleasedTarget;
    private string lastTargetReleaseReason, eligibilityFailure = "None";
    private string LastTargetResult => lastTargetReleaseReason == null ? "None" : $"{lastReleasedTarget}: {lastTargetReleaseReason}";
    private string lastNavigationEvent = "None", lastWorkStageReason = "None";
    private int returnHomeEvents, explorationLimitEvents;
    public bool HasDiggingTarget => hasTarget;
    public string ExcavationDiagnosticStatus => $"digMode={digMode} activeTarget={hasTarget} action={DiggingStatus}\n{DirtCycleStatus}\n{ExcavationEffortStatus}\nLast work-stage transition: {lastWorkStageReason}\nFront search: {frontSearchResult}\nLast target result: {LastTargetResult}\nFootprints: {(movement != null ? movement.ExcavationColliderDiagnostic : "Movement unavailable")} cellSize={(terrain != null ? terrain.CellSize.ToString("F4") : "unavailable")}\nLast navigation trigger: {lastNavigationEvent}\nReturn-home triggers={returnHomeEvents} exploration-limit triggers={explorationLimitEvents}\n{(movement != null ? movement.ExcavationNavigationSnapshot : "Movement unavailable")}";
    internal void NavigationTriggered(string reason, bool returningHome)
    {
        if (returningHome) returnHomeEvents++; else explorationLimitEvents++;
        lastNavigationEvent = reason;
    }
}

