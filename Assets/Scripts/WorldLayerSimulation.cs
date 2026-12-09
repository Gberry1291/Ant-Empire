using UnityEngine;

/// <summary>Step local physics after controllers, regardless of the viewed layer.</summary>
[DefaultExecutionOrder(10000), DisallowMultipleComponent]
public sealed class WorldLayerSimulation : MonoBehaviour
{
    private WorldLayer layer;
    private void Awake() => layer = GetComponent<WorldLayer>();
    private void FixedUpdate() { if (layer != null) layer.Simulate(Time.fixedDeltaTime); }
}
