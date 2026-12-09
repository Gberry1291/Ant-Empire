using System.Collections.Generic;
using UnityEngine;

public partial class PheromoneGrid : MonoBehaviour
{
    public int width = 120;
    public int height = 120;
    public float cellSize = 1f;

    [Header("Exploration footprint (multipliers)")]
    [Range(0f, 1f)] public float adjacentStrength = 0.35f;
    [Range(0f, 1f)] public float diagonalStrength = 0.15f;

    [Header("Food Trail")]
    [Min(0f)] public float foodTrailDepositStrength = .25f;
    [Min(0f)] public float foodTrailMaxStrength = 1f;
    [Min(0f), Tooltip("Strength lost per second; zero pauses evaporation.")] public float foodTrailEvaporationRate = .01f / 4f;
    public bool showFoodTrail = true;
    public bool showExploration = true;

    private GridCell[,] cells;
    private List<int> activeFoodTrailCells;
    public ulong FoodTrailGeneration { get; private set; }
    private const float foodTrailZeroThreshold = .001f;

    void Awake()
    {
        cells = new GridCell[width, height];
        activeFoodTrailCells = new List<int>(width * height);
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                cells[x, y] = new GridCell();
    }

    public bool IsInsideGrid(Vector2 worldPosition)
    {
        return TryGetCell(worldPosition, out _, out _);
    }

    private bool TryGetCell(Vector2 worldPosition, out int x, out int y)
    {
        x = Mathf.FloorToInt((worldPosition.x - transform.position.x) / cellSize);
        y = Mathf.FloorToInt((worldPosition.y - transform.position.y) / cellSize);
        return x >= 0 && x < width && y >= 0 && y < height;
    }

    private void AddAt(int x, int y, float amount)
    {
        if (x < 0 || x >= width || y < 0 || y >= height) return;
        cells[x, y].exploration = Mathf.Clamp01(cells[x, y].exploration + amount);
    }

    public void AddExplorationPheromone(Vector2 worldPosition, float amount)
    {
        if (!TryGetCell(worldPosition, out int x, out int y)) return;

        AddAt(x, y, amount);
        AddAt(x - 1, y, amount * adjacentStrength);
        AddAt(x + 1, y, amount * adjacentStrength);
        AddAt(x, y - 1, amount * adjacentStrength);
        AddAt(x, y + 1, amount * adjacentStrength);
        AddAt(x - 1, y - 1, amount * diagonalStrength);
        AddAt(x - 1, y + 1, amount * diagonalStrength);
        AddAt(x + 1, y - 1, amount * diagonalStrength);
        AddAt(x + 1, y + 1, amount * diagonalStrength);
    }

    public float GetExplorationStrength(Vector2 worldPosition)
    {
        if (!TryGetCell(worldPosition, out int x, out int y)) return 0f;
        return cells[x, y].exploration;
    }

    public void AddFoodTrailPheromone(Vector2 worldPosition, float amount)
    {
        if (!(amount > 0f) || foodTrailMaxStrength <= 0f ||
            !TryGetCell(worldPosition, out int x, out int y)) return;
        GridCell cell = cells[x, y];
        cell.foodTrail = Mathf.Clamp(cell.foodTrail + amount, 0f, foodTrailMaxStrength);
        if (cell.foodTrailActive || cell.foodTrail <= 0f) return;
        cell.foodTrailActive = true;
        cell.foodTrailGeneration = ++FoodTrailGeneration;
        activeFoodTrailCells.Add(x + y * width);
    }

    public float GetFoodTrailStrength(Vector2 worldPosition)
    {
        return TryGetCell(worldPosition, out int x, out int y) ? cells[x, y].foodTrail : 0f;
    }

    // Reinforcement retains a cell's generation; evaporation followed by a new
    // deposit creates a new generation. No contributor identities are stored.
    public float GetEstablishedFoodTrailStrength(Vector2 position, ulong generation)
    {
        if (!TryGetCell(position, out int x, out int y)) return 0f;
        return cells[x, y].foodTrailGeneration <= generation ? cells[x, y].foodTrail : 0f;
    }

