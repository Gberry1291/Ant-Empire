using UnityEngine;

public class NestScent : MonoBehaviour
{
    [Min(0f)] public float scentRadius = 10f;

    public float GetScentStrength(Vector2 position)
    {
        if (!isActiveAndEnabled || scentRadius <= 0f)
            return 0f;

        float distance = Vector2.Distance(transform.position, position);
        if (distance >= scentRadius)
            return 0f;

        return 1f - distance / scentRadius;
    }
}
