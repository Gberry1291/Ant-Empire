using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class Landmark : MonoBehaviour
{
    private static readonly List<Landmark> activeLandmarks = new List<Landmark>();
    private static readonly IReadOnlyList<Landmark> registry = activeLandmarks.AsReadOnly();

    public static IReadOnlyList<Landmark> ActiveLandmarks => registry;
    internal static int RegistrySession { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry()
    {
        activeLandmarks.Clear();
        RegistrySession++;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RestoreSceneRegistry()
    {
        // One startup scan also covers Play Mode with both reload options disabled,
        // where existing scene components may not receive another OnEnable.
        foreach (Landmark landmark in FindObjectsByType<Landmark>(FindObjectsSortMode.None))
        {
            if (landmark.isActiveAndEnabled)
                landmark.OnEnable();
        }
    }

    private void OnEnable()
    {
        if (!activeLandmarks.Contains(this))
            activeLandmarks.Add(this);
    }

    private void OnDisable()
    {
        activeLandmarks.Remove(this);
    }

    [SerializeField, Min(0f)]
    private float detectionRadius = 5f;

    [SerializeField, Tooltip("Optional shape. Automatically uses a Collider2D on this GameObject when available.")]
    private Collider2D detectionCollider;

    public float DetectionRadius => Mathf.Max(0f, detectionRadius);

    private void Awake()
    {
        ResolveDetectionCollider();
    }

    public bool IsWithinDetectionRange(Vector2 position)
    {
        Vector2 closestPoint = HasActiveDetectionCollider()
            ? detectionCollider.ClosestPoint(position)
            : (Vector2)transform.position;
        float radius = DetectionRadius;
        return (position - closestPoint).sqrMagnitude <= radius * radius;
    }

    private bool HasActiveDetectionCollider()
    {
        return detectionCollider != null && detectionCollider.isActiveAndEnabled;
    }

    private void ResolveDetectionCollider()
    {
        if (detectionCollider == null)
            TryGetComponent(out detectionCollider);
    }

    private void OnValidate()
    {
        detectionRadius = Mathf.Max(0f, detectionRadius);
        ResolveDetectionCollider();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 1f);
        if (HasActiveDetectionCollider())
        {
            // Approximate outer bounds only; the query uses the actual collider shape.
            Bounds bounds = detectionCollider.bounds;
            float diameter = DetectionRadius * 2f;
            Gizmos.DrawWireCube(bounds.center, bounds.size + new Vector3(diameter, diameter, 0f));
        }
        else
        {
            Gizmos.DrawWireSphere(transform.position, DetectionRadius);
        }
    }
}
