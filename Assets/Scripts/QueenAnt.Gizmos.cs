using UnityEngine;

public sealed partial class QueenAnt
{
    [Header("Selected Gizmos")]
    [SerializeField] private bool showFootprint = true;
    [SerializeField] private bool showVision = true;
    [SerializeField] private bool showScent = true;
    [SerializeField] private bool showLocalAssessment;
    [SerializeField] private bool showRequestedLocation = true;
    [SerializeField] private bool showRequestedDirection = true;

    private void OnDrawGizmosSelected()
    {
        Vector3 origin = transform.position;
        if (showFootprint) DrawRing(origin, BodyRadius, new Color(1f, .72f, .19f));
        if (showVision) DrawRing(origin, visionRadius, new Color(.2f, .8f, 1f));
        if (showScent) DrawRing(origin, scentRadius, new Color(.77f, .38f, 1f));
        if (showLocalAssessment && validPlacement && terrain != null)
        {
            int stride = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(gridWidth * gridHeight / 1500f)));
            for (int y = 0; y < gridHeight; y += stride)
            for (int x = 0; x < gridWidth; x += stride)
            {
                byte state = localCells[x + y * gridWidth];
                if (state == 0) continue;
                Gizmos.color = state == Reachable ? new Color(.25f, 1f, .45f, .6f) :
                    state == Open ? new Color(.88f, .57f, 1f, .55f) : new Color(.92f, .40f, .25f, .26f);
                Gizmos.DrawCube(terrain.CellToWorldCenter(gridMin + new Vector2Int(x, y)),
                    new Vector3(terrain.CellSize * .7f, terrain.CellSize * .7f, .01f));
            }
            Gizmos.color = new Color(.3f, 1f, .55f);
            for (int i = 0; i < DirectionCount; i++)
                Gizmos.DrawRay(origin, Direction(i) * directionalClearance[i]);
        }
        if (Request is not ExcavationRequest request) return;
        Vector3 target = new Vector3(request.Location.x, request.Location.y, origin.z);
        if (showRequestedLocation)
        {
            Gizmos.color = new Color(1f, .27f, .3f);
            Gizmos.DrawSphere(target, .075f);
            Gizmos.DrawLine(target, new Vector3(request.Approach.x, request.Approach.y, origin.z));
        }
        if (showRequestedDirection)
        {
            Gizmos.color = new Color(1f, .64f, .25f);
            Vector3 tip = origin + (Vector3)request.Direction * Mathf.Max(BodyRadius, Vector3.Distance(origin, target));
            Vector2 side = Vector2.Perpendicular(request.Direction);
            Gizmos.DrawLine(origin, tip);
            Gizmos.DrawLine(tip, tip - (Vector3)(request.Direction + side * .5f) * .18f);
            Gizmos.DrawLine(tip, tip - (Vector3)(request.Direction - side * .5f) * .18f);
        }
    }

    private static void DrawRing(Vector3 origin, float radius, Color color)
    {
        Gizmos.color = color;
        Vector3 previous = origin + Vector3.right * radius;
        for (int i = 1; i <= 64; i++)
        {
            float angle = i * (2f * Mathf.PI / 64);
            Vector3 point = origin + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            Gizmos.DrawLine(previous, point);
            previous = point;
        }
    }
}
