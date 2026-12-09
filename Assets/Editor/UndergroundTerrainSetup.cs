using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class UndergroundTerrainSetup
{
    [MenuItem("Ant Empire/Terrain/Add Soil To Selected Underground World")]
    public static void AddToSelectedWorld()
    {
        var world = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<WorldLayer>() : null;
        if (world == null || world.LevelId >= 0) { Debug.LogError("Select an underground WorldLayer container first.");return; }
        var existing = world.GetComponentInChildren<UndergroundTerrain>();
        if (existing != null) { Selection.activeGameObject = existing.gameObject;return; }
        var obj = new GameObject("Basement Terrain");Undo.RegisterCreatedObjectUndo(obj,"Add underground soil");obj.transform.SetParent(world.transform,false);
        var terrain = Undo.AddComponent<UndergroundTerrain>(obj);
        var endpoint = world.GetComponentInChildren<WorldPortalEndpoint>();
        if (endpoint != null) { var data = new SerializedObject(terrain);data.FindProperty("entrance").objectReferenceValue=endpoint.transform;data.ApplyModifiedProperties(); }
        Undo.AddComponent<ManualExcavationTool>(obj);EditorSceneManager.MarkSceneDirty(world.gameObject.scene);Selection.activeGameObject=obj;
    }
    [MenuItem("Ant Empire/Terrain/Add Soil To Selected Underground World",true)]
    static bool CanAdd()=>!EditorApplication.isPlayingOrWillChangePlaymode&&Selection.activeGameObject!=null;
}
