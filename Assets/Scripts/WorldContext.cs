using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Explicit simulation/query scope. Unlayered scenes keep legacy behavior.</summary>
public static class WorldContext
{
    public static PhysicsScene2D Physics(Component observer) =>
        (observer != null ? observer.gameObject.scene : SceneManager.GetActiveScene()).GetPhysicsScene2D();

    public static bool Same(Component observer, Component candidate)
    {
        if (candidate == null) return false;
        if (observer == null) return candidate.gameObject.scene == SceneManager.GetActiveScene();
        return observer.gameObject.scene == candidate.gameObject.scene &&
            observer.GetComponentInParent<WorldLayer>() == candidate.GetComponentInParent<WorldLayer>();
    }

    public static T Find<T>(Component observer) where T : Component
    {
        var layer = observer.GetComponentInParent<WorldLayer>();
        if (layer != null) return layer.GetComponentInChildren<T>();
        foreach (var candidate in Object.FindObjectsByType<T>())
            if (Same(observer, candidate)) return candidate;
        return null;
    }
}
