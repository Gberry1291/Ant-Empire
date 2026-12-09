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
    public string DirtCycleStatus => $"WorkCycle={workStage} carryingDirt={carryingDirt} rememberedWorkingPosition={(hasDigSite?rememberedWorkingPosition.ToString("F3"):"None")} rememberedCell={rememberedSoilCell} cellWorld={rememberedCellPosition.ToString("F3")} transportGoalActive={carryingDirt||workStage==ExcavationWorkStage.ReturningToDigSite} navigationGoal={cycleGoal.ToString("F3")} distance={(movement!=null?Vector2.Distance(movement.ExcavationPosition,cycleGoal):0f):F3} timeWithoutMovement={travelStallTime:F2}s recoveryAttempts={recoveryAttempts}/{MaxCycleRecoveryAttempts} totalRecoveries={totalRecoveries} waiting={Time.time<navigationWaitUntil} excavations={SuccessfulExcavations} deposits={SuccessfulDirtDeposits} returns={SuccessfulDigSiteReturns} failedReturns={FailedReturnAttempts} memoryRevision={ExcavationMemoryRevision} sensedRoute={sensedExcavationRoute:F3} pheromoneGuidance={pheromoneGuidanceActive} dominantGuidance={(movement!=null&&movement.ExcavationFollowingBorder?"Obstacle border override":usingPersonalRoute?pheromoneGuidanceActive?"Personal route + limited pheromone correction":"Personal route":pheromoneGuidanceActive?"Pheromone-assisted direct memory":"Personal site memory")} completedBlinks={CompletedEntranceBlinks} personalRoutePoints={routePointCount}/{RouteMemoryCapacity} localRouteCursor={returnRouteCursor} | {ReturnNavigationStatus}";

    private void CompletedOwnExcavation(UndergroundTerrain owner, Vector2Int cell, Vector2 workingPosition)
    {
        if(carryingDirt) return;
        ResetFrontSearch("None");
        AdvanceExcavationEffort(cell, workingPosition);
        unableToParticipateSince = -1f;
        rememberedTerrain=owner;rememberedSoilCell=cell;
        rememberedCellPosition=owner.CellToWorldCenter(cell);rememberedWorkingPosition=workingPosition;
        hasDigSite=carryingDirt=true;SuccessfulExcavations++;ExcavationMemoryRevision++;
        StartCarriedRoute(workingPosition);
        entranceReentryArmed=owner.Entrance!=null&&Vector2.Distance(workingPosition,owner.Entrance.position)>dirtDepositArrivalTolerance+movement.ExcavationRadius;
        ChangeWorkStage(ExcavationWorkStage.CarryingDirt,"Own work completed one cell; acquired one dirt load");
    }
    private void ChangeWorkStage(ExcavationWorkStage next,string reason)
    {
        if(next==ExcavationWorkStage.DepositingDirt&&workStage==ExcavationWorkStage.CarryingDirt)FinishCarriedRoute(movement.ExcavationPosition);
        if(next!=workStage&&next!=ExcavationWorkStage.DepositingDirt)
            movement.ClearTrafficManeuver("Excavation work stage changed");
        movement.EndExcavationCycleNavigation();
        workStage=next;
        if(next!=ExcavationWorkStage.ReturningToDigSite){pheromoneGuidanceActive=false;sensedExcavationRoute=0f;}
        if(next==ExcavationWorkStage.ReturningToDigSite)BeginRouteReturn();
        if(next==ExcavationWorkStage.ReturningToDigSite)cycleGoal=rememberedWorkingPosition;
        else if((next==ExcavationWorkStage.CarryingDirt||next==ExcavationWorkStage.DepositingDirt)&&terrain!=null&&terrain.Entrance!=null)cycleGoal=terrain.Entrance.position;
        travelStallTime=0f;recoveryDistance=0f;recoveryAttempts=0;navigationWaitUntil=0f;
        trafficProgressGraceUsed=0f;TrafficProgressSuspended=false;
        travelProgressAnchor=movement.ExcavationPosition;
        Report($"Work-cycle transition: {reason}; {DirtCycleStatus}");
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
        if(rememberedTerrain!=terrain)
        { ActionChanged("Dirt navigation waiting: remembered work belongs to another terrain/world");return true; }
        if(terrain.Entrance==null)
        { ActionChanged("Dirt navigation waiting: assigned underground entrance is missing");return true; }
        bool returning=workStage==ExcavationWorkStage.ReturningToDigSite;
        if(carryingDirt&&Vector2.Distance(movement.ExcavationPosition,terrain.Entrance.position)>dirtDepositArrivalTolerance+movement.ExcavationRadius)entranceReentryArmed=true;
        cycleGoal=returning?rememberedWorkingPosition:(Vector2)terrain.Entrance.position;
        float tolerance=Mathf.Max(.05f,returning?digSiteArrivalTolerance:dirtDepositArrivalTolerance);
        bool arrived=Vector2.Distance(movement.ExcavationPosition,cycleGoal)<=tolerance&&movement.ExcavationInteractionClear(movement.ExcavationPosition,cycleGoal);
        bool occupiedFront = returning && !movement.ExcavationTrafficSteering &&
            NearOccupiedFront(cycleGoal) && movement.ExcavationAntBlocks(cycleGoal);
        if (occupiedFront)
        {
            SuccessfulDigSiteReturns++;
            ChangeWorkStage(ExcavationWorkStage.SeekingSoil, "Returned to excavation front with occupied remembered approach");
            ResetFrontSearch("Searching near occupied remembered working position");
            return true;
        }
        if(arrived && (!returning || !movement.ExcavationTrafficSteering))
        {
            if(returning)
            {
                SuccessfulDigSiteReturns++;
                ChangeWorkStage(ExcavationWorkStage.SeekingSoil,"Returned near most recent excavation area");
            }
            else if(entranceReentryArmed)BeginEntranceBlink();
            else ActionChanged("Entrance deposit waiting: carrying journey must leave the entrance region before re-entry");
            return true; // Arrival/deposit never adds a movement in this tick.
        }
        if(workStage==ExcavationWorkStage.DepositingDirt)
            ChangeWorkStage(ExcavationWorkStage.CarryingDirt,"Entrance contact lost before deposit");
        if(Time.time<navigationWaitUntil){ObserveReturnMode();return true;}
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
            if(routeObjectiveWaiting && !movement.ExcavationTrafficSteering){travelStallTime=0f;ObserveReturnMode();return true;}
            if(routeObjectiveWaiting) direction=(immediateNavigationObjective-before).normalized;
            movement.MoveExcavationCycleGuided(immediateNavigationObjective,direction);
        }
        else movement.MoveExcavationCycleGoal(cycleGoal);
        if(!returning)DepositCarriedRoute(before,movement.ExcavationPosition);
        bool traffic=movement.ExcavationTrafficActive;
        if(traffic&&trafficProgressGraceUsed<movement.TrafficProgressGrace)
        {
            trafficProgressGraceUsed+=deltaTime;
            TrafficProgressSuspended=true;
            travelProgressAnchor=movement.ExcavationPosition;
            if(returning)ObserveReturnMode();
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
        if(returning)ObserveReturnMode();
        return true;
    }
    internal void NotifyCycleBorderFailure(string reason) => BeginCycleRecovery("Existing border recovery: "+reason);
    private void BeginCycleRecovery(string reason)
    {
        float blockedDuration=travelStallTime;
        movement.ClearTrafficManeuver("Excavation navigation recovery");
        routeSuppressedUntil=Time.time+5f;pheromoneGuidanceActive=false;
        if(workStage==ExcavationWorkStage.ReturningToDigSite)CoolDownFailedReturnObjective();
        movement.EndExcavationCycleNavigation();
        recoveryDistance=0f;travelStallTime=0f;
        if(recoveryAttempts>=MaxCycleRecoveryAttempts)
        {
            navigationWaitUntil=Time.time+5f;
            if(workStage==ExcavationWorkStage.ReturningToDigSite)
            { lastReturnAbandonment="Recovery episode exhausted; safe waiting with destination and route retained: "+reason; FailedReturnAttempts++;Report($"Return attempt failed: reason={reason} destinationBefore={returnMemoryAtStart} destinationAfter={rememberedWorkingPosition} revisionBefore={returnMemoryRevisionAtStart} memoryRevision={ExcavationMemoryRevision} failedReturns={FailedReturnAttempts}"); }
            ActionChanged("Dirt navigation safe wait: bounded local recovery exhausted");
            Report($"Dirt navigation waiting: {reason}; blockedFor={blockedDuration:F2}s; goal preserved; {DirtCycleStatus}; {movement.ExcavationBlockageDiagnostic}");
            return;
        }
        Vector2 recoveryGoal=workStage==ExcavationWorkStage.ReturningToDigSite?immediateNavigationObjective:cycleGoal;
        Vector2 direction=(recoveryGoal-movement.ExcavationPosition).normalized;
        int attempt=recoveryAttempts++;totalRecoveries++;
        float angle=attempt==0?60f:attempt==1?-60f:180f;
        recoveryDirection=Quaternion.Euler(0,0,angle)*direction;
        recoveryDistance=Mathf.Max(.2f,movement.ExcavationRadius*3f);
        Report($"Dirt navigation local recovery: {reason}; blockedFor={blockedDuration:F2}s; angle={angle:F0}; {DirtCycleStatus}; {movement.ExcavationBlockageDiagnostic}");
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


