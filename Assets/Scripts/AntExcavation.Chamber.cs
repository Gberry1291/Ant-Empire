using UnityEngine;

public sealed partial class AntExcavation
{
    [SerializeField, Min(.05f), Tooltip("Extra space between the worker and queen footprints that counts as arrival.")]
    private float queenReferenceProximity = .45f;
    [SerializeField, Min(.5f), Tooltip("Active search time before regrouping. Border exploration has a separate travel limit.")]
    private float chamberExplorationSeconds = 5f;
    [SerializeField, Min(.1f), Tooltip("Maximum distance to follow a local wall during one chamber search, in world units.")]
    private float maxBorderExplorationDistance = 3f;
    [SerializeField] private bool showChamberGizmos;

    private bool chamber, demandSatisfied, returningAfterDelivery;
    private QueenAnt queen;
    private Vector2 explorationDirection;
    private float explorationRemaining;

    public bool QueenChamber => chamber;
    public QueenAnt AssociatedQueen => queen;
    public Vector2 ExplorationDirection => explorationDirection;
    public float QueenDistance => queen && movement ? Vector2.Distance(movement.ExcavationPosition, QueenPosition) : 0f;
    private Vector2 QueenPosition => queen.transform.position;
    private float ContactDistance => queen.BodyRadius + movement.ExcavationNavigationRadius;
    private float ReferenceRange => ContactDistance + Mathf.Max(.05f, queenReferenceProximity);
    public bool AtQueenReference => queen && movement && QueenDistance <= ReferenceRange &&
        QueenDistance >= queen.BodyRadius + movement.ExcavationRadius - .001f &&
        movement.ExcavationNavigationSegmentClear(movement.ExcavationPosition, QueenApproach);
    // The near side follows this worker's bearing. Never steer to the queen's center.
    private Vector2 QueenApproach => QueenPosition +
        (movement.ExcavationPosition - QueenPosition).normalized * (ContactDistance + .025f);
    private Vector2 ReturnDestination => chamber && queen && movement ? QueenApproach : rememberedWorkingPosition;
    public bool ChamberComplete => chamber && demandSatisfied && !hasTarget && !carryingDirt && !entranceBlinkActive;
    public string ChamberPhase => !modeActive ? "Inactive" :
        entranceBlinkActive ? "Depositing dirt" : carryingDirt ? "Carrying dirt" :
        hasTarget ? "Excavating" : demandSatisfied ? (queen ? "Demand satisfied" : "Queen unavailable") :
        workStage == ExcavationWorkStage.ReturningToDigSite ?
            (returningAfterDelivery ? "Returning to queen" : "Approaching queen") :
        BorderExploring ? "Exploring wall" : queenDetourSide != 0 ? "Passing queen" :
        frontLateralCommitted ? "Seeking local soil" : "Exploring";

    public string ChamberStatus => ChamberComplete ? "Waiting for manual reactivation" :
        demandSatisfied ? "Finishing last commitment" :
        carryingDirt && terrain != null && terrain.Entrance == null ? "Waiting for nest entrance" :
        Time.time < navigationWaitUntil ? "Waiting after navigation recovery" :
        movement != null && movement.ExcavationTrafficSteering ? "Resolving traffic" :
        workStage == ExcavationWorkStage.SeekingSoil ? frontSearchResult : lastWorkStageReason;

    private void SelectExcavationBehavior()
    {
        if (chamber && (!queen || !WorldContext.Same(this, queen)) && !carryingDirt)
        {
            ClearChamber();
            workStage = ExcavationWorkStage.SeekingSoil;
        }
        if (chamber || carryingDirt || workStage == ExcavationWorkStage.ReturningToDigSite) return;
        if (!movement.TrySenseQueen(out var scent) || scent.ExcavationDemand <= 0f) return;
        chamber = true;
        queen = scent.Queen;
        LastExplorationRestart = "None";
        StartQueenApproach();
    }

    private void ClearChamber()
    {
        chamber = demandSatisfied = returningAfterDelivery = false;
        queen = null;
        explorationDirection = Vector2.zero;
    }

    private void StartQueenApproach()
    {
        ResetFrontSearch("Approaching queen");
        explorationDirection = Vector2.zero;
        returningAfterDelivery = false;
        ChangeWorkStage(ExcavationWorkStage.ReturningToDigSite, "Approaching queen for a fresh search");
    }

    private bool ChamberFinished(float deltaTime)
    {
        // Latch completion until manual reactivation, including during the final delivery.
        if (!demandSatisfied && (!queen || !queen.isActiveAndEnabled ||
            !WorldContext.Same(this, queen) || queen.ExcavationDemand <= 0f))
            demandSatisfied = true;
        if (!ChamberComplete) return false;
        if (workStage == ExcavationWorkStage.ReturningToDigSite)
            ChangeWorkStage(ExcavationWorkStage.SeekingSoil, ChamberPhase);
        returningAfterDelivery = false;
        if (frontSearchActive) ResetFrontSearch(ChamberPhase);
        explorationDirection = Vector2.zero;
        EndStallObservation();
        movement.StepExcavationSearchTraffic(movement.ExcavationCurrentHeading, deltaTime, 0f, false);
        return true;
    }

    private void BeginChamberSearch()
    {
        if (returningAfterDelivery) SuccessfulDigSiteReturns++;
        returningAfterDelivery = false;
        ChangeWorkStage(ExcavationWorkStage.SeekingSoil, "Reached queen reference");
        ResetFrontSearch("Exploring");
        float angle = Random.Range(0f, 360f) * Mathf.Deg2Rad;
        explorationDirection = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        BorderDistance = 0f;
        ExplorationAttempts++;
        explorationRemaining = Mathf.Max(.5f, chamberExplorationSeconds);
    }

    private bool RetryExploration(float deltaTime)
    {
        if (ChamberTrafficBusy) return false;
        string reason;
        if (BorderExploring)
        {
            if (BorderRemaining > .001f && borderIdle < 1.5f) return false;
            reason = BorderRemaining <= .001f ? "Border distance reached" : "No border progress";
        }
        else
        {
            explorationRemaining -= deltaTime;
            if (explorationRemaining > 0f) return false;
            reason = "Heading search timed out";
        }
        LastExplorationRestart = reason;
        ExplorationRestarts++;
        StartQueenApproach();
        EndStallObservation();
        return true;
    }

    private bool RelevantToQueen(Vector2Int cell) =>
        ((Vector2)terrain.CellToWorldCenter(cell) - QueenPosition).sqrMagnitude <=
        queen.AssessmentRadius * queen.AssessmentRadius;

    private void DrawChamberGizmos()
    {
        if (!showChamberGizmos || !chamber || !queen || !movement) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(queen.transform.position, ReferenceRange);
        Gizmos.color = Color.cyan;
        Gizmos.DrawRay(transform.position, explorationDirection);
    }
}
