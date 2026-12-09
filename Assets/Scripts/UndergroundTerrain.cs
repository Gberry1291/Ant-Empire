using System;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>A world-local Tilemap/physics projection of authoritative soil data.</summary>
[DefaultExecutionOrder(-2000), DisallowMultipleComponent]
public sealed partial class UndergroundTerrain : MonoBehaviour
{
    [Header("Logical Grid")]
    [SerializeField, Min(1)] private int width = 384;
    [SerializeField, Min(1)] private int height = 384;
    [SerializeField, Min(.1f), Tooltip("World units per cell. Ant footprint is independent; narrow passages may require multiple excavated cells.")] private float cellSize = .125f;
    [SerializeField] private Vector2 gridOrigin = new Vector2(-24, -24);
    [SerializeField, Min(.01f)] private float requiredExcavationWork = 1f;
    [Header("Entrance")]
    [SerializeField] private Transform entrance;
    [SerializeField] private Vector2Int initialChamberSize = new Vector2Int(24, 24);
    [Header("Rendering and Collision")]
    [SerializeField] private TileBase soilTile;
    [SerializeField] private Color soilColor = new Color(.36f, .23f, .13f);
    [SerializeField, Range(0,31)] private int solidObstacleLayer = 6;
    private Texture2D generatedTexture;
    private Sprite generatedSprite;
    private Tile generatedTile;
    private Material generatedMaterial;
    private TilemapCollider2D tileCollider;
    private CompositeCollider2D composite;
    public Transform Entrance => entrance;
    public SoilTerrainData Data { get; private set; }
    public Tilemap Tilemap { get; private set; }
    public WorldLayer Layer { get; private set; }
    public float CellSize => cellSize;
    public int CollisionRevision { get; private set; }

