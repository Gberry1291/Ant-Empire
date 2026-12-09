using System.Collections.Generic;
using UnityEngine;

public partial class PheromoneGrid
{
    [Header("Underground Excavation Route")]
    [Min(0f)] public float excavationRouteDepositStrength = .15f;
    [Min(0f)] public float excavationRouteEvaporationRate = .0025f;
    public bool showExcavationRoute = true;
    private readonly List<int> activeExcavationRouteCells = new List<int>();
    private UndergroundTerrain excavationRouteTerrain;
    public int ActiveExcavationRouteCells => activeExcavationRouteCells.Count;
    public void AddExcavationRoute(Vector2 position, Vector2 towardDigSite, UndergroundTerrain owner)
    {
        if(cells==null||cellSize<=0f)return;
        if(owner==null||owner.Layer==null||owner.Layer.LevelId>=0||!WorldContext.Same(this,owner)||owner.Data==null)return;
        if(!owner.IsExcavated(owner.WorldToCell(position))||!TryGetCell(position,out int x,out int y)||!(excavationRouteDepositStrength>0f))return;
        excavationRouteTerrain=owner;
        var cell=cells[x,y];
        float amount=Mathf.Max(0f,excavationRouteDepositStrength);
        Vector2 weighted=cell.excavationRouteDirection*cell.excavationRoute+towardDigSite.normalized*amount;
        cell.excavationRouteDirection=weighted.sqrMagnitude>.000001f?weighted.normalized:Vector2.zero;
        cell.excavationRoute=Mathf.Min(1f,cell.excavationRoute+amount);
        if(!cell.excavationRouteActive){cell.excavationRouteActive=true;activeExcavationRouteCells.Add(x+y*width);}
    }
    public float GetExcavationRoute(Vector2 position,out Vector2 towardDigSite)
    {
        towardDigSite=Vector2.zero;
        if(cells==null||!TryGetCell(position,out int x,out int y))return 0f;
        if(excavationRouteTerrain!=null&&(!WorldContext.Same(this,excavationRouteTerrain)||!excavationRouteTerrain.IsExcavated(excavationRouteTerrain.WorldToCell(position))))return 0f;
        towardDigSite=cells[x,y].excavationRouteDirection;
        return cells[x,y].excavationRoute;
    }
    private void EvaporateExcavationRoutes(float elapsed)
    {
        float loss=Mathf.Max(0f,excavationRouteEvaporationRate)*Mathf.Max(0f,elapsed);
        for(int i=activeExcavationRouteCells.Count-1;i>=0;i--)
        {
            int index=activeExcavationRouteCells[i];var cell=cells[index%width,index/width];
            cell.excavationRoute=Mathf.Max(0f,cell.excavationRoute-loss);
            if(cell.excavationRoute>.001f)continue;
            cell.excavationRoute=0f;cell.excavationRouteDirection=Vector2.zero;cell.excavationRouteActive=false;
            int last=activeExcavationRouteCells.Count-1;activeExcavationRouteCells[i]=activeExcavationRouteCells[last];activeExcavationRouteCells.RemoveAt(last);
        }
    }
}
