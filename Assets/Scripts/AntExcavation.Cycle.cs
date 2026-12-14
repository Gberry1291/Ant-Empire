using UnityEngine;

public sealed partial class AntExcavation
{
    public enum ExcavationWorkStage { SeekingSoil, ApproachingSoil, Excavating, CarryingDirt, DepositingDirt, ReturningToDigSite }
    [SerializeField, Min(.05f)] private float dirtDepositArrivalTolerance = .3f;
    [SerializeField, Min(.05f)] private float digSiteArrivalTolerance = .35f;
    [SerializeField, Min(.1f)] private float dirtNavigationStallTimeout = 2f;
    private ExcavationWorkStage workStage;
    private bool carryingDirt, hasDigSite;
    private Vector2 rememberedWorkingPosition, rememberedCellPosition;
    private Vector2Int rememberedSoilCell;
    private UndergroundTerrain rememberedTerrain;
    private Vector2 cycleGoal, travelProgressAnchor, recoveryDirection;
    private float travelStallTime, recoveryDistance, navigationWaitUntil;
    private float trafficProgressGraceUsed;
    public bool TrafficProgressSuspended { get; private set; }
    private int recoveryAttempts, totalRecoveries;
    private const int MaxCycleRecoveryAttempts = 3;
    public ExcavationWorkStage WorkStage => workStage;
    public bool CarryingDirt => carryingDirt;
    public Vector2 RememberedExcavationPosition => rememberedWorkingPosition;
    public int SuccessfulExcavations { get; private set; }
    public int SuccessfulDirtDeposits { get; private set; }
    public int SuccessfulDigSiteReturns { get; private set; }
    public string DirtCycleStatus => $"WorkCycle={workStage} carryingDirt={carryingDirt} rememberedWorkingPosition={(hasDigSite?rememberedWorkingPosition.ToString("F3"):"None")} rememberedCell={rememberedSoilCell} cellWorld={rememberedCellPosition.ToString("F3")} transportGoalActive={carryingDirt||workStage==ExcavationWorkStage.ReturningToDigSite} navigationGoal={cycleGoal.ToString("F3")} distance={(movement!=null?Vector2.Distance(movement.ExcavationPosition,cycleGoal):0f):F3} timeWithoutMovement={travelStallTime:F2}s recoveryAttempts={recoveryAttempts}/{MaxCycleRecoveryAttempts} totalRecoveries={totalRecoveries} waiting={Time.time<navigationWaitUntil} excavations={SuccessfulExcavations} deposits={SuccessfulDirtDeposits} returns={SuccessfulDigSiteReturns} failedReturns={FailedReturnAttempts} memoryRevision={ExcavationMemoryRevision} sensedRoute={sensedExcavationRoute:F3} pheromoneGuidance={pheromoneGuidanceActive} dominantGuidance={(movement!=null&&movement.ExcavationFollowingBorder?"Obstacle border override":usingPersonalRoute?pheromoneGuidanceActive?"Personal route + limited pheromone correction":"Personal route":pheromoneGuidanceActive?"Pheromone-assisted direct memory":chamber?"Queen approach":"Personal site memory")} completedBlinks={CompletedEntranceBlinks} personalRoutePoints={routePointCount}/{RouteMemoryCapacity} localRouteCursor={returnRouteCursor} | {ReturnNavigationStatus}";

