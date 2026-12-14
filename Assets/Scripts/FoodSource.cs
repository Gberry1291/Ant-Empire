using UnityEngine;

public enum FoodType
{
    Sugar
}

public enum NutritionalCategory
{
    Carbohydrate,
    Protein,
    Fat,
    Mixed
}

[DisallowMultipleComponent]
public class FoodSource : MonoBehaviour
{
    [Header("Food")]
    [SerializeField] private FoodType foodType = FoodType.Sugar;
    [SerializeField] private NutritionalCategory nutritionalCategory = NutritionalCategory.Carbohydrate;
    [SerializeField, Min(0f)] private float initialAmount = 100f;
    [SerializeField] private bool infiniteSupply;
    [Tooltip("Runtime quantity. Initialized from Initial Amount in Awake.")]
    [SerializeField, Min(0f)] private float remainingAmount;

    [Header("Collection")]
    [SerializeField, Min(0f)] private float collectionAmountPerAnt = 1f;
    [Tooltip("Seconds required by future collector behavior; RequestFood does not run a timer.")]
    [SerializeField, Min(0f)] private float collectionTime = 1f;
    [SerializeField] private bool isCollectible = true;
    [SerializeField] private bool canBeDivided = true;
    [SerializeField] private bool canCarryEntireSource = false;

    public FoodType FoodType => foodType;
    public NutritionalCategory NutritionalCategory => nutritionalCategory;
    public float InitialAmount => initialAmount;
    public float RemainingAmount => remainingAmount;
    public float CollectionAmountPerAnt => collectionAmountPerAnt;
    public float CollectionTime => collectionTime;
    public bool IsCollectible => isCollectible;
    public bool CanBeDivided => canBeDivided;
    public bool CanCarryEntireSource => canCarryEntireSource;
    public bool IsDepleted => !infiniteSupply && remainingAmount <= 0f;
    public bool IsAvailable => isActiveAndEnabled && isCollectible && !IsDepleted;

    private void Awake()
    {
        remainingAmount = Mathf.Max(0f, initialAmount);
    }

    /// <summary>
    /// Collects up to one ant's configured portion and returns the actual amount.
    /// Indivisible sources must be carryable whole and fit within that portion.
    /// The caller is responsible for waiting CollectionTime before requesting food.
    /// </summary>
    public float RequestFood()
    {
        if (!IsAvailable || collectionAmountPerAnt <= 0f)
            return 0f;

        if (infiniteSupply && canBeDivided) return collectionAmountPerAnt;
        if (!canBeDivided && (!canCarryEntireSource || remainingAmount > collectionAmountPerAnt))
            return 0f;

        float collected = Mathf.Min(collectionAmountPerAnt, remainingAmount);
        if (!infiniteSupply) remainingAmount = Mathf.Max(0f, remainingAmount - collected);
        return collected;
    }
}
