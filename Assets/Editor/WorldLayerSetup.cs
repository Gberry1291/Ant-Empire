using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WorldLayerSetup
{
    [MenuItem("Ant Empire/World Layers/Configure Surface and Basement")]
    public static void ConfigureActiveScene()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var root in scene.GetRootGameObjects())
            if (root.GetComponent<WorldLayer>() != null)
            { Debug.Log("This scene already has world layers; edit the manager's layer list to add levels."); return; }
        Camera camera = Camera.main;
        if (camera == null || !camera.orthographic)
        { Debug.LogError("Configure an orthographic Main Camera before installing world layers."); return; }
        var roots = scene.GetRootGameObjects();
        Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Configure layered world");
        var surface = Create("Surface World").AddComponent<WorldLayer>();
        surface.Configure(0, "Surface", camera.backgroundColor, false);
        foreach (var root in roots)
        {
            bool light2D = false;
            foreach (var component in root.GetComponents<Component>()) if (component != null && component.GetType().Name == "Light2D") light2D = true;
            if (root.GetComponent<Camera>() != null || root.GetComponent<Light>() != null || light2D) continue;
            Undo.SetTransformParent(root.transform, surface.transform, "Keep surface objects together");
        }
        var basement = Create("Basement 1 World").AddComponent<WorldLayer>();basement.transform.position = Vector3.forward * 2048f;
        basement.Configure(-1, "Basement 1", new Color(.12f, .075f, .035f), true);
        var gridObject = Create("Basement Pheromone Grid");gridObject.transform.SetParent(basement.transform, false);gridObject.transform.localPosition = new Vector3(-60,-60,0);gridObject.AddComponent<PheromoneGrid>();
        var entranceObject = Create("Basement Nest Entrance (Inactive)");entranceObject.transform.SetParent(basement.transform, false);var underground = entranceObject.AddComponent<WorldPortalEndpoint>();
        var nest = surface.GetComponentInChildren<NestStorage>();
        WorldPortalEndpoint entrance = nest != null ? Undo.AddComponent<WorldPortalEndpoint>(nest.gameObject) : null;
        entrance?.Configure("nest-entrance", underground, false); underground.Configure("nest-entrance", entrance, true);
        var manager = Create("World Layer Manager").AddComponent<WorldLayerManager>();manager.Configure(camera, new[]{surface,basement});
        Undo.CollapseUndoOperations(group);EditorSceneManager.MarkSceneDirty(scene);Selection.activeGameObject = manager.gameObject;
    }
    static GameObject Create(string name){var obj=new GameObject(name);Undo.RegisterCreatedObjectUndo(obj,"Create world layer foundation");return obj;}
}
