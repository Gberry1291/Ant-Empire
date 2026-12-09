using UnityEngine;

[DisallowMultipleComponent]
public class NestStorage : MonoBehaviour
{
    [SerializeField] private float sugar = 0f;
    public float Sugar => sugar;

    public bool DepositSugar(float amount)
    {
        if (!isActiveAndEnabled || !(amount > 0f) || float.IsInfinity(amount))
            return false;

        sugar += amount;
        return true;
    }
}