    private void CompletedOwnExcavation(UndergroundTerrain owner, Vector2Int cell, Vector2 workingPosition)
    {
        if(carryingDirt) return;
        ResetFrontSearch("None");
        if (chamber) explorationDirection = Vector2.zero;
        AdvanceExcavationEffort(cell, workingPosition);
        unableToParticipateSince = -1f;
        rememberedTerrain=owner;rememberedSoilCell=cell;
        rememberedCellPosition=owner.CellToWorldCenter(cell);rememberedWorkingPosition=workingPosition;
        hasDigSite=carryingDirt=true;SuccessfulExcavations++;ExcavationMemoryRevision++;
        StartCarriedRoute(workingPosition);
        // A locally chosen chamber face can already be within delivery range.
        entranceReentryArmed = chamber || (owner.Entrance != null &&
            Vector2.Distance(workingPosition, owner.Entrance.position) > dirtDepositArrivalTolerance + movement.ExcavationRadius);
        ChangeWorkStage(ExcavationWorkStage.CarryingDirt,"Own work completed one cell; acquired one dirt load");
    }
    private void ChangeWorkStage(ExcavationWorkStage next,string reason)
    {
        if(next==ExcavationWorkStage.DepositingDirt&&workStage==ExcavationWorkStage.CarryingDirt)FinishCarriedRoute(movement.ExcavationPosition);
        bool handingOffReturn = workStage == ExcavationWorkStage.ReturningToDigSite && next == ExcavationWorkStage.SeekingSoil;
        if (handingOffReturn)
        {
            movement.HandoverExcavationTraffic();
            usingPersonalRoute = waypointLocallyClear = routeObjectiveWaiting = false;
            cycleGoal = immediateNavigationObjective = pheromoneImmediateObjective = Vector2.zero;
        }
        else if(next!=workStage && next!=ExcavationWorkStage.DepositingDirt && !(chamber && movement.ExcavationTrafficSteering))
            movement.ClearTrafficManeuver("Excavation work stage changed");
        movement.EndExcavationCycleNavigation();
        workStage=next;
        lastWorkStageReason=reason;
        if(next!=ExcavationWorkStage.ReturningToDigSite){pheromoneGuidanceActive=false;sensedExcavationRoute=0f;}
        if(next==ExcavationWorkStage.ReturningToDigSite)BeginRouteReturn();
        if(next==ExcavationWorkStage.ReturningToDigSite)cycleGoal=ReturnDestination;
        else if((next==ExcavationWorkStage.CarryingDirt||next==ExcavationWorkStage.DepositingDirt)&&terrain!=null&&terrain.Entrance!=null)cycleGoal=terrain.Entrance.position;
        travelStallTime=0f;recoveryDistance=0f;recoveryAttempts=0;navigationWaitUntil=0f;
        trafficProgressGraceUsed=0f;TrafficProgressSuspended=false;
        travelProgressAnchor=movement.ExcavationPosition;
    }
    private bool HandleDirtCycle(float deltaTime)
    {
        bool wasSuspended=TrafficProgressSuspended;
        TrafficProgressSuspended=false;
        if(entranceBlinkActive)return TickEntranceBlink(deltaTime);
        if(carryingDirt&&workStage!=ExcavationWorkStage.CarryingDirt&&workStage!=ExcavationWorkStage.DepositingDirt)
            ChangeWorkStage(ExcavationWorkStage.CarryingDirt,"Resuming carried dirt delivery");
        bool transporting=carryingDirt||workStage==ExcavationWorkStage.ReturningToDigSite;
        if(!transporting)return false;
        if(hasTarget)ClearTarget("Dirt transport suspends soil selection");
        bool returning=workStage==ExcavationWorkStage.ReturningToDigSite;
        bool toQueen=returning && chamber;
        if (!toQueen && (rememberedTerrain != terrain || terrain.Entrance == null)) return true;
        if(carryingDirt&&Vector2.Distance(movement.ExcavationPosition,terrain.Entrance.position)>dirtDepositArrivalTolerance+movement.ExcavationRadius)entranceReentryArmed=true;
        cycleGoal=returning?ReturnDestination:(Vector2)terrain.Entrance.position;
        var rim = returning ? null : terrain.Entrance.GetComponent<WorldPortalEndpoint>();
        if (rim != null) cycleGoal = rim.Approach(movement);
        float tolerance=Mathf.Max(.05f,returning?digSiteArrivalTolerance:dirtDepositArrivalTolerance);
        Vector2 position = movement.ExcavationPosition;
        float distance = Vector2.Distance(position, cycleGoal);
        bool withinArrival = toQueen ? AtQueenReference : distance <= tolerance;
        bool withinFront = returning && !toQueen && WithinOccupiedFrontRange(distance);
        bool? clear = withinArrival || withinFront ? movement.ExcavationInteractionClear(position, cycleGoal) : (bool?)null;
        bool arrived = rim != null ? rim.AtRim(movement) : withinArrival && clear == true;
        bool? occupiedFront = null;
        AntMovement blockingAnt = null;
        if (withinFront && clear == true)
            occupiedFront = movement.ExcavationAntBlocks(cycleGoal, out blockingAnt);
        if (returning && stall != null)
            RecordReturnArrival(arrived, occupiedFront, clear, blockingAnt);
        if (returning && (arrived || occupiedFront == true))
        {
            if (toQueen)
            {
                BeginChamberSearch();
                return true;
            }
            SuccessfulDigSiteReturns++;
            ChangeWorkStage(ExcavationWorkStage.SeekingSoil, occupiedFront == true
                ? "Returned to excavation front with occupied remembered approach"
                : "Returned near most recent excavation area");
            ResetFrontSearch(occupiedFront == true
                ? "Searching near occupied remembered working position"
                : "Searching near remembered working position");
            return true;
        }
        if (arrived)
        {
            if(entranceReentryArmed)BeginEntranceBlink();
            return true; // Arrival/deposit never adds a movement in this tick.
        }
        if(workStage==ExcavationWorkStage.DepositingDirt)
            ChangeWorkStage(ExcavationWorkStage.CarryingDirt,"Entrance contact lost before deposit");
        if(Time.time<navigationWaitUntil && !(chamber && movement.ExcavationTrafficSteering)){return true;}
        if(navigationWaitUntil>0f)
        { navigationWaitUntil=0f;recoveryAttempts=0;travelStallTime=0f;travelProgressAnchor=movement.ExcavationPosition; }
        Vector2 before=movement.ExcavationPosition;
        if(recoveryDistance>0f)
        {
            movement.StepExcavationRecovery(recoveryDirection,Mathf.Min(recoveryDistance,movement.ExcavationMovementSpeed*deltaTime));
            recoveryDistance-=Vector2.Distance(before,movement.ExcavationPosition);
            if(recoveryDistance<=.01f) recoveryDistance=0f;
        }
        else if(returning)
        {
            Vector2 direction=ReturnGuidance(deltaTime);
            if(routeObjectiveWaiting && !movement.ExcavationTrafficSteering){travelStallTime=0f;return true;}
            if(routeObjectiveWaiting) direction=(immediateNavigationObjective-before).normalized;
            // Follow the recorded bend precisely in the narrow space between
            // the physical rim and the chamber wall. Keep distant route guidance.
            if (usingPersonalRoute && waypointLocallyClear && !pheromoneGuidanceActive && terrain.Entrance != null &&
                terrain.Entrance.TryGetComponent<WorldPortalEndpoint>(out var entrance) &&
                Vector2.Distance(position, entrance.Center) <= entrance.Reach(movement) + .85f)
            {
                movement.EndExcavationCycleNavigation();
                movement.SteerToPortalPoint(immediateNavigationObjective);
            }
            else movement.MoveExcavationCycleGuided(immediateNavigationObjective,direction);
        }
        else if (rim != null && Vector2.Distance(position, rim.Center) <= rim.Reach(movement) + .85f)
        {
            movement.EndExcavationCycleNavigation();
            movement.SteerToPortalPoint(cycleGoal);
        }
        else movement.MoveExcavationCycleGoal(cycleGoal);
        if(!returning)DepositCarriedRoute(before,movement.ExcavationPosition);
        bool traffic=movement.ExcavationTrafficActive;
        if(traffic&&trafficProgressGraceUsed<movement.TrafficProgressGrace)
        {
            trafficProgressGraceUsed+=deltaTime;
            TrafficProgressSuspended=true;
            travelProgressAnchor=movement.ExcavationPosition;
            return true;
        }
        if(wasSuspended&&returning)RebaseReturnProgress();
        bool physicallyMoved=Vector2.Distance(movement.ExcavationPosition,travelProgressAnchor)>.01f;
        if(!traffic&&physicallyMoved)trafficProgressGraceUsed=0f;
        if(traffic&&physicallyMoved)
        {
            Vector2 objective=returning?immediateNavigationObjective:cycleGoal;
            physicallyMoved=Vector2.Distance(movement.ExcavationPosition,objective)<Vector2.Distance(travelProgressAnchor,objective)-.01f;
        }
        if(physicallyMoved)
        { travelProgressAnchor=movement.ExcavationPosition;travelStallTime=0f; }
        else if(movement.ExcavationTurnMadeProgress)travelStallTime=0f;
        else travelStallTime+=deltaTime;
        if(travelStallTime>=Mathf.Max(.1f,dirtNavigationStallTimeout))BeginCycleRecovery("No meaningful physical movement");
        else if(returning)MeasureReturnProgress(deltaTime,physicallyMoved);
        return true;
    }
    internal void NotifyCycleBorderFailure(string reason) => BeginCycleRecovery("Existing border recovery: "+reason);
    private void BeginCycleRecovery(string reason)
    {
        if (chamber && movement.ExcavationTrafficSteering) return;
        movement.ClearTrafficManeuver("Excavation navigation recovery");
        routeSuppressedUntil=Time.time+5f;pheromoneGuidanceActive=false;
        if(workStage==ExcavationWorkStage.ReturningToDigSite)CoolDownFailedReturnObjective();
        movement.EndExcavationCycleNavigation();
        recoveryDistance=0f;travelStallTime=0f;
        if(recoveryAttempts>=MaxCycleRecoveryAttempts)
        {
            navigationWaitUntil=Time.time+5f;
            if(workStage==ExcavationWorkStage.ReturningToDigSite)
            { lastReturnAbandonment="Recovery episode exhausted; safe waiting with destination and route retained: "+reason; FailedReturnAttempts++; }
            return;
        }
        Vector2 recoveryGoal=workStage==ExcavationWorkStage.ReturningToDigSite?immediateNavigationObjective:cycleGoal;
        Vector2 direction=(recoveryGoal-movement.ExcavationPosition).normalized;
        int attempt=recoveryAttempts++;totalRecoveries++;
        float angle=attempt==0?60f:attempt==1?-60f:180f;
        recoveryDirection=Quaternion.Euler(0,0,angle)*direction;
        recoveryDistance=Mathf.Max(.2f,movement.ExcavationRadius*3f);
    }
    private void SuspendDirtNavigation()
    {
        CancelEntranceBlink();
        if(movement!=null)movement.EndExcavationCycleNavigation();
        recoveryDistance=0f;travelStallTime=0f;navigationWaitUntil=0f;
        trafficProgressGraceUsed=0f;TrafficProgressSuspended=false;
        // Dirt and individual dig-site memory survive mode disable/re-enable.
    }
}


