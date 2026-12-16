using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class ShortRangeVisionValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static ShortRangeVisionValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("ShortRangeVisionValidation",true);EditorApplication.EnterPlaymode();}
    static void Set(object target,string key,object value)=>target.GetType().GetField(key,Flags).SetValue(target,value);
    static object Get(object target,string key)=>target.GetType().GetField(key,Flags).GetValue(target);
    static object Call(object target,string key,params object[] args)=>target.GetType().GetMethod(key,Flags).Invoke(target,args);
    static void Require(bool valid,string message){if(!valid)throw new Exception(message);}
    static void State(AntMovement ant,string state)=>Set(ant,"currentState",Enum.Parse(Get(ant,"currentState").GetType(),state));
    static Vector2 Pos(AntMovement ant)=>ant.GetComponent<Rigidbody2D>().position;
    static AntMovement Ant(string state="FollowingScent",Vector2 position=default)
    {
        var ant=new GameObject("VisionTestAnt").AddComponent<AntMovement>();ant.gameObject.layer=3;ant.enabled=false;
        ant.GetComponent<Rigidbody2D>().position=position;State(ant,state);
        Set(ant,"currentDirection",Vector2.right);Set(ant,"generalDirection",Vector2.right);Set(ant,"homeVector",-position);
        Set(ant,"maxDirectionErrorDegrees",0f);Set(ant,"maxDistanceErrorFraction",0f);Set(ant,"logVisionEvents",false);Set(ant,"logFoodTrailDetection",false);
        return ant;
    }
    static FoodSource Food(Vector2 point,float radius=.2f)
    {
        var obj=new GameObject("VisionTestFood");obj.transform.position=point;
        var source=obj.AddComponent<FoodSource>();Set(source,"collectionTime",0f);
        var collider=obj.AddComponent<CircleCollider2D>();collider.radius=radius;collider.isTrigger=true;return source;
    }
    static GameObject Wall(Vector2 point,Vector2 size,bool trigger=false)
    {
        var obj=new GameObject("VisionTestWall");obj.layer=6;obj.transform.position=point;
        var collider=obj.AddComponent<BoxCollider2D>();collider.size=size;collider.isTrigger=trigger;return obj;
    }
    static void Sense(AntMovement ant){Physics2D.SyncTransforms();Set(ant,"visionCheckTimer",0f);Call(ant,"UpdateVision");}
    static void Step(AntMovement ant){Call(ant,"FixedUpdate");Physics2D.SyncTransforms();}
    static void Clear()
    {
        foreach(var obj in UnityEngine.Object.FindObjectsByType<GameObject>())if(obj.name.StartsWith("VisionTest"))UnityEngine.Object.DestroyImmediate(obj);
        Physics2D.SyncTransforms();
    }
    static void Tick()
    {
        if(!Application.isPlaying||!SessionState.GetBool("ShortRangeVisionValidation",false))return;
        SessionState.SetBool("ShortRangeVisionValidation",false);
        try
        {
            var food=Food(Vector2.right);var ant=Ant();var wall=Wall(new Vector2(.5f,0),new Vector2(.1f,2));
            Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="None"&&(Vector2)Get(ant,"visibleTargetPoint")==Vector2.zero,"Food visible through solid stick");
            wall.transform.position=Vector2.up*3;Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="Food","Unoccluded food not seen independently of scent");
            Set(ant,"lastScentStrength",100f);Set(ant,"scentCheckTimer",100f);
            Vector2 oldHeading=(Vector2)Get(ant,"generalDirection");Step(ant);
            Require((bool)Get(ant,"visualNavigationActive")&&Pos(ant).x>0&&(Vector2)Get(ant,"generalDirection")==oldHeading&&(float)Get(ant,"scentCheckTimer")==100f,"Visual navigation did not suspend scent comparisons");
            wall.transform.position=new Vector2(.5f,0);Sense(ant);
            Require(!(bool)Get(ant,"visualNavigationActive")&&(Vector2)Get(ant,"visibleTargetPoint")==Vector2.zero&&(float)Get(ant,"scentCheckTimer")==0f,"Occlusion loss retained precise point or stale baseline");
            Require(Get(ant,"currentState").ToString()=="Exploring","Invalid prior scent navigation did not use exploration fallback");
            Debug.Log("VISION CHECK PASS: occlusion, scent-independent acquisition, direct movement and baseline/fallback on loss");Clear();

            food=Food(Vector2.right);ant=Ant();wall=Wall(new Vector2(.5f,0),new Vector2(.1f,2),true);
            Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="Food","Scent trigger blocked vision");
            UnityEngine.Object.DestroyImmediate(wall);var other=Ant("Collecting",new Vector2(.5f,0));other.gameObject.layer=6;other.gameObject.AddComponent<CircleCollider2D>().radius=.2f;
            Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="Food","Another ant blocked vision");
            food.enabled=false;Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="None","Invalid food retained as visible target");
            Debug.Log("VISION CHECK PASS: triggers/ants ignored as blockers and unavailable food rejected");Clear();

            ant=Ant();for(int i=0;i<65;i++){var neighbor=Ant("Collecting",new Vector2(.3f,0));var c=neighbor.gameObject.AddComponent<CircleCollider2D>();c.radius=.05f;c.isTrigger=true;}
            food=Food(Vector2.right);Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="Food","Ant crowd saturated food candidate query");
            Debug.Log("VISION CHECK PASS: Ant-layer crowd does not consume food target candidate buffer");Clear();

            var obj=new GameObject("VisionTestFood");obj.transform.position=new Vector2(2,0);food=obj.AddComponent<FoodSource>();var box=obj.AddComponent<BoxCollider2D>();box.size=new Vector2(1,2);box.isTrigger=true;
            wall=Wall(new Vector2(.5f,0),new Vector2(.1f,.15f));ant=Ant();Set(ant,"visionRadius",3f);Sense(ant);
            Require(Get(ant,"visualTargetKind").ToString()=="Food"&&Mathf.Abs(((Vector2)Get(ant,"visibleTargetPoint")).y)>.1f,"Partially visible target not detected");
            Debug.Log("VISION CHECK PASS: alternate visible target part around partial occlusion");Clear();

            ant=Ant();Set(ant,"visionRadius",1f);food=Food(new Vector2(1.05f,0),.1f);Sense(ant);
            Require(Get(ant,"visualTargetKind").ToString()=="None","Inner acquisition hysteresis absent");
            food.transform.position=new Vector2(.95f,0);Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="Food","Inner-range acquisition failed");
            food.transform.position=new Vector2(1.05f,0);Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="Food","Visible target not retained in outer shell");
            food.transform.position=new Vector2(1.2f,0);Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="None","Out-of-radius target retained");
            Debug.Log("VISION CHECK PASS: acquisition/retention hysteresis stays within radius");Clear();

            ant=Ant();Set(ant,"currentDirection",Vector2.left);Set(ant,"generalDirection",Vector2.left);food=Food(Vector2.right);Sense(ant);
            Require(Get(ant,"visualTargetKind").ToString()=="Food","360-degree vision missed food behind heading");Call(ant,"TryNavigateVisually");
            Require(Pos(ant)==Vector2.zero,"Visual turn walked away from a target behind the ant");
            ant=Ant();ant.speed=1000;Sense(ant);Call(ant,"TryNavigateVisually");Require(Pos(ant).x<=.8001f,"Fast visual approach overshot visible target point");
            Debug.Log("VISION CHECK PASS: 360-degree acquisition and high-speed target-step cap");Clear();

            foreach(string mode in new[]{"Exploring","PersistentSearch","SearchingForUnexplored","FollowingScent","FollowingFoodTrail","ReturningToFood"})
            {
                ant=Ant(mode);food=Food(Vector2.right);Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="Food","Food task lacks vision: "+mode);Clear();
            }
            foreach(string mode in new[]{"ReturningToNest","FollowingNestScent","ShouldBeHome","AtNest","Resting","Collecting"})
            {
                ant=Ant(mode);Set(ant,"carriedFoodAmount",1f);food=Food(Vector2.right);Sense(ant);
                Require(Get(ant,"visualTargetKind").ToString()!="Food","Unrelated or loaded task pursued food: "+mode);Clear();
            }
            ant=Ant("Exploring");food=Food(Vector2.right);Set(ant,"foodApproachSuppressedUntil",Time.time+5f);Sense(ant);
            Require(Get(ant,"visualTargetKind").ToString()=="None","Vision bypassed existing failed-food-approach suppression");Clear();
            Debug.Log("VISION CHECK PASS: task relevance, loaded-ant exclusion and existing failed-approach policy");

            ant=Ant("FollowingFoodTrail");food=Food(Vector2.right);
            Set(ant,"trailPhase",Enum.Parse(Get(ant,"trailPhase").GetType(),"Traveling"));Set(ant,"trailJoined",true);Set(ant,"trailHeading",Vector2.up);Set(ant,"rememberedFoodDestination",new Vector2(9,4));
            Sense(ant);Call(ant,"TryNavigateVisually");
            Require(Get(ant,"currentState").ToString()=="FollowingFoodTrail"&&(Vector2)Get(ant,"trailHeading")==Vector2.up&&(Vector2)Get(ant,"rememberedFoodDestination")==new Vector2(9,4),"Visual navigation overwrote trail/destination memory");
            food.transform.position=Vector2.right*10;Sense(ant);Require(!(bool)Get(ant,"visualNavigationActive")&&(float)Get(ant,"trailSteeringTimer")==0,"Lost trail target did not request local resampling");
            Debug.Log("VISION CHECK PASS: trail behavior preserved and resampled on visual loss");Clear();

            ant=Ant();food=Food(Vector2.right,.05f);wall=Wall(new Vector2(.5f,.18f),new Vector2(.2f,.1f));
            Set(ant,"isFollowingBorder",true);Set(ant,"borderHeading",Vector2.right);Set(ant,"borderSide",1);Set(ant,"borderDistance",1f);
            Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="Food","Clear sight ray unexpectedly occluded");Call(ant,"TryNavigateVisually");
            Require((bool)Get(ant,"isFollowingBorder"),"Vision ended border despite blocked footprint");
            wall.transform.position=Vector2.up*3;Sense(ant);Call(ant,"TryNavigateVisually");
            Require(!(bool)Get(ant,"isFollowingBorder")&&(string)Get(ant,"lastDetourResult")=="Visible target route clear","Clear visual route failed border exit");
            Debug.Log("VISION CHECK PASS: border exit requires body clearance rather than line of sight alone");Clear();

            ant=Ant();Set(ant,"visionRadius",4f);food=Food(Vector2.right*3,.05f);wall=Wall(new Vector2(2,.18f),new Vector2(.2f,.1f));
            Set(ant,"isFollowingBorder",true);Set(ant,"borderHeading",Vector2.right);Set(ant,"borderSide",1);Set(ant,"borderDistance",1f);
            Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="Food","Longer-range sight ray unexpectedly blocked");Call(ant,"TryNavigateVisually");
            Require((bool)Get(ant,"isFollowingBorder"),"Visual exit checked only short lookahead instead of full body corridor");
            Debug.Log("VISION CHECK PASS: increased vision radius still requires full target-route body clearance");Clear();

            ant=Ant("FollowingScent");food=Food(new Vector2(1.2f,0));var scent=food.gameObject.AddComponent<FoodScent>();scent.scentRadius=5;Set(ant,"trackedFoodScent",scent);
            ant.gameObject.AddComponent<CircleCollider2D>().radius=.15f;ant.GetComponent<CircleCollider2D>().isTrigger=true;
            wall=Wall(new Vector2(.6f,0),new Vector2(.1f,1.5f));Physics2D.SyncTransforms();bool detour=false,seen=false;
            var simulation=Physics2D.simulationMode;Physics2D.simulationMode=SimulationMode2D.Script;
            ant.enabled=true; // Physical collection requires an active worker.
            for(int i=0;i<800&&ant.CarriedFoodAmount==0;i++){Step(ant);Physics2D.Simulate(Time.fixedDeltaTime);detour|=(bool)Get(ant,"isFollowingBorder");seen|=(bool)Get(ant,"visualNavigationActive");}
            Physics2D.simulationMode=simulation;
            Require(detour&&seen&&ant.CarriedFoodAmount==1f,"Rounding stick did not visually acquire/collect food: "+Pos(ant)+" "+Get(ant,"currentState"));
            Debug.Log("VISION CHECK PASS: natural stick detour, visual acquisition and existing collection");Clear();

            ant=Ant("FollowingFoodTrail");food=Food(Vector2.right);ant.gameObject.AddComponent<CircleCollider2D>().radius=.15f;ant.GetComponent<CircleCollider2D>().isTrigger=true;
            var nest=new GameObject("VisionTestNest");var storage=nest.AddComponent<NestStorage>();Set(ant,"nestStorage",storage);Set(ant,"nestPosition",Vector2.zero);
            var gridObject=new GameObject("VisionTestGrid");gridObject.transform.position=new Vector2(-5,-5);var grid=gridObject.AddComponent<PheromoneGrid>();grid.foodTrailEvaporationRate=0;Set(ant,"pheromoneGrid",grid);
            simulation=Physics2D.simulationMode;Physics2D.simulationMode=SimulationMode2D.Script;Physics2D.SyncTransforms();bool visualNest=false;
            ant.enabled=true;
            for(int i=0;i<1000&&storage.Sugar==0;i++)
            {
                Step(ant);Physics2D.Simulate(Time.fixedDeltaTime);
                visualNest|=Get(ant,"visualTargetKind").ToString()=="Nest";
                Require(Vector2.Distance((Vector2)Get(ant,"homeVector"),-Pos(ant))<.005f||storage.Sugar>0,"Visual motion corrupted PI");
            }
            Physics2D.simulationMode=simulation;float trail=0;foreach(var cell in (GridCell[,])Get(grid,"cells"))trail+=cell.foodTrail;
            Require(visualNest&&storage.Sugar==1&&ant.CarriedFoodAmount==0&&trail>0,"Visual food/nest collection, delivery or loaded trail deposition failed");
            Debug.Log("VISION CHECK PASS: trail-to-visual food, existing collection, loaded visual homing/deposition and storage delivery");Clear();

            var baseline=Ant("FollowingScent");ant=Ant("FollowingScent");Set(baseline,"visionRadius",0f);food=Food(Vector2.right*5);scent=food.gameObject.AddComponent<FoodScent>();scent.scentRadius=10;
            Set(ant,"currentDirection",Vector2.left);Set(ant,"generalDirection",Vector2.left);Set(ant,"lastScentStrength",.8f);
            Set(baseline,"currentDirection",Vector2.left);Set(baseline,"generalDirection",Vector2.left);Set(baseline,"lastScentStrength",.8f);
            for(int i=0;i<70;i++){Step(ant);Step(baseline);Require(Vector2.Distance(Pos(ant),Pos(baseline))<.00001f&&(Vector2)Get(ant,"generalDirection")== (Vector2)Get(baseline,"generalDirection"),"Outside-range navigation changed");}
            Debug.Log("VISION CHECK PASS: navigation unchanged outside visual range");Clear();

            ant=Ant();food=Food(Vector2.right);scent=food.gameObject.AddComponent<FoodScent>();scent.scentRadius=5;Set(ant,"trackedFoodScent",scent);Sense(ant);Call(ant,"TryNavigateVisually");
            food.transform.position=Vector2.right*2;Sense(ant);
            Require(!(bool)Get(ant,"visualNavigationActive")&&Get(ant,"currentState").ToString()=="FollowingScent"&&Mathf.Abs((float)Get(ant,"lastScentStrength")-scent.GetScentStrength(Pos(ant)))<.00001f,"Valid scent method failed to resume with current baseline");
            Debug.Log("VISION CHECK PASS: valid prior scent method resumes when target leaves visual range");Clear();

            ant=Ant();food=Food(Vector2.right);Sense(ant);
            UnityEngine.Object.DestroyImmediate(food.GetComponent<Collider2D>());Sense(ant);
            Require(Get(ant,"visualTargetKind").ToString()=="None"&&(Vector2)Get(ant,"visibleTargetPoint")==Vector2.zero,"Removed contact shape left a phantom visible target");
            food.gameObject.AddComponent<CircleCollider2D>().isTrigger=true;Sense(ant);
            UnityEngine.Object.DestroyImmediate(food.gameObject);Sense(ant);Require(Get(ant,"visualTargetKind").ToString()=="None","Destroyed target retained");
            Debug.Log("VISION CHECK PASS: removed collider and destroyed target clear precise visual memory");Clear();

            ant=Ant("ShouldBeHome",new Vector2(-.8f,0));Set(ant,"carriedFoodAmount",1f);Set(ant,"homeVector",Vector2.zero);
            nest=new GameObject("VisionTestNest");storage=nest.AddComponent<NestStorage>();Set(ant,"nestStorage",storage);
            gridObject=new GameObject("VisionTestGrid");gridObject.transform.position=new Vector2(-5,-5);grid=gridObject.AddComponent<PheromoneGrid>();Set(ant,"pheromoneGrid",grid);
            for(int i=0;i<100&&storage.Sugar==0;i++)Step(ant);
            trail=0;foreach(var cell in (GridCell[,])Get(grid,"cells"))trail+=cell.foodTrail;
            Require(storage.Sugar==1&&trail>0,"Visual recovery after estimated-home exhaustion failed delivery/trail deposition");
            Debug.Log("VISION CHECK PASS: exhausted home estimate can visually reach nest and still deposit loaded trail");Clear();

            ant=Ant();food=Food(Vector2.right);Set(ant,"logVisionEvents",true);int detections=0,starts=0,losses=0;
            Application.LogCallback capture=(message,stack,type)=>{if(!message.StartsWith("[Vision "))return;if(message.EndsWith("Food visually detected"))detections++;if(message.EndsWith("Visual navigation started"))starts++;if(message.Contains("Visual contact lost"))losses++;};
            Application.logMessageReceived+=capture;
            try
            {
                Sense(ant);Call(ant,"TryNavigateVisually");
                for(int i=0;i<10;i++){Sense(ant);Call(ant,"TryNavigateVisually");}
                Require(detections==1&&starts==1&&losses==0,"Vision logged continuously");
                food.transform.position=Vector2.right*10;Sense(ant);Sense(ant);
                Require(losses==1,"Vision loss transition not logged exactly once");
            }
            finally{Application.logMessageReceived-=capture;}
            Debug.Log("VISION CHECK PASS: detection/start/loss messages are transition-only");Clear();
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