    public bool TrySenseFoodTrail(Vector2 worldPosition, float radius, float threshold,
        out float strongest, out Vector2 direction, ulong maxGeneration = ulong.MaxValue)
    {
        strongest = 0f;
        direction = Vector2.zero;
        if (cells == null || cellSize <= 0f || width <= 0 || height <= 0) return false;
        radius = Mathf.Max(0f, radius);
        threshold = Mathf.Max(0f, threshold);
        Vector2 local = worldPosition - (Vector2)transform.position;
        int minX = Mathf.Max(0, Mathf.FloorToInt((local.x - radius) / cellSize));
        int maxX = Mathf.Min(width - 1, Mathf.FloorToInt((local.x + radius) / cellSize));
        int minY = Mathf.Max(0, Mathf.FloorToInt((local.y - radius) / cellSize));
        int maxY = Mathf.Min(height - 1, Mathf.FloorToInt((local.y + radius) / cellSize));
        float bestDistanceSquared = float.PositiveInfinity;
        for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
            {
                float value = cells[x, y].foodTrailGeneration <= maxGeneration ? cells[x, y].foodTrail : 0f;
                if (value <= 0f || value < threshold || value < strongest) continue;
                // A cell is a uniform local concentration: detect its near edge,
                // not only its center, when the sensing circle reaches it.
                Vector2 closest = new Vector2(Mathf.Clamp(local.x, x * cellSize, (x + 1) * cellSize),
                    Mathf.Clamp(local.y, y * cellSize, (y + 1) * cellSize));
                if ((closest - local).sqrMagnitude > radius * radius) continue;
                Vector2 offset = new Vector2((x + .5f) * cellSize, (y + .5f) * cellSize) - local;
                float distanceSquared = offset.sqrMagnitude;
                if (value == strongest && distanceSquared >= bestDistanceSquared) continue;
                strongest = value;
                bestDistanceSquared = distanceSquared;
                direction = offset.sqrMagnitude > .00000001f ? offset.normalized : Vector2.zero;
            }
        return strongest > 0f;
    }

    void Update() { EvaporateFoodTrails(Time.deltaTime); EvaporateExcavationRoutes(Time.deltaTime); }

    void EvaporateFoodTrails(float elapsed)
    {
        float loss = Mathf.Max(0f, foodTrailEvaporationRate) * Mathf.Max(0f, elapsed);
        for (int i = activeFoodTrailCells.Count - 1; i >= 0; i--)
        {
            int index = activeFoodTrailCells[i];
            GridCell cell = cells[index % width, index / width];
            cell.foodTrail = Mathf.Max(0f, Mathf.Min(cell.foodTrail, Mathf.Max(0f, foodTrailMaxStrength)) - loss);
            if (cell.foodTrail > foodTrailZeroThreshold) continue;
            cell.foodTrail = 0f;
            cell.foodTrailActive = false;
            int last = activeFoodTrailCells.Count - 1;
            activeFoodTrailCells[i] = activeFoodTrailCells[last];
            activeFoodTrailCells.RemoveAt(last);
        }
    }

    void OnDrawGizmos()
    {
        if (width <= 0 || height <= 0 || cellSize <= 0f) return;
        Vector3 origin = transform.position;
        Gizmos.color = new Color(0.5f, 0.5f, 0.5f, 0.15f);
        // Draw boundary only: drawing 14,400 cell outlines is unnecessarily expensive.
        Vector3 center = origin + new Vector3(width * cellSize / 2f, height * cellSize / 2f, 0);
        Gizmos.DrawWireCube(center, new Vector3(width * cellSize, height * cellSize, 0));
        if (cells == null) return;
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
            {
                Vector3 position = origin + new Vector3((x + .5f) * cellSize, (y + .5f) * cellSize, 0);
                Vector3 size = new Vector3(cellSize * .94f, cellSize * .94f, .01f);
                float value = cells[x, y].exploration;
                if (showExploration && value > 0f)
                {
                    Gizmos.color = new Color(.1f, .8f, .2f, value * .7f);
                    Gizmos.DrawCube(position, size);
                }
                if(showExcavationRoute&&cells[x,y].excavationRoute>0f)
                { Gizmos.color=new Color(.15f,.8f,1f,cells[x,y].excavationRoute*.9f);Gizmos.DrawCube(position+Vector3.back*.03f,size); }
                float trail = cells[x, y].foodTrail;
                if (showFoodTrail && trail > 0f && foodTrailMaxStrength > 0f)
                {
                    float strength = Mathf.Clamp01(trail / foodTrailMaxStrength);
                    Gizmos.color = new Color(1f, .55f, .05f, strength * .9f);
                    // Small depth offset lets amber remain legible over exploration.
                    Gizmos.DrawCube(position + Vector3.back * .015f, size);
                }
            }
    }
}


