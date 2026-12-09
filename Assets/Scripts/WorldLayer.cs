using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>A 2D environment with its own objects, sources and physics context.</summary>
[DefaultExecutionOrder(-3000), DisallowMultipleComponent]
public sealed class WorldLayer : MonoBehaviour
{
    [SerializeField] private int levelId;
    [SerializeField] private string displayName = "Surface";
    [SerializeField] private Color background = new Color(.13f, .18f, .3f);
    [SerializeField, Tooltip("Underground layers need independent 2D physics. Keep the existing surface in its default physics scene.")] private bool independentPhysics;
    private Scene ownedScene;
    private bool ownsScene;
    private Scene authorScene;
    public int LevelId => levelId;
    public string DisplayName => displayName;
    public Color Background => background;
    public PhysicsScene2D Physics => gameObject.scene.GetPhysicsScene2D();
    public Vector2 ViewCenter { get; set; }
    public float ViewSize { get; set; }
    public bool HasIndependentPhysics => ownsScene;

    public void Configure(int id, string label, Color color, bool isolated)
    { levelId = id; displayName = label; background = color; independentPhysics = isolated; if (Application.isPlaying) EnsurePhysicsContext(); }

    private void Awake() => EnsurePhysicsContext();
    private void EnsurePhysicsContext()
    {
        if (!independentPhysics || ownsScene) return;
        // Author containers together; Unity's independent physics worlds belong
        // to scenes, so move the complete underground root once at startup.
        if (transform.parent != null)
        { Debug.LogError("World layers must be scene roots for independent physics.", this); return; }
        authorScene = gameObject.scene;
        ownedScene = SceneManager.CreateScene("World " + levelId + " - " + displayName,
            new CreateSceneParameters(LocalPhysicsMode.Physics2D));
        SceneManager.MoveGameObjectToScene(gameObject, ownedScene);
        ownsScene = true;
        SceneManager.sceneUnloaded += AuthorSceneUnloaded;
        gameObject.AddComponent<WorldLayerSimulation>();
    }

    internal void Simulate(float dt)
    { if (ownsScene && ownedScene.IsValid() && ownedScene.isLoaded) Physics.Simulate(dt); }

    private void AuthorSceneUnloaded(Scene scene)
    { if (scene == authorScene) ReleasePhysicsContext(); }

    private void OnDestroy() => ReleasePhysicsContext();
    private void ReleasePhysicsContext()
    {
        SceneManager.sceneUnloaded -= AuthorSceneUnloaded;
        if (ownsScene && Application.isPlaying && ownedScene.IsValid() && ownedScene.isLoaded)
        { ownsScene = false; SceneManager.UnloadSceneAsync(ownedScene); }
    }
}
