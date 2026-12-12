using UnityEngine;

/// <summary>Manually selected digging behavior over reusable cell-owned excavation mechanics.</summary>
[RequireComponent(typeof(AntMovement)), DisallowMultipleComponent]
public sealed partial class AntExcavation : MonoBehaviour
{
    [SerializeField, Tooltip("Underground only. Remains enabled between tiles until explicitly switched off.")]
    private bool digMode;
    [SerializeField, Min(.05f), Tooltip("Aligned work time for one fresh cell. Interrupted cell progress is retained.")]
    private float excavationDuration = 3f;
    [SerializeField, Min(.01f)] private float diggingInteractionDistance = .2f;
    [SerializeField, Min(0f), Tooltip("Extra radius around actual collider geometry for excavation validation only; navigation keeps its existing footprint.")]
    private float excavationSafetyMargin = .005f;
    internal float ExcavationSafetyMargin => float.IsNaN(excavationSafetyMargin) || float.IsInfinity(excavationSafetyMargin) ? .005f : Mathf.Max(0f, excavationSafetyMargin);
    private void OnValidate()
    {
        excavationSafetyMargin = ExcavationSafetyMargin;
        if (!(workingSpaceSensingDistance >= .05f) || float.IsInfinity(workingSpaceSensingDistance)) workingSpaceSensingDistance = .2f;
        if (!(workingSpaceReevaluationInterval >= .02f) || float.IsInfinity(workingSpaceReevaluationInterval)) workingSpaceReevaluationInterval = .12f;
        if (!(excavationTrailSensingRange >= 0f) || float.IsInfinity(excavationTrailSensingRange)) excavationTrailSensingRange = 2f;
        if (!(excavationEffortPatience >= .5f) || float.IsInfinity(excavationEffortPatience)) excavationEffortPatience = 8f;
        if (!(excavationDuration >= .05f) || float.IsInfinity(excavationDuration)) excavationDuration=3f;
        if (!(lateralFrontSearchDistance >= .25f) || float.IsInfinity(lateralFrontSearchDistance)) lateralFrontSearchDistance = 1.25f;
    }

    private AntMovement movement;
    private UndergroundTerrain terrain, targetTerrain;
    private Vector2Int target, exposedCell;
    private bool modeActive, hasTarget, digging;
    private readonly SoilCellCoordinate[] neighbors = new SoilCellCoordinate[4];

    public bool DigMode
    {
        get => digMode;
        set { digMode = value; if (!value) LeaveMode("Dig Mode disabled"); }
    }
    internal bool ControlsMovement => modeActive;
    public bool IsDigging => digging;
    public Vector2Int TargetCell => target;
    public UndergroundTerrain TargetTerrain => targetTerrain;
    public string DiggingStatus => chamber ? ChamberPhase : entranceBlinkActive ? "Entrance blink (depositing dirt)" : carryingDirt ? workStage == ExcavationWorkStage.DepositingDirt ? "Depositing dirt at entrance" : "Carrying dirt to entrance" : workStage == ExcavationWorkStage.ReturningToDigSite ? "Returning to remembered excavation area" : digging ? (workStage == ExcavationWorkStage.Excavating ? "Digging " + target : "Aligning toward soil") : hasTarget ? "Aligning toward soil" : modeActive ? frontSearchResult : "Dig Mode inactive";

