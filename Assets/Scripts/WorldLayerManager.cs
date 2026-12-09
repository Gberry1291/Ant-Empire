using System;
using UnityEngine;

/// <summary>View selection only. Never disables a world or changes simulation time.</summary>
[DisallowMultipleComponent]
public sealed class WorldLayerManager : MonoBehaviour
{
    [SerializeField] private Camera worldCamera;
    [SerializeField] private WorldLayer[] layers = Array.Empty<WorldLayer>();
    [SerializeField] private int startingLevel;
    [SerializeField] private bool showLayerSelector = true;
    private float cameraDepthOffset;
    private bool initialized;
    public WorldLayer SelectedLayer { get; private set; }
    public WorldLayer[] Layers => (WorldLayer[])layers.Clone();
    public event Action<WorldLayer> SelectionChanged;

    public void Configure(Camera camera, WorldLayer[] environments)
    { if (initialized) throw new InvalidOperationException("Configure layers before initialization."); worldCamera = camera; layers = environments; }
    private void Start() => Initialize();
    public void Initialize()
    {
        if (initialized) return;
        if (worldCamera == null) worldCamera = Camera.main;
        if (worldCamera == null || layers.Length == 0)
        { Debug.LogError("Assign a camera and world layers to WorldLayerManager.", this); return; }
        for (int i = 0; i < layers.Length; i++)
        {
            if (layers[i] == null) throw new InvalidOperationException("Missing world layer.");
            for (int j = 0; j < i; j++)
            {
                if (layers[i].LevelId == layers[j].LevelId) throw new InvalidOperationException("World level identifiers must be unique.");
                if (layers[i].Physics == layers[j].Physics) throw new InvalidOperationException("Each world layer needs an independent physics context.");
                if (Mathf.Abs(layers[i].transform.position.z - layers[j].transform.position.z) <= worldCamera.farClipPlane)
                    throw new InvalidOperationException("World view depths must be separated by more than the camera far clip distance.");
            }
            layers[i].ViewSize = worldCamera.orthographicSize;
        }
        WorldLayer initial = Array.Find(layers, layer => layer.LevelId == startingLevel) ?? layers[0];
        cameraDepthOffset = worldCamera.transform.position.z - initial.transform.position.z;
        initial.ViewCenter = (Vector2)(worldCamera.transform.position - initial.transform.position);
        initialized = true;
        SelectLevel(initial.LevelId);
        if (showLayerSelector) gameObject.AddComponent<WorldLayerSelectorUI>().Build(this, layers);
    }

    public bool SelectLevel(int id)
    {
        if (!initialized) return false;
        WorldLayer next = Array.Find(layers, layer => layer.LevelId == id);
        if (next == null) return false;
        if (SelectedLayer != null)
        {
            SelectedLayer.ViewCenter = (Vector2)(worldCamera.transform.position - SelectedLayer.transform.position);
            SelectedLayer.ViewSize = worldCamera.orthographicSize;
        }
        SelectedLayer = next;
        Vector3 origin = next.transform.position;
        worldCamera.transform.position = new Vector3(origin.x + next.ViewCenter.x, origin.y + next.ViewCenter.y, origin.z + cameraDepthOffset);
        worldCamera.orthographicSize = next.ViewSize;
        worldCamera.backgroundColor = next.Background;
        SelectionChanged?.Invoke(next);
        return true;
    }

}
