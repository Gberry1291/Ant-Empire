using UnityEngine;

public class FoodScent : MonoBehaviour
{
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
