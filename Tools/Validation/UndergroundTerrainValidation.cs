using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

[InitializeOnLoad]
public static class UndergroundTerrainValidation
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static IEnumerator routine;static float deadline;
    static UndergroundTerrainValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("TerrainValidation",true);EditorApplication.EnterPlaymode();}
    public static void Render(){SessionState.SetBool("TerrainCapture",true);Run();}
    static void Set(object o,string name,object value)=>o.GetType().GetField(name,F).SetValue(o,value);
    static object Get(object o,string name)=>o.GetType().GetField(name,F).GetValue(o);
    static object Call(object o,string name,params object[] args)=>o.GetType().GetMethod(name,F).Invoke(o,args);
    static void Require(bool b,string m){if(!b)throw new Exception(m);}
    static WorldLayer Layer(int id,bool isolate)
    {var o=new GameObject("SoilTest Layer "+id);o.transform.position=Vector3.forward*(-id*2048);var l=o.AddComponent<WorldLayer>();l.Configure(id,id==0?"Surface":"Basement 1",id==0?Color.blue:new Color(.12f,.075f,.035f),isolate);return l;}
    static GameObject Child(WorldLayer layer,string name,Vector2 xy)
    {var o=new GameObject("SoilTest "+name);o.transform.SetParent(layer.transform,false);o.transform.localPosition=new Vector3(xy.x,xy.y,0);return o;}
    static int Overlap(WorldLayer layer,Vector2 p)
    {var filter=new ContactFilter2D();filter.SetLayerMask(1<<6);filter.useTriggers=false;return layer.Physics.OverlapCircle(p,.1f,filter,new Collider2D[8]);}
    static AntMovement Actor(WorldLayer layer,Vector2 p)
    {var a=Child(layer,"Probe Ant",p).AddComponent<AntMovement>();a.enabled=false;Set(a,"currentState",Enum.Parse(Get(a,"currentState").GetType(),"FollowingScent"));Set(a,"currentDirection",Vector2.right);return a;}
    static void Tick()
    {
        if(!Application.isPlaying)return;
        if(routine==null&&SessionState.GetBool("TerrainValidation",false)){SessionState.SetBool("TerrainValidation",false);routine=Tests();deadline=Time.realtimeSinceStartup+90;}
        if(routine==null)return;
        try{Require(Time.realtimeSinceStartup<deadline,"Terrain validation timed out");if(!routine.MoveNext()){routine=null;EditorApplication.Exit(0);}}catch(Exception e){routine=null;Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static IEnumerator Tests()
    {
        var data=new SoilTerrainData(16,16);Require(data.IsSolid(0,0)&&!data.IsExcavated(0,0),"Grid not solid initially");data.CreateEntranceChamber(8,8,4,4);
        Require(data.IsExcavated(8,8)&&data.IsProtected(8,8)&&!data.TryExcavate(8,8),"Entrance state/protection failed");
        Require(data.BordersOpenSpace(5,8)&&!data.BordersOpenSpace(0,0),"Frontier test incorrect");var neighbors=new SoilCellCoordinate[4];Require(data.GetNeighbors(0,0,neighbors)==2&&data.GetNeighbors(5,5,neighbors)==4&&data.GetNeighbors(-1,0,neighbors)==0,"Neighbor bounds incorrect");
        int changes=0;data.CellChanged+=(x,y)=>changes++;Require(data.TryExcavate(2,2)&&data.IsExcavated(2,2)&&!data.TryExcavate(2,2)&&!data.TryExcavate(-1,0)&&changes==1,"Logical edits not bounded/idempotent");
        Debug.Log("TERRAIN CHECK PASS: pure logical states, protected chamber, bounded/idempotent excavation, four-neighbor and frontier APIs");

        var surface=Layer(0,false);var basement=Layer(-1,true);var entrance=Child(basement,"Entrance",Vector2.zero);
        var terrainObject=Child(basement,"Terrain",Vector2.zero);terrainObject.SetActive(false);var terrain=terrainObject.AddComponent<UndergroundTerrain>();Set(terrain,"cellSize",.5f);Set(terrain,"initialChamberSize",new Vector2Int(6,6));Set(terrain,"width",20);Set(terrain,"height",20);Set(terrain,"gridOrigin",new Vector2(-5,-5));Set(terrain,"entrance",entrance.transform);terrainObject.SetActive(true);terrain.Initialize();
        Physics2D.SyncTransforms();Require(terrain.Data!=null&&terrain.Tilemap!=null,"Terrain did not initialize");int solids=0;
        for(int y=0;y<20;y++)for(int x=0;x<20;x++){if(terrain.Data.IsSolid(x,y))solids++;Require((terrain.Tilemap.GetTile(new Vector3Int(x,y,0))!=null)==terrain.Data.IsSolid(x,y),"Visual grid differs from logical data");}
        Require(solids==364&&terrainObject.GetComponentsInChildren<Transform>().Length==3&&terrainObject.GetComponentsInChildren<Rigidbody2D>().Length==1,"Unexpected cell objects/bodies or chamber size");
        Require(terrainObject.GetComponentInChildren<TilemapCollider2D>()!=null&&terrainObject.GetComponentInChildren<CompositeCollider2D>()!=null,"Merged Tilemap collision missing");
        Require(Overlap(basement,Vector2.zero)==0&&Overlap(basement,new Vector2(2.25f,.25f))>0,"Chamber not open or soil has no filled collision");
        foreach(var cell in new[]{Vector2Int.zero,new Vector2Int(19,19),new Vector2Int(10,10)})Require(terrain.WorldToCell(terrain.CellToWorldCenter(cell))==cell,"Coordinate round trip failed");
        Debug.Log("TERRAIN CHECK PASS: soil Tilemap mirrors 400-cell data with 36-cell chamber; one static body/composite and correct coordinate mapping");

        Vector2Int edit=new Vector2Int(14,10);int revision=terrain.CollisionRevision;Require(terrain.TryExcavate(edit),"Excavate API failed");Physics2D.SyncTransforms();
        Require(terrain.IsExcavated(edit)&&terrain.Tilemap.GetTile(new Vector3Int(edit.x,edit.y,0))==null&&Overlap(basement,terrain.CellToWorldCenter(edit))==0,"Excavation did not update tile and collision immediately");
        Require(Overlap(basement,new Vector2(2.75f,.25f))>0&&terrain.CollisionRevision==revision+1,"Edit removed neighbor collision or unnecessarily repeated update");
        Require(!terrain.TryExcavate(edit)&&!terrain.TryExcavate(new Vector2Int(-1,0))&&terrain.CollisionRevision==revision+1,"Invalid edit updated geometry");
        Debug.Log("TERRAIN CHECK PASS: individual excavation immediately removes its tile/collider, retains neighbor soil, and skips invalid/repeated rebuilds");

        for(int x=13;x<=17;x++)terrain.TryExcavate(new Vector2Int(x,10));Physics2D.SyncTransforms();var below=Actor(basement,new Vector2(.25f,.25f));
        object[] cast={Vector2.right,3.4f,null};Require((float)Call(below,"SenseObstacle",cast)>=3.399f,"One-cell tunnel blocks existing swept ant footprint");Call(below,"CommitAntAwareMovement",Vector2.right,3.4f);
        var b=below.GetComponent<Rigidbody2D>();Require(b.position.x>3.5f,"Kinematic ant could not traverse excavated corridor");float beforeY=b.position.y;Call(below,"CommitAntAwareMovement",Vector2.up,1f);Require(b.position.y-beforeY<.2f,"Remaining soil did not block kinematic ant");
        var above=Actor(surface,new Vector2(2.75f,.25f));object[] surfaceCast={Vector2.right,1f,null};Require((float)Call(above,"SenseObstacle",surfaceCast)>=1&&Overlap(surface,new Vector2(2.75f,.25f))==0,"Basement terrain affects surface queries");
        Debug.Log("TERRAIN CHECK PASS: existing kinematic movement traverses a .5-unit tunnel, stops at solid soil and surface physics remains isolated");

        var camObject=new GameObject("SoilTest Camera");camObject.tag="MainCamera";var camera=camObject.AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=8;camera.farClipPlane=100;camera.transform.position=new Vector3(0,0,-10);
        var manager=new GameObject("SoilTest Manager").AddComponent<WorldLayerManager>();manager.Configure(camera,new[]{surface,basement});manager.Initialize();var tool=terrainObject.AddComponent<ManualExcavationTool>();Set(tool,"layerManager",manager);Set(tool,"viewCamera",camera);
        Vector2Int clickCell=new Vector2Int(16,13);Vector2 screen=camera.WorldToScreenPoint(terrain.CellToWorldCenter(clickCell));Require(!tool.TryExcavateScreen(screen)&&terrain.IsSolid(clickCell),"Surface view excavated underground");
        manager.SelectLevel(-1);Canvas.ForceUpdateCanvases();screen=camera.WorldToScreenPoint(terrain.CellToWorldCenter(clickCell));
        int oldRevision=terrain.CollisionRevision;Require(!tool.TryExcavateScreen(new Vector2(Screen.width-2,Screen.height-2))&&terrain.CollisionRevision==oldRevision,"Navbar click excavated terrain");
        Require(!tool.TryExcavateScreen(camera.WorldToScreenPoint(terrain.CellToWorldCenter(new Vector2Int(10,10))))&&terrain.Data.IsProtected(10,10),"Protected entrance accepted excavation");
        Require(!tool.TryExcavateScreen(camera.WorldToScreenPoint(new Vector3(6,0,2048))),"Outside-grid click excavated terrain");
        var overlay=new GameObject("SoilTest Other UI",typeof(RectTransform),typeof(Canvas),typeof(UnityEngine.UI.GraphicRaycaster));overlay.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;overlay.GetComponent<Canvas>().sortingOrder=2000;
        var image=new GameObject("Block Click",typeof(RectTransform),typeof(Image));image.transform.SetParent(overlay.transform,false);var rect=(RectTransform)image.transform;rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);rect.sizeDelta=new Vector2(100,100);rect.anchoredPosition=screen-new Vector2(Screen.width*.5f,Screen.height*.5f);yield return null;Canvas.ForceUpdateCanvases();
        Require(!tool.TryExcavateScreen(screen)&&terrain.IsSolid(clickCell),"Other UI allowed excavation through it");UnityEngine.Object.DestroyImmediate(overlay);
        Set(tool,"enableManualExcavation",false);Require(!tool.TryExcavateScreen(screen),"Disabled tool excavated");Set(tool,"enableManualExcavation",true);
        Require(tool.TryExcavateScreen(screen)&&terrain.IsExcavated(clickCell),"Valid soil click did not excavate");var originalData=terrain.Data;var originalMap=terrain.Tilemap;
        manager.SelectLevel(0);Require(!tool.TryExcavateScreen(screen),"Surface selection did not disable excavation");manager.SelectLevel(-1);
        Require(ReferenceEquals(originalData,terrain.Data)&&terrain.Tilemap==originalMap&&terrain.IsExcavated(clickCell),"Switch reset terrain state");
        Debug.Log("TERRAIN CHECK PASS: manual click edit, protected/outside/surface/disabled gating, navbar and other UI shielding, persistent edits on layer switching");

        var custom=ScriptableObject.CreateInstance<Tile>();custom.sprite=terrain.Tilemap.GetSprite(new Vector3Int(0,0,0));custom.colliderType=Tile.ColliderType.None;
        var customObject=Child(basement,"Custom Art Terrain",new Vector2(20,0));customObject.SetActive(false);var customTerrain=customObject.AddComponent<UndergroundTerrain>();Set(customTerrain,"cellSize",.5f);Set(customTerrain,"width",8);Set(customTerrain,"height",8);Set(customTerrain,"gridOrigin",new Vector2(-2,-2));Set(customTerrain,"initialChamberSize",new Vector2Int(2,2));Set(customTerrain,"soilTile",custom);customObject.SetActive(true);customTerrain.Initialize();Physics2D.SyncTransforms();
        Require(Overlap(basement,new Vector2(21.25f,.25f))>0&&customTerrain.Tilemap.GetColliderType(new Vector3Int(6,4,0))==Tile.ColliderType.Grid&&custom.colliderType==Tile.ColliderType.None,"Custom art disabled solid collisions or asset was modified");
        Debug.Log("TERRAIN CHECK PASS: solid-cell physics remains authoritative even with a custom non-colliding art tile, without modifying its asset");UnityEngine.Object.Destroy(custom);

        foreach(var o in UnityEngine.Object.FindObjectsByType<GameObject>())if(o.name.StartsWith("SoilTest"))UnityEngine.Object.Destroy(o);yield return null;yield return null;
        var loading=EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/SampleScene.unity",new LoadSceneParameters(LoadSceneMode.Additive));while(!loading.isDone)yield return null;yield return null;
        WorldLayerManager actual=null;foreach(var m in UnityEngine.Object.FindObjectsByType<WorldLayerManager>())if(m.name=="World Layer Manager")actual=m;
        Require(actual!=null&&actual.SelectedLayer.LevelId==0,"Configured game no longer starts on surface");actual.SelectLevel(-1);var world=actual.SelectedLayer;var authored=world.GetComponentInChildren<UndergroundTerrain>();Require(authored!=null&&authored.Data.Width==384&&authored.Data.Height==384,"Authored basement missing soil");
        Require(authored.Data.IsExcavated(192,192)&&authored.Data.IsProtected(192,192)&&authored.Data.IsSolid(220,192),"Authored chamber/rest not initialized correctly");
        var source=world.GetComponentInChildren<AntMovement>();Require(source!=null,"Configured basement test ant missing");actual.SelectLevel(0);Vector2 p=source.GetComponent<Rigidbody2D>().position;float until=Time.time+.3f;while(Time.time<until)yield return null;
        Require(Vector2.Distance(p,source.GetComponent<Rigidbody2D>().position)>.01f,"Hidden basement simulation stopped under surface view");
        Debug.Log("TERRAIN CHECK PASS: configured SampleScene fills Basement 1 with fine soil/chamber and hidden basement ant continues simulation");
        if(SessionState.GetBool("TerrainCapture",false))
        {
            SessionState.SetBool("TerrainCapture",false);var editCell=authored.WorldToCell(new Vector2(1.5f,.125f));for(int x=editCell.x;x<editCell.x+24;x++)authored.TryExcavate(new Vector2Int(x,editCell.y));yield return null;
            var view=Camera.main;var canvas=actual.GetComponentInChildren<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=view;canvas.planeDistance=1;
            var render=new RenderTexture(1280,720,24);view.targetTexture=render;Canvas.ForceUpdateCanvases();view.Render();RenderTexture.active=render;
            var capture=new Texture2D(1280,720,TextureFormat.RGB24,false);capture.ReadPixels(new Rect(0,0,1280,720),0,0);capture.Apply();string path=System.IO.Path.GetFullPath("../UndergroundTerrain.png");System.IO.File.WriteAllBytes(path,capture.EncodeToPNG());
            view.targetTexture=null;RenderTexture.active=null;canvas.renderMode=RenderMode.ScreenSpaceOverlay;UnityEngine.Object.Destroy(capture);UnityEngine.Object.Destroy(render);Debug.Log("TERRAIN CAPTURE: "+path);
        }
    }
}
