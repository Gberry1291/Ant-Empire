using System.Collections.Generic;
using UnityEngine;

public readonly struct QueenScentSample
{
    public QueenAnt Queen { get; }
    public float PresenceStrength { get; }
    public float ExcavationDemand { get; }
    public ExcavationRequest? Request { get; }

    internal QueenScentSample(QueenAnt queen, float strength)
    {
        Queen = queen;
        PresenceStrength = strength;
        ExcavationDemand = queen.ExcavationDemand;
        Request = queen.Request;
    }
}

[DisallowMultipleComponent, RequireComponent(typeof(CircleCollider2D), typeof(WorldLayerMember))]
public sealed partial class QueenAnt : MonoBehaviour
{
    [Header("Body and sensing")]
    [SerializeField, Min(.1f)] private float physicalDiameter = .6f;
    [SerializeField, Range(.25f, 10f)] private float visionRadius = 3f;
    [SerializeField, Min(0f)] private float scentRadius = 4f;
    [SerializeField] private SpriteRenderer bodyVisual;
    [Header("Living space")]
    [SerializeField, Min(.1f)] private float assessmentInterval = .5f;
    [SerializeField, Range(.05f, 1f)] private float desiredAccessibleSpace = .6f;
    [SerializeField, Min(.1f)] private float desiredDirectionalClearance = 2.25f;
    [SerializeField, Range(.05f, 1f)] private float desiredDirectionalAvailability = .8f;
    [SerializeField, Range(0f, 1f)] private float requestStability = .12f;

    private static readonly List<QueenAnt> activeQueens = new();
    private CircleCollider2D footprint;
    private UndergroundTerrain terrain;
    private float nextAssessment;
    private bool validPlacement;

    public string Status { get; private set; } = "Awaiting assessment";
    public float AssessedArea { get; private set; }
    public float ExcavatedArea { get; private set; }
    public float SolidArea => AssessedArea - ExcavatedArea;
    public float AccessibleArea { get; private set; }
    public float AccessibleSpacePercentage => AssessedArea > 0f ? 100f * AccessibleArea / AssessedArea : 0f;
    public float DirectionalSpaceAvailability { get; private set; }
    public float SpaceSatisfaction { get; private set; }
    public float ExcavationDemand => validPlacement ? 1f - SpaceSatisfaction : 0f;
    public ExcavationRequest? Request { get; private set; }
    public float AssessmentRadius => Mathf.Clamp(visionRadius, .25f, 10f);
    public float BodyRadius => physicalDiameter * .5f;

    private void OnEnable()
    {
        footprint = GetComponent<CircleCollider2D>();
        UpdateBody();
        footprint.enabled = false;
        nextAssessment = Time.time;
        if (!activeQueens.Contains(this)) activeQueens.Add(this);
    }

    private void OnDisable()
    {
        activeQueens.Remove(this);
        if (footprint != null) footprint.enabled = false;
        validPlacement = false;
        Request = null;
        Status = "Disabled";
    }

    private void OnTransformParentChanged()
    {
        terrain = null;
        validPlacement = false;
        Request = null;
        if (Application.isPlaying && footprint != null) footprint.enabled = false;
        nextAssessment = Time.time;
    }

    private void OnValidate()
    {
        nextAssessment = float.NegativeInfinity;
        // OnValidate can run during asset loading. Apply component changes in Update.
    }

    private void Start() => Update();

    private void Update()
    {
        if (Time.time < nextAssessment) return;
        nextAssessment = Time.time + Mathf.Max(.1f, assessmentInterval);
        RefreshAssessment();
    }

    private void UpdateBody()
    {
        Vector3 scale = transform.lossyScale;
        float xyScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        footprint.offset = Vector2.zero;
        footprint.radius = BodyRadius / Mathf.Max(.0001f, xyScale);
        footprint.isTrigger = false;

        if (bodyVisual != null && bodyVisual.transform != transform && bodyVisual.sprite != null)
        {
            float height = bodyVisual.sprite.bounds.size.y;
            bodyVisual.transform.localScale = Vector3.one * (physicalDiameter / (height * Mathf.Max(.0001f, xyScale)));
        }
    }

    private void RefreshAssessment()
    {
        UpdateBody();
        var world = GetComponentInParent<WorldLayer>();
        if (world == null || world.LevelId >= 0 || !world.HasIndependentPhysics)
        {
            ClearAssessment("Place inside an underground world");
            return;
        }

        if (terrain == null || !WorldContext.Same(this, terrain))
            terrain = GetComponentInParent<UndergroundTerrain>() ?? WorldContext.Find<UndergroundTerrain>(this);
        if (terrain == null || !terrain.isActiveAndEnabled || terrain.Data == null)
        {
            ClearAssessment("Awaiting underground terrain");
            return;
        }

        Vector2 position = transform.position;
        if (!FootprintFits(position))
        {
            ClearAssessment("Place the full body on excavated soil");
            return;
        }

        validPlacement = true;
        footprint.enabled = true;
        if (bodyVisual != null) bodyVisual.enabled = true;
        AssessLocalSpace(position);
        Status = ExcavationDemand <= 0f ? "Space satisfied" : Request.HasValue
            ? "Requesting more living space" : "Needs space with no accessible excavation front";
    }

    private void ClearAssessment(string status)
    {
        footprint.enabled = validPlacement = false;
        if (bodyVisual != null) bodyVisual.enabled = false;
        AssessedArea = ExcavatedArea = AccessibleArea = DirectionalSpaceAvailability = SpaceSatisfaction = 0f;
        gridWidth = gridHeight = 0;
        System.Array.Clear(directionalClearance, 0, directionalClearance.Length);
        Request = null;
        Status = status;
    }

    public bool TrySense(Component observer, out QueenScentSample sample)
    {
        sample = default;
        if (!isActiveAndEnabled || !validPlacement || terrain == null || !terrain.isActiveAndEnabled || terrain.Data == null ||
            observer == null || scentRadius <= 0f || !WorldContext.Same(observer, this)) return false;
        float distance = Vector2.Distance(observer.transform.position, transform.position);
        if (distance >= scentRadius) return false;
        var observerTerrain = observer.GetComponentInParent<UndergroundTerrain>();
        var cell = terrain.WorldToCell(observer.transform.position);
        if ((observerTerrain != null && observerTerrain != terrain) || !terrain.Data.Contains(cell.x, cell.y)) return false;
        sample = new QueenScentSample(this, 1f - distance / scentRadius);
        return true;
    }

    public static bool TrySenseNearby(Component observer, out QueenScentSample sample)
    {
        sample = default;
        foreach (var queen in activeQueens)
            if (queen != null && queen.TrySense(observer, out var candidate) && candidate.PresenceStrength > sample.PresenceStrength)
                sample = candidate;
        return sample.Queen != null;
    }
}
