using UnityEngine;

public enum ExcavationRejectionReason
{
    None, NotSolidOrOutside, Protected, ExposedNeighborNotOpen, NonAdjacentFace,
    FaceSideClearanceFailed, CurrentFootprintBlocked, OtherAntBlocking,
    CurrentOverlapBufferFull, NearbyAntBufferFull, ApproachSweepBufferFull, ApproachSweepBlocked, WorkingPositionBlocked, WorkingOverlapBufferFull, InteractionBlocked, InteractionBufferFull, InteractionOutOfRange
}

// Temporary event diagnostics. No navigation decisions or target policy live here.
public sealed partial class AntExcavation
{
    private string lastTargetResult = "None", eligibilityFailure = "None";
    private string lastAction = "", lastNavigationEvent = "None";
    private int lastController = -1, returnHomeEvents, explorationLimitEvents;
    private float lastReportTime = -100f;
    public bool HasDiggingTarget => hasTarget;
    public string ExcavationDiagnosticStatus => $"digMode={digMode} activeTarget={hasTarget} action={DiggingStatus}\n{DirtCycleStatus}\n{ExcavationEffortStatus}\nFront search: {frontSearchResult}\nLast target result: {lastTargetResult}\nFootprints: {(movement != null ? movement.ExcavationColliderDiagnostic : "Movement unavailable")} cellSize={(terrain != null ? terrain.CellSize.ToString("F4") : "unavailable")}\nLast navigation trigger: {lastNavigationEvent}\nReturn-home triggers={returnHomeEvents} exploration-limit triggers={explorationLimitEvents}\n{(movement != null ? movement.ExcavationNavigationSnapshot : "Movement unavailable")}";
    private void Report(string message)
    {
        if (logExcavationEvents) Debug.Log($"[DigDiagnostic ant={GetEntityId()} time={Time.time:F2}] {message} | {ExcavationDiagnosticStatus}", this);
    }
    private void ActionChanged(string action)
    {
        if (lastAction == action) return;
        lastAction = action; Report(action);
    }
    internal void ObserveNavigation()
    {
        if (!logExcavationEvents || movement == null) return;
        int controller = movement.ExcavationControllerKey;
        if (controller != lastController) { lastController = controller; Report("Movement/navigation controller changed"); }
    }
    internal void NavigationTriggered(string reason, bool returningHome)
    {
        if (!logExcavationEvents) return;
        if (returningHome) returnHomeEvents++; else explorationLimitEvents++;
        bool changed = lastNavigationEvent != reason;
        lastNavigationEvent = reason;
        if (changed || Time.time - lastReportTime >= 5f) { lastReportTime = Time.time; Report("Navigation logic triggered: " + reason); }
    }
}

