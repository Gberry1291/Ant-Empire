using UnityEngine;

/// <summary>One end of a reciprocal connection.</summary>
[DisallowMultipleComponent]
public sealed partial class WorldPortalEndpoint : MonoBehaviour
{
    [SerializeField] private string portalId = "nest-entrance";
    [SerializeField] private WorldPortalEndpoint connectedEndpoint;
    [SerializeField] private bool entrancePlaceholder;
    private Texture2D markerTexture;
    private Sprite markerSprite;
    private Material markerMaterial;
    private GUIStyle labelStyle;
    public string PortalId => portalId;
    public WorldLayer Layer => GetComponentInParent<WorldLayer>();
    public WorldPortalEndpoint ConnectedEndpoint => connectedEndpoint;
    public bool AutomaticTransferEnabled => false;
    public bool TryGetDestination(out WorldLayer layer, out Vector2 localPosition)
    {
        layer = connectedEndpoint != null ? connectedEndpoint.Layer : null;
        localPosition = layer != null ? (Vector2)layer.transform.InverseTransformPoint(connectedEndpoint.transform.position) : Vector2.zero;
        return layer != null && layer != Layer && connectedEndpoint.connectedEndpoint == this;
    }
    public void Configure(string id, WorldPortalEndpoint other, bool placeholder)
    { portalId = id; connectedEndpoint = other; entrancePlaceholder = placeholder; if (Application.isPlaying) EnsureMarker(); }
    private void Awake()
    {
        Solid("Entrance interior", Center, radius);
        EnsureMarker();
    }
    private void EnsureMarker()
    {
        if (markerSprite != null) return;
        markerTexture = new Texture2D(48, 48, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var pixels = new Color[48 * 48];
        for (int y = 0; y < 48; y++) for (int x = 0; x < 48; x++)
        {
            float r = new Vector2(x - 23.5f, y - 23.5f).magnitude;
            pixels[x + y * 48] = r > 23 ? Color.clear : r > 18 ? new Color(.86f, .58f, .23f) : new Color(.055f, .033f, .018f);
        }
        markerTexture.SetPixels(pixels); markerTexture.Apply();
        markerSprite = Sprite.Create(markerTexture, new Rect(0, 0, 48, 48), Vector2.one * .5f, 23f / radius);
        if (!TryGetComponent<SpriteRenderer>(out var renderer))
            renderer = gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = markerSprite;
        Shader unlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (unlit != null) { markerMaterial = new Material(unlit); renderer.sharedMaterial = markerMaterial; }
        renderer.sortingOrder = 5;
    }
    private void OnGUI()
    {
        if (!entrancePlaceholder || Camera.main == null) return;
        Camera camera = Camera.main;
        Vector3 view = camera.WorldToViewportPoint(transform.position);
        if (view.z < camera.nearClipPlane || view.z > camera.farClipPlane || view.x < 0 || view.x > 1 || view.y < 0 || view.y > 1) return;
        if (labelStyle == null) labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter };
        GUI.Label(new Rect(view.x * Screen.width - 130, (1 - view.y) * Screen.height + 26, 260, 45), "Nest entrance", labelStyle);
    }
    private void OnDestroy()
    { if (markerMaterial != null) Destroy(markerMaterial); if (markerSprite != null) Destroy(markerSprite); if (markerTexture != null) Destroy(markerTexture); }
    private void OnDrawGizmos()
    {
        if (!showPortalGizmos) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.DrawWireSphere(transform.position, radius + interactionWidth + .175f);
        Gizmos.color = Color.cyan;
        foreach (var t in incoming)
        {
            Gizmos.DrawWireSphere(t.claim.transform.position, t.ant.PortalRadius);
            Gizmos.DrawLine(transform.position, t.claim.transform.position);
        }
    }
}
