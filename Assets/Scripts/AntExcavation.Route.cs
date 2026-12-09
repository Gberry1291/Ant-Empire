using UnityEngine;

public sealed partial class AntExcavation
{
    [SerializeField,Range(0f,1f)] private float excavationRouteFollowingInfluence=.65f;
    [SerializeField,Min(.1f)] private float excavationRouteSensingRadius=.75f;
    private PheromoneGrid excavationRouteGrid;
    private Vector2 routeHeading,returnLastHeading,returnMemoryAtStart;
    private int returnMemoryRevisionAtStart;
    private float routeSenseTimer,sensedExcavationRoute,routeSuppressedUntil,lastRouteReport=-100f;
    private bool pheromoneGuidanceActive,usingPersonalRoute,waypointLocallyClear,routeObjectiveWaiting;
    private string returnFallbackReason="None";
    private Vector2 immediateNavigationObjective,pheromoneImmediateObjective;
    private int failedReturnWaypoint=-1;
    private float failedReturnWaypointUntil;
    public bool PheromoneGuidanceActive=>pheromoneGuidanceActive;
    public float SensedExcavationRoute=>sensedExcavationRoute;
    public int PheromoneGuidanceSamplesUsed {get;private set;}
    public int FailedReturnAttempts {get;private set;}
    public int ExcavationMemoryRevision {get;private set;}
    public Vector2 ImmediateNavigationObjective=>immediateNavigationObjective;
    public int ReturnWaypointsAdvanced {get;private set;}
    private PheromoneGrid RouteGrid()
    {
        if(excavationRouteGrid==null||!WorldContext.Same(this,excavationRouteGrid))excavationRouteGrid=WorldContext.Find<PheromoneGrid>(this);
        return excavationRouteGrid!=null&&WorldContext.Same(this,excavationRouteGrid)?excavationRouteGrid:null;
    }
    private void BeginRouteReturn()
    {
        returnMemoryAtStart=rememberedWorkingPosition;returnMemoryRevisionAtStart=ExcavationMemoryRevision;
        returnRouteCursor=routePointCount-1;ReturnWaypointsAdvanced=0;
        failedReturnWaypoint=-1;failedReturnWaypointUntil=0f;
        routeSenseTimer=0f;returnLastHeading=Vector2.zero;pheromoneGuidanceActive=false;
        immediateNavigationObjective=rememberedWorkingPosition;
        ResetReturnProgress();
    }
    private void AdvanceReturnWaypoint(string reason)
    {
        int old=returnRouteCursor;returnRouteCursor--;ReturnWaypointsAdvanced++;routeSenseTimer=0f;
        Report($"Personal route advanced: {old}->{returnRouteCursor} reason={reason} finalDestination={rememberedWorkingPosition}");
    }
    private Vector2 ResolvePersonalRoute()
    {
        Vector2 position=movement.ExcavationPosition;
        usingPersonalRoute=waypointLocallyClear=routeObjectiveWaiting=false;
        returnFallbackReason="No retained waypoint available";
        float reached=Mathf.Max(.04f,Mathf.Min(.08f,movement.ExcavationNavigationRadius*.5f));
        while(returnRouteCursor>=0&&Vector2.Distance(position,PersonalRoutePoint(returnRouteCursor))<=reached)
            AdvanceReturnWaypoint("physically reached waypoint");
        if(returnRouteCursor>=0)
        {
            Vector2 waypoint=PersonalRoutePoint(returnRouteCursor);
            float distance=Vector2.Distance(position,waypoint);
            bool clear=movement.ExcavationNavigationSegmentClear(position,waypoint);
            bool gap=returnRouteCursor+1<routePointCount&&!carriedRouteLinks[returnRouteCursor+1];
            bool cooling=returnRouteCursor==failedReturnWaypoint&&Time.time<failedReturnWaypointUntil;
            if(cooling)
            {
                int older=returnRouteCursor-1;
                if(older>=0&&!gap&&Vector2.Distance(position,PersonalRoutePoint(older))<=Mathf.Max(.1f,excavationRouteSensingRadius)&&movement.ExcavationNavigationSegmentClear(position,PersonalRoutePoint(older)))
                {AdvanceReturnWaypoint("safely bypassed failed local objective with a navigation-footprint-clear shortcut");waypoint=PersonalRoutePoint(returnRouteCursor);clear=true;gap=false;}
                else {routeObjectiveWaiting=true;returnFallbackReason="Failed waypoint is temporarily cooled down; no safe local bypass";immediateNavigationObjective=waypoint;return Vector2.zero;}
            }
            // Never claim a truncated link is a usable complete route. It may be
            // reconnected only by a locally sensed, footprint-clear segment.
            if(!gap||clear&&distance<=Mathf.Max(.1f,excavationRouteSensingRadius))
            {
                usingPersonalRoute=true;waypointLocallyClear=clear;
                returnFallbackReason=clear?"None":"Waypoint retained; navigation-footprint sweep requires an obstacle detour";
                immediateNavigationObjective=waypoint;
                return (waypoint-position).normalized;
            }
            returnFallbackReason="Truncated route link cannot yet be reconnected by a locally clear segment";
        }
        immediateNavigationObjective=rememberedWorkingPosition;
        waypointLocallyClear=movement.ExcavationNavigationSegmentClear(position,rememberedWorkingPosition);
        return (rememberedWorkingPosition-position).normalized;
    }
    private Vector2 ReturnGuidance(float deltaTime)
    {
        Vector2 position=movement.ExcavationPosition;
        // Resolve on every tick, including the pheromone timer's cached path.
        Vector2 personalCue=ResolvePersonalRoute();
        if(routeObjectiveWaiting){pheromoneGuidanceActive=false;return Vector2.zero;}
        if(usingPersonalRoute&&Vector2.Distance(position,immediateNavigationObjective)<Mathf.Max(.2f,movement.ExcavationNavigationRadius*2f))
        {pheromoneGuidanceActive=false;return personalCue;}
        routeSenseTimer-=deltaTime;
        if(movement.ExcavationFollowingBorder||!waypointLocallyClear)
        {
            pheromoneGuidanceActive=false;
            if(movement.ExcavationFollowingBorder&&!usingPersonalRoute)immediateNavigationObjective=movement.ExcavationImmediateObjective;
            return (immediateNavigationObjective-position).normalized;
        }
        if(routeSenseTimer>0f)
        {
            if(pheromoneGuidanceActive&&excavationRouteFollowingInfluence>0f&&Time.time>=routeSuppressedUntil&&Vector2.Dot(routeHeading,personalCue)>.7f&&movement.ExcavationRouteHeadingClear(routeHeading))
            {if(!usingPersonalRoute)immediateNavigationObjective=pheromoneImmediateObjective;return routeHeading;}
            pheromoneGuidanceActive=false;return personalCue;
        }
        routeSenseTimer=.15f;
        bool wasActive=pheromoneGuidanceActive;pheromoneGuidanceActive=false;sensedExcavationRoute=0f;
        var grid=RouteGrid();float radius=Mathf.Max(.1f,excavationRouteSensingRadius);
        if(grid!=null&&Time.time>=routeSuppressedUntil&&excavationRouteFollowingInfluence>0f&&Vector2.Distance(position,rememberedWorkingPosition)>digSiteArrivalTolerance*1.5f)
        {
            float best=-1f;Vector2 selected=Vector2.zero;
            for(int i=0;i<9;i++)
            {
                Vector2 offset=i==0?Vector2.zero:(Vector2)(Quaternion.Euler(0,0,(i-1)*45f)*Vector2.up)*radius;
                Vector2 sample=position+offset;
                if(!terrain.IsExcavated(terrain.WorldToCell(sample))||!movement.ExcavationInteractionClear(position,sample))continue;
                float value=grid.GetExcavationRoute(sample,out Vector2 direction);sensedExcavationRoute=Mathf.Max(sensedExcavationRoute,value);
                if(value<.01f||direction.sqrMagnitude<.001f||Vector2.Dot(direction,personalCue)<.7f)continue;
                Vector2 cue=(direction*.7f+offset.normalized*.3f).normalized;
                if(Vector2.Dot(cue,personalCue)<.7f||returnLastHeading.sqrMagnitude>.001f&&Vector2.Dot(cue,returnLastHeading)<-.1f||!movement.ExcavationRouteHeadingClear(cue))continue;
                float score=value*(.5f+.5f*Vector2.Dot(cue,personalCue));
                if(score>best){best=score;selected=cue;}
            }
            if(best>=0f)
            {
                // Never mix in a final-site vector through a wall when a valid
                // personal route provides the current leg. Pheromone corrects it.
                float influence=usingPersonalRoute?Mathf.Min(.35f,Mathf.Clamp01(excavationRouteFollowingInfluence)):Mathf.Clamp01(excavationRouteFollowingInfluence);
                routeHeading=Vector2.Lerp(personalCue,selected,influence).normalized;
                if(movement.ExcavationRouteHeadingClear(routeHeading))
                {pheromoneGuidanceActive=true;returnLastHeading=routeHeading;PheromoneGuidanceSamplesUsed++;}
            }
        }
        if(wasActive!=pheromoneGuidanceActive&&Time.time-lastRouteReport>1f)
        {lastRouteReport=Time.time;Report($"Return guidance transition: {ReturnNavigationStatus}");}
        if(pheromoneGuidanceActive&&!usingPersonalRoute)immediateNavigationObjective=pheromoneImmediateObjective=position+routeHeading*radius;
        return pheromoneGuidanceActive?routeHeading:personalCue;
    }
}
