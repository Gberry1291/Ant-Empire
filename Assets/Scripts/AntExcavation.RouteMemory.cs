using UnityEngine;

public sealed partial class AntExcavation
{
    private const int RouteMemoryCapacity = 64;
    private readonly Vector2[] carriedRoutePoints = new Vector2[RouteMemoryCapacity];
    // link[i] certifies the segment from point i-1 to i, not an inferred tunnel map.
    private readonly bool[] carriedRouteLinks = new bool[RouteMemoryCapacity];
    private int routePointCount, returnRouteCursor = -1;
    private Vector2 carriedRouteOrigin, lastRouteDeposit, recordedRouteHeading;
    private float carriedRouteDistance;
    public int RouteRawSamples { get; private set; }
    public int RouteCompressionOperations { get; private set; }
    public int RouteSaturationEvents { get; private set; }
    public int RouteDiscardedPoints { get; private set; }
    public bool RouteRepresentationTruncated { get; private set; }
    public bool RouteOriginRepresented => routePointCount > 0 && (carriedRoutePoints[0]-carriedRouteOrigin).sqrMagnitude < .000001f;
    public int StoredRouteWaypoints => routePointCount;
    public int ReturnWaypointIndex => returnRouteCursor;
    private Vector2 PersonalRoutePoint(int index) => carriedRoutePoints[index];

    private void StartCarriedRoute(Vector2 position)
    {
        routePointCount=0; returnRouteCursor=-1; carriedRouteOrigin=position;
        RouteRawSamples=RouteCompressionOperations=RouteSaturationEvents=RouteDiscardedPoints=0;
        RouteRepresentationTruncated=false;carriedRouteDistance=0f;recordedRouteHeading=Vector2.zero;
        lastRouteDeposit=position;AddPersonalRoutePoint(position);RouteGrid();
    }
    private static float RouteLineError(Vector2 point,Vector2 from,Vector2 to)
    {
        Vector2 line=to-from;float t=line.sqrMagnitude>.000001f?Mathf.Clamp01(Vector2.Dot(point-from,line)/line.sqrMagnitude):0f;
        return Vector2.Distance(point,from+line*t);
    }
    private bool CanSimplifyRoute(Vector2 from,Vector2 middle,Vector2 to)
    {
        Vector2 a=middle-from,b=to-middle;
        // No reversal or significant turn is removed merely to meet the budget.
        return a.sqrMagnitude>.000001f&&b.sqrMagnitude>.000001f&&Vector2.Dot(a.normalized,b.normalized)>.98f&&
            RouteLineError(middle,from,to)<=.03f&&movement.ExcavationNavigationSegmentClear(from,to);
    }
    private void AddPersonalRoutePoint(Vector2 point)
    {
        if(routePointCount>0&&(point-carriedRoutePoints[routePointCount-1]).sqrMagnitude<.000025f)return;
        RouteRawSamples++;
        if(routePointCount>=2&&CanSimplifyRoute(carriedRoutePoints[routePointCount-2],carriedRoutePoints[routePointCount-1],point))
        {
            carriedRoutePoints[routePointCount-1]=point;carriedRouteLinks[routePointCount-1]=true;RouteCompressionOperations++;return;
        }
        if(routePointCount==RouteMemoryCapacity)
        {
            RouteSaturationEvents++;
            int remove=-1;float best=float.PositiveInfinity;
            for(int i=1;i<routePointCount-1;i++)
            {
                if(!carriedRouteLinks[i]||!carriedRouteLinks[i+1]||!CanSimplifyRoute(carriedRoutePoints[i-1],carriedRoutePoints[i],carriedRoutePoints[i+1]))continue;
                float error=RouteLineError(carriedRoutePoints[i],carriedRoutePoints[i-1],carriedRoutePoints[i+1]);
                if(error<best){best=error;remove=i;}
            }
            if(remove>=0)
            {
                for(int i=remove;i<routePointCount-1;i++){carriedRoutePoints[i]=carriedRoutePoints[i+1];carriedRouteLinks[i]=carriedRouteLinks[i+1];}
                carriedRouteLinks[remove]=true;routePointCount--;RouteCompressionOperations++;
            }
            else
            {
                // Preserve the origin and retained interior turns plus the latest
                // endpoint. Explicitly invalidate a gap that cannot be represented.
                carriedRoutePoints[routePointCount-1]=point;
                carriedRouteLinks[routePointCount-1]=movement.ExcavationNavigationSegmentClear(carriedRoutePoints[routePointCount-2],point);
                RouteRepresentationTruncated=true;RouteDiscardedPoints++;
                if(RouteDiscardedPoints==1||RouteDiscardedPoints%16==0)Report($"Route memory budget exceeded: origin retained, latest endpoint retained, interior detail lost; completeRouteAvailable=False raw={RouteRawSamples} discarded={RouteDiscardedPoints}");
                return;
            }
        }
        bool link=routePointCount==0||movement.ExcavationNavigationSegmentClear(carriedRoutePoints[routePointCount-1],point);
        carriedRoutePoints[routePointCount]=point;carriedRouteLinks[routePointCount]=link;routePointCount++;
        if(!link)
        {
            if(!RouteRepresentationTruncated)Report("Recorded route segment cannot be certified for the navigation footprint; representation contains an explicit gap");
            RouteRepresentationTruncated=true;
        }
    }
    private void FinishCarriedRoute(Vector2 endpoint)
    {
        if(routePointCount>0)AddPersonalRoutePoint(endpoint);
        Report($"Carrying route finalized: rawSamples={RouteRawSamples} stored={routePointCount}/{RouteMemoryCapacity} distance={carriedRouteDistance:F2}m compressionOperations={RouteCompressionOperations} saturationEvents={RouteSaturationEvents} discardedPoints={RouteDiscardedPoints} truncated={RouteRepresentationTruncated} originRepresented={RouteOriginRepresented}");
    }
    private void DepositCarriedRoute(Vector2 from,Vector2 to)
    {
        if(!carryingDirt||workStage!=ExcavationWorkStage.CarryingDirt||rememberedTerrain!=terrain)return;
        Vector2 segment=to-from;float distance=segment.magnitude;if(distance<.00001f)return;
        carriedRouteDistance+=distance;
        if(movement.ExcavationTrafficActive)
        {
            // Omit traffic-only bends where the recorded route can reconnect safely.
            if(routePointCount>0&&!movement.ExcavationNavigationSegmentClear(PersonalRoutePoint(routePointCount-1),to))
            {AddPersonalRoutePoint(from);AddPersonalRoutePoint(to);lastRouteDeposit=to;}
            return;
        }
        var grid=RouteGrid();float spacing=grid!=null?Mathf.Max(.05f,Mathf.Min(.25f,grid.cellSize*.25f)):.25f;
        // Record bends independently of pheromone availability and spatial samples.
        if(recordedRouteHeading.sqrMagnitude>.001f&&Vector2.Dot(recordedRouteHeading,segment.normalized)<.966f)
        {AddPersonalRoutePoint(from);recordedRouteHeading=segment.normalized;}
        int samples=Mathf.Max(1,Mathf.CeilToInt(distance/(spacing*.5f)));
        for(int i=1;i<=samples;i++)
        {
            Vector2 point=Vector2.Lerp(from,to,(float)i/samples);
            if(Vector2.Distance(point,lastRouteDeposit)<spacing||!terrain.IsExcavated(terrain.WorldToCell(point)))continue;
            if(grid!=null)grid.AddExcavationRoute(point,-segment.normalized,terrain);
            AddPersonalRoutePoint(point);lastRouteDeposit=point;recordedRouteHeading=segment.normalized;
        }
    }
}
