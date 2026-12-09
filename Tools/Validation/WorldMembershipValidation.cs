using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
[InitializeOnLoad]
public static class WorldMembershipValidation
{
    static IEnumerator routine;
    static WorldMembershipValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("WorldMembershipValidation",true);EditorApplication.EnterPlaymode();}
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static WorldLayer Layer(int id,bool isolated){var o=new GameObject("MemberTest World "+id);o.transform.position=Vector3.forward*(-id*2048);var l=o.AddComponent<WorldLayer>();l.Configure(id,"Level "+id,Color.black,isolated);return l;}
    static bool InView(Camera c,Transform t)=>GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(c),new Bounds(t.position,Vector3.one*.2f));
    static void Tick()
    {
        if(!Application.isPlaying)return;
        if(routine==null&&SessionState.GetBool("WorldMembershipValidation",false)){SessionState.SetBool("WorldMembershipValidation",false);routine=Tests();}
        if(routine==null)return;
        try{if(!routine.MoveNext()){routine=null;EditorApplication.Exit(0);}}catch(Exception e){Debug.LogException(e);routine=null;EditorApplication.Exit(1);}
    }
    static IEnumerator Tests()
    {
        var surface=Layer(0,false);var basement=Layer(-1,true);
        var antObject=new GameObject("MemberTest Ant");antObject.transform.position=new Vector3(.7f,-.95f,0);var ant=antObject.AddComponent<AntMovement>();ant.enabled=false;
        var renderer=antObject.AddComponent<SpriteRenderer>();renderer.sortingOrder=100;int sortingLayer=renderer.sortingLayerID;int unityLayer=antObject.layer;
        var member=antObject.GetComponent<WorldLayerMember>();Require(member!=null,"Ant missing automatic membership");var body=antObject.GetComponent<Rigidbody2D>();Vector2 xy=body.position;var memory=ant.LandmarkMemory;
        antObject.transform.SetParent(basement.transform,true);
        Require(member.Layer==basement&&Mathf.Abs(antObject.transform.position.z-2048)<.001f&&Mathf.Abs(antObject.transform.localPosition.z)<.001f,"Reparent retained surface render plane");
        Require(body.position==xy&&renderer.sortingOrder==100&&renderer.sortingLayerID==sortingLayer&&antObject.layer==unityLayer,"Render synchronization changed XY or renderer/physics layers");
        Require(antObject.scene==basement.gameObject.scene&&WorldContext.Physics(ant)==basement.Physics,"Hierarchy membership did not move actor physics context");
        Debug.Log("MEMBERSHIP CHECK PASS: preserved-world-position hierarchy reparent automatically synchronizes render depth without changing XY, sorting or collision layers");

        var cameraObject=new GameObject("MemberTest Camera");var camera=cameraObject.AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=5;camera.farClipPlane=1000;camera.transform.position=new Vector3(0,0,-10);
        var manager=new GameObject("MemberTest Manager").AddComponent<WorldLayerManager>();manager.Configure(camera,new[]{surface,basement});manager.Initialize();Require(!InView(camera,antObject.transform),"Basement actor visible through surface camera");manager.SelectLevel(-1);Require(InView(camera,antObject.transform),"Basement camera excludes its actor");
        var renderChild=new GameObject("MemberTest Child Sprite");renderChild.transform.SetParent(antObject.transform,false);renderChild.transform.localPosition=new Vector3(.05f,0,-.02f);
        antObject.transform.SetParent(surface.transform,true);Require(member.Layer==surface&&Mathf.Abs(antObject.transform.position.z)<.001f&&!InView(camera,antObject.transform),"Return to surface failed render membership");manager.SelectLevel(0);Require(InView(camera,antObject.transform)&&Mathf.Abs(renderChild.transform.localPosition.z+.02f)<.0001f&&ReferenceEquals(ant.LandmarkMemory,memory),"Reparent reset persistent data or sprite offsets");
        Debug.Log("MEMBERSHIP CHECK PASS: both camera views exclude foreign actors; reverse reparent preserves persistent memory and child sprite offsets");

        antObject.transform.SetParent(basement.transform,true);var pos=body.position;body.position=pos+Vector2.right*.2f;Require(Mathf.Abs(antObject.transform.position.z-2048)<.001f,"2D body movement lost world depth");
        var legacy=new GameObject("MemberTest Unlayered");legacy.transform.position=new Vector3(3,4,7);legacy.AddComponent<WorldLayerMember>();Require(legacy.transform.position==new Vector3(3,4,7),"Unlayered objects changed");
        Debug.Log("MEMBERSHIP CHECK PASS: kinematic XY movement retains correct depth and unlayered objects keep legacy transforms");

        foreach(var o in UnityEngine.Object.FindObjectsByType<GameObject>())if(o.name.StartsWith("MemberTest"))UnityEngine.Object.Destroy(o);yield return null;yield return null;
        var loading=EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/SampleScene.unity",new LoadSceneParameters(LoadSceneMode.Additive));while(!loading.isDone)yield return null;yield return null;
        WorldLayerManager actual=null;foreach(var candidate in UnityEngine.Object.FindObjectsByType<WorldLayerManager>())if(candidate.name=="World Layer Manager")actual=candidate;
        Require(actual!=null,"Saved scene missing manager");WorldLayer underground=null;foreach(var l in actual.Layers)if(l.LevelId==-1)underground=l;
        var actors=underground.GetComponentsInChildren<AntMovement>();Require(actors.Length>0,"Saved basement test actor missing");var testAnt=actors[0];
        Require(testAnt.GetComponent<WorldLayerMember>()!=null&&Mathf.Abs(testAnt.transform.position.z-underground.transform.position.z)<.001f,"Saved test ant not on its world's plane");
        actual.SelectLevel(0);Require(!InView(Camera.main,testAnt.transform),"Saved basement actor appears on Surface");actual.SelectLevel(-1);Require(InView(Camera.main,testAnt.transform),"Saved basement actor hidden in Basement 1");
        Debug.Log("MEMBERSHIP CHECK PASS: actual saved basement test ant is visible only in its assigned world");
    }
}