    // The parent may move this complete hierarchy into its physics scene during
    // Awake. Build native Tilemap bodies only after that startup migration finishes.
    private void Start() => Initialize();
    public void Initialize()
    {
        if (Data != null) return;
        Layer = GetComponentInParent<WorldLayer>();
        if (Layer == null || Layer.LevelId >= 0 || !Layer.HasIndependentPhysics)
            throw new InvalidOperationException("UndergroundTerrain requires an underground WorldLayer with independent physics.");
        if (cellSize <= 0f || initialChamberSize.x < 1 || initialChamberSize.y < 1)
            throw new InvalidOperationException("Cell size and chamber dimensions must be positive.");
        var data = new SoilTerrainData(width, height, requiredExcavationWork);
        Vector3 entranceLocal = transform.InverseTransformPoint(entrance != null ? entrance.position : transform.position);
        int entranceX = Mathf.FloorToInt((entranceLocal.x - gridOrigin.x) / cellSize);
        int entranceY = Mathf.FloorToInt((entranceLocal.y - gridOrigin.y) / cellSize);
        data.CreateEntranceChamber(entranceX, entranceY, initialChamberSize.x, initialChamberSize.y);
        Data = data;

        var gridObject = new GameObject("Soil Grid", typeof(Grid));gridObject.transform.SetParent(transform, false);
        gridObject.GetComponent<Grid>().cellSize = new Vector3(cellSize, cellSize, 1);
        var mapObject = new GameObject("Soil Tilemap", typeof(Tilemap), typeof(TilemapRenderer));mapObject.transform.SetParent(gridObject.transform, false);
        mapObject.transform.localPosition = new Vector3(gridOrigin.x, gridOrigin.y, 0);mapObject.layer = solidObstacleLayer;
        Tilemap = mapObject.GetComponent<Tilemap>();
        var renderer = mapObject.GetComponent<TilemapRenderer>();renderer.sortingOrder = -20;renderer.mode = TilemapRenderer.Mode.Chunk;
        Shader unlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (unlit != null) { generatedMaterial = new Material(unlit);renderer.sharedMaterial = generatedMaterial; }
        var body = mapObject.AddComponent<Rigidbody2D>();body.bodyType = RigidbodyType2D.Static;
        composite = mapObject.AddComponent<CompositeCollider2D>();composite.geometryType = CompositeCollider2D.GeometryType.Polygons;composite.generationType = CompositeCollider2D.GenerationType.Manual;
        tileCollider = mapObject.AddComponent<TilemapCollider2D>();tileCollider.compositeOperation = Collider2D.CompositeOperation.Merge;tileCollider.maximumTileChangeCount = 64;
        bool customTile = soilTile != null;
        if (soilTile == null) soilTile = CreateDefaultTile();
        var tiles = new TileBase[width * height];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) if (data.IsSolid(x,y)) tiles[x+y*width] = soilTile;
        Tilemap.SetTilesBlock(new BoundsInt(0,0,0,width,height,1), tiles);
        // Art assets must not decide whether authoritative solid cells collide.
        if (customTile) for (int y=0;y<height;y++) for(int x=0;x<width;x++)
            if(data.IsSolid(x,y))Tilemap.SetColliderType(new Vector3Int(x,y,0),Tile.ColliderType.Grid);
        FlushCollisions();data.CellChanged += CellChanged;data.ExcavationProgressChanged += WorkChanged;
    }
    public Vector2Int WorldToCell(Vector2 world)
    { var cell = Tilemap.WorldToCell(new Vector3(world.x,world.y,Tilemap.transform.position.z));return new Vector2Int(cell.x,cell.y); }
    public Vector3 CellToWorldCenter(Vector2Int cell) => Tilemap.GetCellCenterWorld(new Vector3Int(cell.x,cell.y,0));
    public bool IsSolid(Vector2Int cell) => Data != null && Data.IsSolid(cell.x,cell.y);
    public bool IsExcavated(Vector2Int cell) => Data != null && Data.IsExcavated(cell.x,cell.y);
    public bool TryExcavate(Vector2Int cell) => Data != null && Data.TryExcavate(cell.x,cell.y);
    public bool BordersOpenSpace(Vector2Int cell) => Data != null && Data.BordersOpenSpace(cell.x,cell.y);
    public bool AddExcavationWork(Vector2Int cell, float work, UnityEngine.Object owner = null) => Data != null && Data.AddExcavationWork(cell.x,cell.y,work,owner);
    private void WorkChanged(int x, int y)
    {
        var point=new Vector3Int(x,y,0);Data.TryGetCell(x,y,out var cell);
        Tilemap.SetTileFlags(point,Tilemap.GetTileFlags(point)&~TileFlags.LockColor);
        Tilemap.SetColor(point,Color.Lerp(Color.white,new Color(1f,.55f,.2f),cell.ExcavationProgress/cell.RequiredExcavationWork));
    }
    private void CellChanged(int x, int y)
    {
        Tilemap.SetTile(new Vector3Int(x,y,0), Data.IsSolid(x,y) ? soilTile : null);
        FlushCollisions();
    }
    private void FlushCollisions()
    {
        // Process just the changed tiles, then refresh Unity's merged geometry.
        tileCollider.ProcessTilemapChanges();composite.GenerateGeometry();CollisionRevision++;
    }
    private Tile CreateDefaultTile()
    {
        const int size = 32;generatedTexture = new Texture2D(size,size,TextureFormat.RGBA32,false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var colors = new Color[size*size];
        for (int y=0;y<size;y++) for(int x=0;x<size;x++)
        {
            float shade = (((x*73856093)^(y*19349663))&15)/300f-.025f;
            if (x==0||y==0) shade-=.035f;
            colors[x+y*size] = new Color(soilColor.r+shade,soilColor.g+shade,soilColor.b+shade,1);
        }
        generatedTexture.SetPixels(colors);generatedTexture.Apply();
        generatedSprite = Sprite.Create(generatedTexture,new Rect(0,0,size,size),Vector2.one*.5f,size/cellSize);
        generatedTile = ScriptableObject.CreateInstance<Tile>();generatedTile.name = "Generated Soil";generatedTile.sprite = generatedSprite;generatedTile.colliderType = Tile.ColliderType.Grid;
        return generatedTile;
    }
    private void OnDestroy()
    {
        if(Data!=null){Data.CellChanged-=CellChanged;Data.ExcavationProgressChanged-=WorkChanged;}
        if(generatedTile!=null)Destroy(generatedTile);if(generatedSprite!=null)Destroy(generatedSprite);if(generatedTexture!=null)Destroy(generatedTexture);if(generatedMaterial!=null)Destroy(generatedMaterial);
    }
}
