using UnityEngine;

public sealed partial class QueenAnt
{
    private const int DirectionCount = 8;
    private const byte Solid = 1, Open = 2, Reachable = 3;
    private readonly float[] directionalClearance = new float[DirectionCount];
    private readonly SoilCellCoordinate[] neighbors = new SoilCellCoordinate[4];
    private byte[] localCells = System.Array.Empty<byte>();
    private int[] reachableQueue = System.Array.Empty<int>();
    private Vector2Int gridMin;
    private int gridWidth, gridHeight;

    private bool FootprintFits(Vector2 position)
    {
        // Inspect the footprint in the tilemap's local axes, including cells outside the terrain.
        var map = terrain.Tilemap;
        Vector3 local = map.transform.InverseTransformPoint(position);
        Vector3 scale = map.transform.lossyScale;
        Vector2 radius = new Vector2(BodyRadius / Mathf.Abs(scale.x), BodyRadius / Mathf.Abs(scale.y));
        var min = map.LocalToCell(local - (Vector3)radius);
        var max = map.LocalToCell(local + (Vector3)radius);
        Vector2 half = (Vector2)map.cellSize * .5f;
        for (int y = min.y; y <= max.y; y++)
        for (int x = min.x; x <= max.x; x++)
        {
            if (terrain.Data.IsExcavated(x, y)) continue;
            Vector2 delta = (Vector2)(map.GetCellCenterLocal(new Vector3Int(x, y, 0)) - local);
            float dx = Mathf.Max(0f, Mathf.Abs(delta.x) - half.x) / radius.x;
            float dy = Mathf.Max(0f, Mathf.Abs(delta.y) - half.y) / radius.y;
            if (dx * dx + dy * dy < 1f) return false;
        }
        return true;
    }

    private static Vector2 Direction(int index)
    {
        float angle = index * (2f * Mathf.PI / DirectionCount);
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }

    public float GetDirectionalClearance(int index) => directionalClearance[index];

    private Vector2Int CellAt(int index) => gridMin + new Vector2Int(index % gridWidth, index / gridWidth);

    private int LocalIndex(Vector2Int cell)
    {
        Vector2Int local = cell - gridMin;
        return local.x < 0 || local.x >= gridWidth || local.y < 0 || local.y >= gridHeight
            ? -1 : local.x + local.y * gridWidth;
    }