    private void OnEnable()
    {
        movement = GetComponent<AntMovement>();
        movement.RegisterExcavation(this);
    }
    private void OnDisable()
    {
        LeaveMode("Action disabled");
        if (movement != null) movement.UnregisterExcavation(this);
    }
    private void OnTransformParentChanged()
    {
        LeaveMode("World membership changed");
        terrain = null;
        ResetFrontSearch("None");
    }
    private bool Eligible()
    {
        if (!digMode) { eligibilityFailure = "Dig Mode disabled"; return false; }
        if (movement == null) { eligibilityFailure = "Movement unavailable"; return false; }
        if (!movement.CanEnterDigMode) { eligibilityFailure = "Incompatible behavior, food load, visual target or active scent investigation"; return false; }
        var world = GetComponentInParent<WorldLayer>();
        if (world == null || world.LevelId >= 0 || !world.HasIndependentPhysics) { eligibilityFailure = "Not in an isolated underground world"; return false; }
        if (terrain == null || terrain.Layer != world) terrain = WorldContext.Find<UndergroundTerrain>(this);
        bool valid = terrain != null && terrain.isActiveAndEnabled && terrain.Data != null && WorldContext.Same(this, terrain);
        eligibilityFailure = valid ? "None" : "Terrain missing, inactive, uninitialized or in another world";
        return valid;
    }
    public bool TryHandleFixedStep(float deltaTime)
    {
        if (!isActiveAndEnabled || !(deltaTime > 0f)) return false;
        if (!logExcavationStalls && stall != null) stall = null;
        if (!Eligible()) { LeaveMode(eligibilityFailure); return false; }
        if (effort != null && effort.Terrain != terrain) EndExcavationEffort("Excavation terrain changed");

        if (!modeActive)
        {
            modeActive = true;
            movement.BeginExcavationAction();
            SelectExcavationBehavior();
        }
        if (!chamber) CoordinateTunnel();
        else if (ChamberFinished(deltaTime)) return true;
        bool observeReturn = logExcavationStalls && workStage == ExcavationWorkStage.ReturningToDigSite;
        if (observeReturn) BeginReturnStallStep(deltaTime);
        if (HandleDirtCycle(deltaTime))
        {
            if (observeReturn) ObserveReturnStallStep();
            else EndStallObservation();
            return true;
        }
        if (WaitForLocalTrail(deltaTime)) return true;
        if (logExcavationStalls) BeginStallStep(deltaTime);
        if (hasTarget && (targetTerrain != terrain || targetTerrain.Data.ReservationOwner(target.x,target.y) != this))
            ClearTarget(targetTerrain != terrain ? "Terrain/world changed" : "Reservation lost");

        Vector2 position = movement.ExcavationPosition;
        Vector2 face = default;
        if (hasTarget && (!CheckCurrentWorkingStance(position) ||
            !TryExposedFace(target, exposedCell, position, out face)))
            ClearTarget("Committed face no longer accessible from the current position");

        // A committed face can become invalid after this tick's demand check.
        if (chamber && !hasTarget && ((demandSatisfied && ChamberFinished(deltaTime)) || RetryExploration(deltaTime)))
            return true;
        if (!hasTarget && !StepFrontSearch(deltaTime, out face))
        {
            if (logExcavationStalls) ObserveStallStep(false);
            return true;
        }

        digging = true;
        bool facing = movement.FaceExcavation((face - position).normalized);
        workStage = facing ? ExcavationWorkStage.Excavating : ExcavationWorkStage.ApproachingSoil;
        if (logExcavationStalls)
        {
            RecordStallFace(target, exposedCell, position, face);
            ObserveStallStep(facing);
        }
        if (facing)
        {
            UndergroundTerrain owner = targetTerrain;
            Vector2Int cell = target;
            if (owner.Data.ReservationOwner(cell.x, cell.y) == this &&
                owner.Data.TryGetCell(cell.x, cell.y, out var soil))
                owner.AddExcavationWork(cell, soil.RequiredExcavationWork * deltaTime / Mathf.Max(.05f, excavationDuration), this);
            if (!owner.IsSolid(cell)) CompletedOwnExcavation(owner, cell, position);
        }
        return true;
    }

    private void TargetChanged(int x, int y)
    {
        if (hasTarget && target.x == x && target.y == y && !targetTerrain.IsSolid(target)) { ClearTarget("Target excavated"); }
    }
    private void ClearTarget(string reason)
    {
        if (logExcavationStalls && hasTarget) RecordStallRelease(reason);
        if (targetTerrain != null && targetTerrain.Data != null)
        { targetTerrain.Data.CellChanged -= TargetChanged; targetTerrain.Data.ReleaseReservation(target.x,target.y,this); }
        bool hadTarget = hasTarget;
        if (hadTarget)
        {
            lastReleasedTarget = target;
            lastTargetReleaseReason = reason;
        }
        hasTarget = digging = false;
        if(hadTarget&&!carryingDirt)workStage=ExcavationWorkStage.SeekingSoil;
        targetTerrain = null;
    }
    private void LeaveMode(string reason)
    {
        EndExcavationEffort(reason);
        seekIndependentEffort = false;
        ClearTarget(reason);
        if (modeActive && movement != null) movement.EndExcavationAction();
        modeActive = false;

        SuspendDirtNavigation();
        if (chamber && !carryingDirt && (!returningAfterDelivery || demandSatisfied))
        {
            workStage = ExcavationWorkStage.SeekingSoil;
            ClearChamber();
        }
        EndStallObservation();
    }
    private void OnDrawGizmosSelected()
    {
        DrawChamberGizmos();
        if (hasFrontWaypoint)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(transform.position, frontWaypoint);
        }
        if (modeActive && effort != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawRay(transform.position, effort.Direction * workingSpaceSensingDistance);
        }
        if (!hasTarget || targetTerrain == null) return;
        Vector3 center = targetTerrain.CellToWorldCenter(target);
        Gizmos.color = new Color(1, .7f, .2f); Gizmos.DrawLine(transform.position, center);
        if (targetTerrain.Data.TryGetCell(target.x, target.y, out var cell))
        {
            float p = cell.ExcavationProgress / cell.RequiredExcavationWork;
            Gizmos.DrawCube(center + Vector3.up * .2f, new Vector3(targetTerrain.CellSize * p, .03f, .01f));
        }
    }
}


