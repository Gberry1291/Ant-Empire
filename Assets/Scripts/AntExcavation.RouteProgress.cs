using UnityEngine;

public sealed partial class AntExcavation
{
    [SerializeField,Min(2f)] private float returnRouteProgressTimeout=12f;
    private float localRouteNoProgress,finalDestinationNoProgress,bestLocalRouteDistance,bestFinalDestinationDistance;
    private int progressWaypointIndex,observedWaypointsAdvanced;
    private bool physicalMovementWithoutRouteProgress,routeProgressWithoutFinalProgress;
    private string lastReturnAbandonment="None";
    private enum ReturnMode { Inactive,PersonalRoute,PheromoneAssistedPersonalRoute,DirectMemoryFallback,PheromoneAssistedMemory,BorderFollowing,Recovery,SafeRecoveryWait,WaypointCooldown,TurningToObjective }
    private ReturnMode lastReportedReturnMode;
    private ReturnMode CurrentReturnMode()
    {
        if(workStage!=ExcavationWorkStage.ReturningToDigSite)return ReturnMode.Inactive;
        if(Time.time<navigationWaitUntil)return ReturnMode.SafeRecoveryWait;
        if(recoveryDistance>0f)return ReturnMode.Recovery;
        if(movement!=null&&movement.ExcavationFollowingBorder)return ReturnMode.BorderFollowing;
        if(routeObjectiveWaiting)return ReturnMode.WaypointCooldown;
        if(movement!=null&&movement.ExcavationTurningToObjective)return ReturnMode.TurningToObjective;
        return usingPersonalRoute?pheromoneGuidanceActive?ReturnMode.PheromoneAssistedPersonalRoute:ReturnMode.PersonalRoute:pheromoneGuidanceActive?ReturnMode.PheromoneAssistedMemory:ReturnMode.DirectMemoryFallback;
    }
    private void ObserveReturnMode()
    {
        if(!logExcavationEvents)return;
        ReturnMode mode=CurrentReturnMode();
        if(mode==lastReportedReturnMode)return;
        ReturnMode old=lastReportedReturnMode;lastReportedReturnMode=mode;Report($"Return navigation mode changed: {old}->{mode}; immediateObjective={immediateNavigationObjective} waypoint={returnRouteCursor}/{routePointCount}");
    }
    public float TimeWithoutRouteProgress=>localRouteNoProgress;
    public string ReturnNavigationStatus=>$"finalSite={rememberedWorkingPosition.ToString("F3")} immediateObjective={immediateNavigationObjective.ToString("F3")} waypoint={returnRouteCursor}/{routePointCount} waypointDistance={(returnRouteCursor>=0&&movement!=null?Vector2.Distance(movement.ExcavationPosition,PersonalRoutePoint(returnRouteCursor)):0f):F2} finalDistance={(movement!=null?Vector2.Distance(movement.ExcavationPosition,rememberedWorkingPosition):0f):F2} mode={CurrentReturnMode()} fallbackReason={returnFallbackReason} advanced={ReturnWaypointsAdvanced} physicalWithoutRouteProgress={physicalMovementWithoutRouteProgress} routeWithoutFinalProgress={routeProgressWithoutFinalProgress} physicalStall={travelStallTime:F2}s localStall={localRouteNoProgress:F2}s finalStall={finalDestinationNoProgress:F2}s compression={RouteCompressionOperations} rawSamples={RouteRawSamples} saturation={RouteSaturationEvents} atCapacity={routePointCount==RouteMemoryCapacity} discarded={RouteDiscardedPoints} truncated={RouteRepresentationTruncated} originRetained={RouteOriginRepresented} endpointSpan={(routePointCount>1?Vector2.Distance(PersonalRoutePoint(0),PersonalRoutePoint(routePointCount-1)):0f):F2} journeyDistance={carriedRouteDistance:F2} memoryRevision={returnMemoryRevisionAtStart}->{ExcavationMemoryRevision} abandonment={lastReturnAbandonment}";
    private void ResetReturnProgress()
    {
        localRouteNoProgress=finalDestinationNoProgress=0f;
        bestLocalRouteDistance=float.PositiveInfinity;
        bestFinalDestinationDistance=Vector2.Distance(movement.ExcavationPosition,rememberedWorkingPosition);
        progressWaypointIndex=returnRouteCursor;observedWaypointsAdvanced=ReturnWaypointsAdvanced;
        physicalMovementWithoutRouteProgress=routeProgressWithoutFinalProgress=false;
        lastReturnAbandonment="None";lastReportedReturnMode=ReturnMode.Inactive;
    }
    private bool MeasureReturnProgress(float deltaTime,bool physicallyMoved)
    {
        float finalDistance=Vector2.Distance(movement.ExcavationPosition,rememberedWorkingPosition);
        bool finalProgress=finalDistance<bestFinalDestinationDistance-.03f;
        if(finalProgress){bestFinalDestinationDistance=finalDistance;finalDestinationNoProgress=0f;}else finalDestinationNoProgress+=deltaTime;
        float localDistance=returnRouteCursor>=0?Vector2.Distance(movement.ExcavationPosition,PersonalRoutePoint(returnRouteCursor)):finalDistance;
        bool advanced=ReturnWaypointsAdvanced>observedWaypointsAdvanced;
        if(progressWaypointIndex!=returnRouteCursor){progressWaypointIndex=returnRouteCursor;bestLocalRouteDistance=localDistance;}
        bool localProgress=advanced||localDistance<bestLocalRouteDistance-.03f||!usingPersonalRoute&&finalProgress;
        if(localProgress){bestLocalRouteDistance=localDistance;localRouteNoProgress=0f;}else localRouteNoProgress+=deltaTime;
        observedWaypointsAdvanced=ReturnWaypointsAdvanced;
        physicalMovementWithoutRouteProgress=physicallyMoved&&localRouteNoProgress>2f;
        routeProgressWithoutFinalProgress=localProgress&&finalDestinationNoProgress>2f;
        float window=Mathf.Max(2f,returnRouteProgressTimeout)*(movement.ExcavationFollowingBorder?2f:1f);
        if(localRouteNoProgress<window)return false;
        Report($"Return has movement but no meaningful route progress: source={CurrentReturnMode()} window={window:F2}s");
        localRouteNoProgress=0f;
        BeginCycleRecovery("No meaningful route/waypoint progress within bounded window");
        return true;
    }
    private void RebaseReturnProgress()
    {
        Vector2 position=movement.ExcavationPosition;
        bestFinalDestinationDistance=Vector2.Distance(position,rememberedWorkingPosition);
        bestLocalRouteDistance=returnRouteCursor>=0
            ? Vector2.Distance(position,PersonalRoutePoint(returnRouteCursor))
            : bestFinalDestinationDistance;
        progressWaypointIndex=returnRouteCursor;
    }
    internal void ReportImmediateObjectiveTransition(Vector2 previous,Vector2 next)
    { Report($"Immediate excavation objective changed deliberately during border following: {previous}->{next}; border side preserved, exit confirmation reset; finalSite={rememberedWorkingPosition}"); }
    private void CoolDownFailedReturnObjective()
    {
        if(returnRouteCursor>=0){failedReturnWaypoint=returnRouteCursor;failedReturnWaypointUntil=Time.time+3f;}
    }
}
