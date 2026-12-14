using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class WorldLayerValidation
{
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance;
    static IEnumerator routine; static float deadline;
    static WorldLayerValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("WorldLayerValidation",true);EditorApplication.EnterPlaymode();}
    public static void Render(){SessionState.SetBool("WorldLayerCapture",true);Run();}
    static object Get(object o,string name)=>o.GetType().GetField(name,Flags).GetValue(o);
    static void Set(object o,string name,object value)=>o.GetType().GetField(name,Flags).SetValue(o,value);
    static object Call(object o,string name,params object[] args)=>o.GetType().GetMethod(name,Flags).Invoke(o,args);
    static void Require(bool valid,string message){if(!valid)throw new Exception(message);}
    static GameObject Child(WorldLayer layer,string name,Vector2 local)
    {var o=new GameObject("WorldTest "+name);o.transform.SetParent(layer.transform,false);o.transform.localPosition=new Vector3(local.x,local.y,0);return o;}
    static WorldLayer Layer(int id,bool isolated)
    {var o=new GameObject("WorldTest Layer "+id);o.transform.position=Vector3.forward*(-id*2048f);var layer=o.AddComponent<WorldLayer>();layer.Configure(id,"Layer "+id,id==0?Color.blue:new Color(.12f,.075f,.035f),isolated);return layer;}
    static PheromoneGrid Grid(WorldLayer layer)=>Child(layer,"Grid",new Vector2(-5,-5)).AddComponent<PheromoneGrid>();
    static AntMovement Ant(WorldLayer layer,Vector2 p)
    {
        var o=Child(layer,"Ant",p);o.layer=3;var a=o.AddComponent<AntMovement>();a.enabled=false;o.AddComponent<CircleCollider2D>().radius=.15f;o.GetComponent<CircleCollider2D>().isTrigger=true;
        Set(a,"maxDirectionErrorDegrees",0f);Set(a,"maxDistanceErrorFraction",0f);Set(a,"logVisionEvents",false);Set(a,"logFoodTrailDetection",false);a.zigZagAngle=0;Call(a,"Start");return a;
    }
    static Vector2 Pos(AntMovement a)=>a.GetComponent<Rigidbody2D>().position;
    static void Tick()
    {
        if(!Application.isPlaying)return;
        if(routine==null&&SessionState.GetBool("WorldLayerValidation",false))
        {SessionState.SetBool("WorldLayerValidation",false);routine=Tests();deadline=Time.realtimeSinceStartup+65;}
        if(routine==null)return;
        try{Require(Time.realtimeSinceStartup<deadline,"Layer test timed out");if(!routine.MoveNext()){routine=null;EditorApplication.Exit(0);}}
        catch(Exception e){Debug.LogException(e);routine=null;EditorApplication.Exit(1);}
    }
    static IEnumerator Tests()
    {
        var surface=Layer(0,false);var basement=Layer(-1,true);var deeper=Layer(-2,true);
        var surfaceGrid=Grid(surface);var basementGrid=Grid(basement);
        var surfaceNest=Child(surface,"Nest",Vector2.zero).AddComponent<NestStorage>();
        var basementNest=Child(basement,"Nest",Vector2.zero).AddComponent<NestStorage>();
        var foodObject=Child(basement,"Food",new Vector2(.5f,0));foodObject.AddComponent<FoodSource>();var food=foodObject.AddComponent<FoodScent>();foodObject.AddComponent<CircleCollider2D>().isTrigger=true;
        var wall=Child(basement,"Wall",new Vector2(.5f,0));wall.layer=6;wall.AddComponent<BoxCollider2D>().size=new Vector2(.1f,3);
        var landmark=Child(basement,"Landmark",Vector2.zero).AddComponent<Landmark>();
        var above=Ant(surface,Vector2.zero);var below=Ant(basement,Vector2.zero);Physics2D.SyncTransforms();
        Require(surface.Physics!=basement.Physics&&basement.Physics!=deeper.Physics,"Layers share physics world");
        Require(Get(above,"pheromoneGrid")==surfaceGrid&&Get(below,"pheromoneGrid")==basementGrid&&Get(above,"nestStorage")==surfaceNest&&Get(below,"nestStorage")==basementNest,"Ant startup bound another world's source/grid");
        object[] castA={Vector2.right,1f,null},castB={Vector2.right,1f,null};float freeA=(float)Call(above,"SenseObstacle",castA),freeB=(float)Call(below,"SenseObstacle",castB);
        Require(freeA>=1f&&freeB<.5f,"Obstacle queries leak or local casts ignore their world");Call(above,"GatherNearbyAnts",.1f,.15f);Require((int)Get(above,"nearbyAntCount")==0,"Cross-world ant avoidance");
        Call(above,"CheckForFoodScent");Call(below,"CheckForFoodScent");Require(Get(above,"currentState").ToString()!="FollowingScent"&&Get(below,"trackedFoodScent")==food,"Food tracking crossed worlds");
        Require(ActiveSniffSensor.FoodStrengthAt(Vector2.zero,above.GetComponent<Rigidbody2D>())==0&&ActiveSniffSensor.FoodStrengthAt(Vector2.zero,below.GetComponent<Rigidbody2D>())>0,"Active smell registry crosses worlds");
        Call(above,"UpdateVision");Require(Get(above,"visualTargetKind").ToString()=="None","Food vision sees underground food");Call(above,"UpdateLandmarkDetection");Require(((System.Collections.Generic.HashSet<Landmark>)Get(above,"detectedLandmarks")).Count==0,"Landmark memory sees another world");
        surfaceGrid.AddFoodTrailPheromone(Vector2.zero,.4f);Require(basementGrid.GetFoodTrailStrength(Vector2.zero)==0,"Pheromone grids shared");
        Debug.Log("WORLD LAYER CHECK PASS: coincident XY worlds isolate physics, peer avoidance, vision, food/active smell, landmarks, nest bindings and pheromones");

        var cameraObject=new GameObject("WorldTest Camera");cameraObject.tag="MainCamera";var camera=cameraObject.AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=8;camera.farClipPlane=100;camera.transform.position=new Vector3(0,0,-10);
        var manager=new GameObject("WorldTest Manager").AddComponent<WorldLayerManager>();manager.Configure(camera,new[]{surface,basement,deeper});manager.Initialize();
        Require(manager.SelectedLayer==surface&&manager.Layers.Length==3,"Default surface/additional level registration failed");
        Canvas.ForceUpdateCanvases();var navbar=manager.GetComponent<WorldLayerSelectorUI>();var bar=(RectTransform)manager.transform.Find("World Layer Selector/Navigation Bar");var corners=new Vector3[4];bar.GetWorldCorners(corners);
        Require(Mathf.Abs(corners[0].x)<.1f&&Mathf.Abs(corners[2].x-Screen.width)<.1f&&Mathf.Abs(corners[2].y-Screen.height)<.1f,"Navbar is not stretched across the top edge");
        Require(navbar.BlocksWorldInput(new Vector2(Screen.width*.5f,Screen.height-2))&&!navbar.BlocksWorldInput(new Vector2(Screen.width*.5f,corners[0].y-5)),"Navbar pointer shield bounds wrong");
        Require(manager.GetComponentInChildren<Canvas>().renderMode==RenderMode.ScreenSpaceOverlay&&manager.transform.Find("World Layer Selector/Navigation Bar/Game Title").GetComponent<UnityEngine.UI.Text>().text=="Ant Empire","Overlay navbar/title missing");
        Vector3 cornerBefore=corners[2];
        camera.transform.position=new Vector3(2,3,-10);camera.orthographicSize=7;manager.SelectLevel(-1);Require(manager.SelectedLayer==basement&&camera.transform.position.z>2000&&camera.backgroundColor==basement.Background,"Basement view not selected");
        Canvas.ForceUpdateCanvases();bar.GetWorldCorners(corners);Require(corners[2]==cornerBefore,"Camera movement/zoom moved the navbar");
        Debug.Log("WORLD LAYER CHECK PASS: full-width top overlay navbar, title, pointer shield and camera-independent position");
        var planes=GeometryUtility.CalculateFrustumPlanes(camera);Require(!GeometryUtility.TestPlanesAABB(planes,new Bounds(Vector3.zero,Vector3.one))&&GeometryUtility.TestPlanesAABB(planes,new Bounds(basement.transform.position,Vector3.one)),"Selected camera can render another depth");
        var buttons=manager.GetComponentsInChildren<UnityEngine.UI.Button>();Require(buttons.Length==3,"Layer buttons were not generated");
        UnityEngine.EventSystems.ExecuteEvents.Execute(buttons[2].gameObject,new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left},UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
        Require(manager.SelectedLayer==deeper,"Additional level button cannot be clicked");
#if ENABLE_INPUT_SYSTEM
        Require(UnityEngine.EventSystems.EventSystem.current.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>()!=null,"Selector is incompatible with Input System-only input");
#endif
        buttons[0].onClick.Invoke();Require(camera.transform.position==new Vector3(2,3,-10)&&camera.orthographicSize==7,"Surface pan/zoom lost");
        Debug.Log("WORLD LAYER CHECK PASS: default surface, generated layer list, basement/background/frustum, third-level support and restored surface view");

        var surfacePortal=surfaceNest.gameObject.AddComponent<WorldPortalEndpoint>();var basementPortal=Child(basement,"Entrance",Vector2.zero).AddComponent<WorldPortalEndpoint>();surfacePortal.Configure("nest",basementPortal,false);basementPortal.Configure("nest",surfacePortal,true);
        var originalScene=above.gameObject.scene;var originalMemory=above.LandmarkMemory;
        Require(surfacePortal.TryGetDestination(out var destination,out var local)&&destination==basement&&local==Vector2.zero,"Portal connection unresolved");
        Require(basementPortal.TryGetDestination(out destination,out local)&&destination==surface&&!surfacePortal.AutomaticTransferEnabled,"Portal not bidirectional or automatically transfers");
        Require(basementPortal.GetComponent<SpriteRenderer>()!=null,"No visible underground placeholder");manager.SelectLevel(-1);Require(above.gameObject.scene==originalScene&&ReferenceEquals(above.LandmarkMemory,originalMemory),"View/portal data transfers or recreates ant");
        Debug.Log("WORLD LAYER CHECK PASS: reciprocal explicit portals resolve local destination without transfer or persistent-memory replacement");

        var dynamicA=Child(surface,"Motion",Vector2.one*10).AddComponent<Rigidbody2D>();dynamicA.gravityScale=0;dynamicA.linearVelocity=Vector2.right;
        var dynamicB=Child(basement,"Motion",Vector2.one*10).AddComponent<Rigidbody2D>();dynamicB.gravityScale=0;dynamicB.linearVelocity=Vector2.right;
        var loaded=Ant(surface,new Vector2(3,0));Set(loaded,"currentState",Enum.Parse(Get(loaded,"currentState").GetType(),"ReturningToNest"));Set(loaded,"carriedFoodAmount",1f);Set(loaded,"homeVector",Vector2.left*3);Set(loaded,"currentDirection",Vector2.left);Set(loaded,"generalDirection",Vector2.left);
        above.GetComponent<Rigidbody2D>().position = new Vector2(-1.4f,0);
        Physics2D.SyncTransforms();
        loaded.enabled=true;above.enabled=true;Vector2 start=Pos(above);var boundGrid=Get(above,"pheromoneGrid");surfaceGrid.foodTrailEvaporationRate=.1f;surfaceGrid.AddFoodTrailPheromone(new Vector2(-2,-2),.5f);float ageStart=surfaceGrid.GetFoodTrailStrength(new Vector2(-2,-2));
        float until=Time.time+.4f;while(Time.time<until)yield return null;
        Require(dynamicA.position.x>10.15f&&dynamicB.position.x>10.15f,"Hidden/default or local physics simulation paused");
        Require(Mathf.Abs(dynamicA.position.x-dynamicB.position.x)<.05f,"A layer advances physics at a different or double simulation rate");
        Require(Vector2.Distance(Pos(above),start)>.1f&&loaded.CarriedFoodAmount==1&&surfaceGrid.GetFoodTrailStrength(new Vector2(3,0))>0,"Hidden surface ants stopped moving or depositing");
        Require(surfaceGrid.GetFoodTrailStrength(new Vector2(-2,-2))<ageStart,"Hidden evaporation paused");
        Vector2 continuing=Pos(loaded);manager.SelectLevel(0);Require(Pos(loaded)==continuing&&Get(above,"pheromoneGrid")==boundGrid&&ReferenceEquals(above.LandmarkMemory,originalMemory),"Switch reset state or simulation bindings");
        Debug.Log("WORLD LAYER CHECK PASS: both physics contexts advance, hidden surface ants move/deposit, hidden trail evaporates and switching resets nothing");

        var author=SceneManager.CreateScene("WorldTest Author");var extraObject=new GameObject("WorldTest Transient Layer");SceneManager.MoveGameObjectToScene(extraObject,author);var extra=extraObject.AddComponent<WorldLayer>();extra.Configure(-9,"Transient",Color.black,true);var owned=extra.gameObject.scene;
        var unloading=SceneManager.UnloadSceneAsync(author);while(!unloading.isDone)yield return null;
        until=Time.time+.5f;while(owned.IsValid()&&owned.isLoaded&&Time.time<until)yield return null;
        Require(!owned.IsValid()||!owned.isLoaded,"Private physics scene orphaned after author scene unload");Debug.Log("WORLD LAYER CHECK PASS: unloading an author scene also cleans up its owned underground simulation context");

        foreach(var o in UnityEngine.Object.FindObjectsByType<GameObject>())if(o.name.StartsWith("WorldTest"))UnityEngine.Object.Destroy(o);
        yield return null;yield return null;
        var operation=EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/SampleScene.unity",new LoadSceneParameters(LoadSceneMode.Additive));while(!operation.isDone)yield return null;yield return null;
        WorldLayerManager actual=null;foreach(var candidate in UnityEngine.Object.FindObjectsByType<WorldLayerManager>())if(candidate.name=="World Layer Manager")actual=candidate;
        Require(actual!=null&&actual.SelectedLayer!=null&&actual.SelectedLayer.LevelId==0,"Authored scene not configured/defaulted to surface");
        var authoredSurface=actual.SelectedLayer;Require(UnityEngine.Object.FindObjectsByType<AntMovement>().Length==4,"Saved workers missing");
        Require(authoredSurface.GetComponentInChildren<PheromoneGrid>().transform.position==new Vector3(-120,-120,0),"Original surface grid moved");
        Require(actual.SelectLevel(-1)&&actual.SelectedLayer.HasIndependentPhysics&&actual.SelectedLayer.GetComponentInChildren<WorldPortalEndpoint>()!=null,"Authored basement not isolated/connected");
        until=Time.time+3f;
        while(authoredSurface.GetComponentInChildren<AntMovement>()==null && Time.time<until)yield return null;
        var sourceAnt=authoredSurface.GetComponentInChildren<AntMovement>();
        Require(sourceAnt!=null && sourceAnt.Ascents>0,"No worker ascended from the saved basement");Vector2 before=Pos(sourceAnt);until=Time.time+.3f;while(Time.time<until)yield return null;
        Require(sourceAnt.isActiveAndEnabled&&Vector2.Distance(Pos(sourceAnt),before)>.01f,"Actual surface ants paused when basement displayed");actual.SelectLevel(0);
        Debug.Log("WORLD LAYER CHECK PASS: saved SampleScene loads with both levels, four underground workers and original grid; surface simulation continues under basement view");
        var saved = UnityEngine.Object.FindObjectsByType<AntMovement>();
        Time.captureDeltaTime=.02f;
        Time.timeScale=5;
        until=Time.time+45f;
        while(Time.time<until) yield return null;
        int delivered=0;
        foreach(var worker in saved)
        {
            delivered+=worker.Deliveries;
            Debug.Log("WORLD LAYER worker "+Pos(worker)+" "+worker.PortalStatus);
        }
        Require(delivered>=8,"Saved scene delivery loop stalled");
        Debug.Log($"WORLD LAYER CHECK PASS: {delivered} saved-scene deliveries in 45 s");
        Time.captureDeltaTime=0;
        Time.timeScale=1;
        if(SessionState.GetBool("WorldLayerCapture",false))
        {
            SessionState.SetBool("WorldLayerCapture",false);actual.SelectLevel(-1);yield return null;
            string imagePath=System.IO.Path.GetFullPath("../WorldLayers-Basement.png");
            var view=Camera.main;var ui=actual.GetComponentInChildren<Canvas>();ui.renderMode=RenderMode.ScreenSpaceCamera;ui.worldCamera=view;ui.planeDistance=1;
            var render=new RenderTexture(1280,720,24);view.targetTexture=render;Canvas.ForceUpdateCanvases();view.Render();RenderTexture.active=render;
            var capture=new Texture2D(1280,720,TextureFormat.RGB24,false);capture.ReadPixels(new Rect(0,0,1280,720),0,0);capture.Apply();System.IO.File.WriteAllBytes(imagePath,capture.EncodeToPNG());
            view.targetTexture=null;RenderTexture.active=null;ui.renderMode=RenderMode.ScreenSpaceOverlay;UnityEngine.Object.Destroy(capture);UnityEngine.Object.Destroy(render);
            Require(System.IO.File.Exists(imagePath),"Basement screenshot was not saved");Debug.Log("WORLD LAYER CAPTURE: "+imagePath);
        }
    }
}