    private void AssessLocalSpace(Vector2 position)
    {
        SoilTerrainData soil = terrain.Data;
        float radius = Mathf.Clamp(visionRadius, .25f, 10f);
        Vector2 extent = Vector2.one * radius;
        // Transform all bounding-box corners so rotated grids still cover the whole assessment disk.
        Vector2Int a = terrain.WorldToCell(position - extent);
        Vector2Int b = terrain.WorldToCell(position + extent);
        Vector2Int c = terrain.WorldToCell(position + new Vector2(-radius, radius));
        Vector2Int d = terrain.WorldToCell(position + new Vector2(radius, -radius));
        gridMin = Vector2Int.Max(Vector2Int.zero, Vector2Int.Min(Vector2Int.Min(a, b), Vector2Int.Min(c, d)));
        Vector2Int gridMax = Vector2Int.Min(new Vector2Int(soil.Width - 1, soil.Height - 1),
            Vector2Int.Max(Vector2Int.Max(a, b), Vector2Int.Max(c, d)));
        gridWidth = gridMax.x - gridMin.x + 1;
        gridHeight = gridMax.y - gridMin.y + 1;
        int count = gridWidth * gridHeight;
        if (localCells.Length < count)
        {
            localCells = new byte[count];
            reachableQueue = new int[count];
        }

        int assessed = 0, excavated = 0;
        var originCell = terrain.WorldToCell(position);
        for (int i = 0; i < count; i++)
        {
            Vector2Int cell = CellAt(i);
            localCells[i] = 0;
            if (cell != originCell && ((Vector2)terrain.CellToWorldCenter(cell) - position).sqrMagnitude > radius * radius)
                continue;
            bool open = soil.IsExcavated(cell.x, cell.y);
            localCells[i] = open ? Open : Solid;
            assessed++;
            if (open) excavated++;
        }

        int head = 0, tail = 0;
        EnqueueOpenCell(originCell, ref tail);
        while (head < tail)
        {
            Vector2Int current = CellAt(reachableQueue[head++]);
            int neighborCount = soil.GetNeighbors(current.x, current.y, neighbors);
            for (int n = 0; n < neighborCount; n++)
                EnqueueOpenCell(new Vector2Int(neighbors[n].X, neighbors[n].Y), ref tail);
        }

        Vector3 scale = terrain.Tilemap.transform.lossyScale;
        float tileArea = terrain.CellSize * terrain.CellSize * Mathf.Abs(scale.x * scale.y);
        AssessedArea = assessed * tileArea;
        ExcavatedArea = excavated * tileArea;
        AccessibleArea = tail * tileArea;
        float clearance = Mathf.Min(radius, Mathf.Max(.1f, desiredDirectionalClearance));
        float step = terrain.CellSize * .5f * Mathf.Max(.001f, Mathf.Min(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
        float availability = 0f;
        for (int i = 0; i < DirectionCount; i++)
        {
            Vector2 bearing = Direction(i);
            float reached = 0f;
            for (int sample = 1; reached < clearance; sample++)
            {
                float distance = Mathf.Min(clearance, sample * step);
                int index = LocalIndex(terrain.WorldToCell(position + bearing * distance));
                if (index < 0 || localCells[index] != Reachable) break;
                reached = distance;
            }
            directionalClearance[i] = reached;
            availability += reached / clearance;
        }
        DirectionalSpaceAvailability = availability / DirectionCount;
        float areaSatisfaction = AccessibleSpacePercentage * .01f / Mathf.Max(.05f, desiredAccessibleSpace);
        float directionalSatisfaction = DirectionalSpaceAvailability / Mathf.Max(.05f, desiredDirectionalAvailability);
        SpaceSatisfaction = Mathf.Clamp01(Mathf.Min(areaSatisfaction, directionalSatisfaction));
        Request = ExcavationDemand > 0f ? SelectExcavationFront(position, radius, clearance, tail) : null;
    }

    private void EnqueueOpenCell(Vector2Int cell, ref int tail)
    {
        int index = LocalIndex(cell);
        if (index < 0 || localCells[index] != Open) return;
        localCells[index] = Reachable;
        reachableQueue[tail++] = index;
    }

    private ExcavationRequest? SelectExcavationFront(Vector2 position, float radius, float clearance, int reachableCount)
    {
        ExcavationRequest? best = null;
        float bestScore = float.NegativeInfinity;
        var soil = terrain.Data;
        for (int index = 0; index < reachableCount; index++)
        {
            Vector2Int open = CellAt(reachableQueue[index]);
            int count = soil.GetNeighbors(open.x, open.y, neighbors);
            for (int n = 0; n < count; n++)
            {
                var cell = new Vector2Int(neighbors[n].X, neighbors[n].Y);
                int local = LocalIndex(cell);
                if (local < 0 || localCells[local] != Solid || soil.IsProtected(cell.x, cell.y)) continue;
                Vector2 approach = terrain.CellToWorldCenter(open);
                if ((approach - position).sqrMagnitude < BodyRadius * BodyRadius) continue;
                Vector2 target = terrain.CellToWorldCenter(cell);
                Vector2 offset = target - position;
                int sector = (Mathf.RoundToInt(Mathf.Atan2(offset.y, offset.x) * DirectionCount / (2f * Mathf.PI))
                    + DirectionCount) % DirectionCount;
                float score = 1f - directionalClearance[sector] / clearance + .35f * (1f - offset.magnitude / radius);
                bool retained = Request.HasValue && Request.Value.SoilCell == cell;
                if (retained) score += requestStability;
                if (score <= bestScore) continue;
                bestScore = score;
                best = new ExcavationRequest(cell, (target + approach) * .5f, offset.normalized, approach, ExcavationDemand);
            }
        }
        return best;
    }
}
