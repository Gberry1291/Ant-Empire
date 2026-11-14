using UnityEngine;
using System.Collections.Generic;

public class FoodScent : MonoBehaviour
{
    private static readonly List<FoodScent> activeSources = new List<FoodScent>();
    public static IReadOnlyList<FoodScent> ActiveSources => activeSources;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSources() => activeSources.Clear();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void RestoreSources()
    {
        foreach (var source in FindObjectsByType<FoodScent>())
            if (source.isActiveAndEnabled && !activeSources.Contains(source)) activeSources.Add(source);
    }
    void OnEnable() { if (!activeSources.Contains(this)) activeSources.Add(this); }
    void OnDisable() => activeSources.Remove(this);

    public float scentRadius = 4f;
    public float scentStrength = 1f;

    public float GetScentStrength(Vector2 position)
    {
        // Ants query this method directly, even when a component is disabled.
        // Sources without FoodSource retain their existing scent behavior.
        if (!isActiveAndEnabled ||
            (TryGetComponent<FoodSource>(out var source) && source.IsDepleted))
        {
            return 0f;
        }

        float distance = Vector2.Distance(transform.position, position);

        if (distance > scentRadius)
        {
            return 0f;
        }

        return scentStrength * (1f - distance / scentRadius);
    }
}
