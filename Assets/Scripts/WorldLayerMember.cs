using UnityEngine;

/// <summary>Keep an actor on its owning world's render plane after hierarchy moves.</summary>
[ExecuteAlways, DefaultExecutionOrder(-1000), DisallowMultipleComponent]
public sealed class WorldLayerMember : MonoBehaviour
{
    public WorldLayer Layer { get; private set; }
    private void OnEnable() => RefreshMembership();
    private void OnTransformParentChanged() => RefreshMembership();

    /// <summary>Does not transfer, reset, or reinitialize actor simulation state.</summary>
    public void RefreshMembership()
    {
        Layer = GetComponentInParent<WorldLayer>();
        if (Layer == null) return; // Preserve legacy unlayered scenes and prefab assets.
        Vector3 position = transform.position;
        float depth = Layer.transform.position.z;
        if (Mathf.Approximately(position.z, depth)) return;
        position.z = depth;
        transform.position = position;
    }
}
