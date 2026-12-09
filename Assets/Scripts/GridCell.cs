public class GridCell
{
    public float exploration;
    public float excavationRoute;
    internal UnityEngine.Vector2 excavationRouteDirection;
    internal bool excavationRouteActive;
    public float foodTrail;
    internal bool foodTrailActive;
    internal ulong foodTrailGeneration;
    public float food;
    public float home;
    public float danger;

    public GridCell()
    {
        exploration = 0f;
        food = 0f;
        home = 0f;
        danger = 0f;
    }
}