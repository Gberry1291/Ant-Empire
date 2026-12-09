using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
[InitializeOnLoad]
public static class ObstacleSensoryValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static ObstacleSensoryValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetString("ObstacleSensoryValidation","test");EditorApplication.EnterPlaymode();}
    public static void Probe(){SessionState.SetString("ObstacleSensoryValidation","probe");EditorApplication.EnterPlaymode();}
    static void Set(object o,string k,object v)=>o.GetType().GetField(k,Flags).SetValue(o,v);
    static object Get(object o,string k)=>o.GetType().GetField(k,Flags).GetValue(o);
    static object Call(object o,string k,params object[] a)=>o.GetType().GetMethod(k,Flags).Invoke(o,a);
    static void Require(bool b,string m){if(!b)throw new Exception(m);}
    static Vector2 Pos(AntMovement a)=>a.GetComponent<Rigidbody2D>().position;
    static void State(AntMovement a,string s)=>Set(a,"currentState",Enum.Parse(Get(a,"currentState").GetType(),s));
    static void Clear(){foreach(var o in UnityEngine.Object.FindObjectsByType<GameObject>())if(o.name.StartsWith("SenseRegression"))UnityEngine.Object.DestroyImmediate(o);Physics2D.SyncTransforms();}
    static PheromoneGrid Grid(){var o=new GameObject("SenseRegressionGrid");o.transform.position=new Vector2(-30,-30);return o.AddComponent<PheromoneGrid>();}
    static FoodScent Food(Vector2 p,float radius=4){var o=new GameObject("SenseRegressionFood");o.transform.position=p;o.AddComponent<FoodSource>();o.AddComponent<CircleCollider2D>().isTrigger=true;var f=o.AddComponent<FoodScent>();f.scentRadius=radius;return f;}
    static GameObject Wall(Vector2 p,Vector2 size){var o=new GameObject("SenseRegressionWall");o.layer=6;o.transform.position=p;o.AddComponent<BoxCollider2D>().size=size;return o;}
    static AntMovement Ant(PheromoneGrid g,Vector2 p,Vector2 heading,FoodScent food)
    {
        var a=new GameObject("SenseRegressionAnt").AddComponent<AntMovement>();a.enabled=false;a.gameObject.layer=3;a.GetComponent<Rigidbody2D>().position=p;
        Set(a,"pheromoneGrid",g);Set(a,"currentDirection",heading);Set(a,"generalDirection",heading);Set(a,"homeVector",-p);Set(a,"trackedFoodScent",food);State(a,"FollowingScent");
        Set(a,"lastScentStrength",food.GetScentStrength(p));Set(a,"maxDirectionErrorDegrees",0f);Set(a,"maxDistanceErrorFraction",0f);Set(a,"visionRadius",1.25f);Set(a,"logFoodTrailDetection",false);Set(a,"logVisionEvents",false);return a;
    }
    static void Border(AntMovement a,int side)
    {
        Set(a,"desiredMovement",Vector2.right);object[] args={Vector2.right,1f,null};Call(a,"SenseObstacle",args);Call(a,"BeginBorder",args[2]);Set(a,"borderSide",side);Set(a,"borderHeading",Vector2.up*-side);Set(a,"borderStartDirection",Vector2.up*-side);
    }
    static void Tick()
    {
        var mode=SessionState.GetString("ObstacleSensoryValidation","");if(!Application.isPlaying||mode=="")return;SessionState.SetString("ObstacleSensoryValidation","");
        try{if(mode=="probe")ProbeCases();else Tests();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void ProbeCases()
    {
        var g=Grid();var f=Food(new Vector2(3,0));Wall(Vector2.zero,new Vector2(.2f,8));var a=Ant(g,new Vector2(-.7f,3.3f),Vector2.up,f);Physics2D.SyncTransforms();Border(a,-1);Call(a,"TryStartActiveSniff");
        Debug.Log("SENSOR PROBE: border="+Get(a,"isFollowingBorder")+" strength="+f.GetScentStrength(Pos(a))+" investigation="+Get(a,"investigationActive")+" direction="+Get(a,"investigationDirection"));Clear();
        foreach(int side in new[]{-1,1})RunStick(side,0,false);Clear();
    }
    static void RunStick(int side,float y,bool assert)
    {
        var g=Grid();var f=Food(new Vector2(3,0));var wall=Wall(Vector2.zero,new Vector2(.2f,8));var a=Ant(g,new Vector2(-.7f,y),Vector2.right,f);Physics2D.SyncTransforms();Border(a,side);
        int reversals=0,entries=0;bool lastBorder=true,lost=false;Application.LogCallback log=(m,s,t)=>{if(m.Contains("event=FoodScentReversal"))reversals++;};Application.logMessageReceived+=log;Set(a,"debugNavigationEvents",true);
        try{for(int n=0;n<2400;n++){Call(a,"FixedUpdate");Physics2D.SyncTransforms();bool border=(bool)Get(a,"isFollowingBorder");if(border&&!lastBorder)entries++;lastBorder=border;lost|=border&&f.GetScentStrength(Pos(a))<=0;if(Vector2.Distance(Pos(a),f.transform.position)<.6f)break;}}
        finally{Application.logMessageReceived-=log;}
        bool reached=Vector2.Distance(Pos(a),f.transform.position)<.6f;
        Debug.Log("STICK PROBE: side="+side+" y="+y+" reached="+reached+" position="+Pos(a)+" state="+Get(a,"currentState")+" result="+Get(a,"lastDetourResult")+" reentries="+entries+" reversals="+reversals+" scentLost="+lost);
        if(assert){Require(reached,"Stick approach failed side="+side+" y="+y);Require(lost&&reversals==0&&entries==0,"Detour lost commitment or skipped scent loss");}Clear();
    }
    static void Tests()
    {
        var g=Grid();var f=Food(new Vector2(3,0));Wall(Vector2.zero,new Vector2(.2f,8));var a=Ant(g,new Vector2(-.7f,3.3f),Vector2.up,f);Physics2D.SyncTransforms();Border(a,-1);
        Vector2 intention=(Vector2)Get(a,"generalDirection");Call(a,"TryStartActiveSniff");Require(!(bool)Get(a,"investigationActive"),"Sniff restarted while on valid border");
        Set(a,"visualTargetKind",Enum.Parse(Get(a,"visualTargetKind").GetType(),"Food"));Set(a,"visualTarget",f.GetComponent<FoodSource>());Call(a,"ClearVisualContact",true);
        Require(Get(a,"currentState").ToString()=="FollowingScent"&&(bool)Get(a,"isFollowingBorder")&&(Vector2)Get(a,"generalDirection")==intention,"Zero-scent visual loss discarded detour intent");
        for(int x=-4;x<3;x++)g.AddFoodTrailPheromone(new Vector2(x+.5f,3.5f),.6f);Call(a,"UpdateFoodTrailDetection");Require(Get(a,"currentState").ToString()=="FollowingScent","Trail acquisition replaced detour behavior");
        Debug.Log("OBSTACLE SENSORY CHECK PASS: no new sniff/trail takeover; zero-scent vision loss preserves source, state, mode and intention");Clear();

        g=Grid();f=Food(new Vector2(3,0));Wall(Vector2.zero,new Vector2(.2f,8));a=Ant(g,new Vector2(-.7f,3.3f),Vector2.up,f);State(a,"Exploring");Physics2D.SyncTransforms();Call(a,"TryStartActiveSniff");Require((bool)Get(a,"investigationActive"),"No extended food trace for handoff fixture");Border(a,-1);
        Require(!(bool)Get(a,"investigationActive")&&Get(a,"currentState").ToString()=="FollowingScent"&&Get(a,"trackedFoodScent")==f,"Extended food investigation did not hand off to scent-recovery border navigation");
        Debug.Log("OBSTACLE SENSORY CHECK PASS: existing food investigation transfers its sampled source to committed border navigation");Clear();

        g=Grid();f=Food(new Vector2(3,0));Wall(Vector2.zero,new Vector2(.2f,8));a=Ant(g,new Vector2(-.35f,0),Vector2.up,f);Physics2D.SyncTransforms();Border(a,-1);Set(a,"minimumBorderFoodScent",0f);
        Require(!(bool)Call(a,"TryExitBorderOnFoodScentRecovery",f.GetScentStrength(Pos(a)))&&(bool)Get(a,"isFollowingBorder"),"Recovery exited into the blocked side of stick");a.GetComponent<Rigidbody2D>().position=new Vector2(.7f,0);Physics2D.SyncTransforms();Require((bool)Call(a,"TryExitBorderOnFoodScentRecovery",f.GetScentStrength(Pos(a))),"Clear food-facing recovery rejected");
        Debug.Log("OBSTACLE SENSORY CHECK PASS: recovery evaluates strength but exits only along a clear physical gradient route");Clear();

        foreach(int side in new[]{-1,1})foreach(float y in new[]{-1.5f,0f,1.5f})RunStick(side,y,true);Debug.Log("OBSTACLE SENSORY CHECK PASS: six forced-side approaches, both ends, inner/outer lanes, zero-scent detours without reversals/restarts");
        foreach(float y in new[]{-1.5f,0f,1.5f})foreach(float angle in new[]{-30f,30f})
        {
            g=Grid();f=Food(new Vector2(3,0));Wall(Vector2.zero,new Vector2(.2f,8));a=Ant(g,new Vector2(-3,y),Quaternion.Euler(0,0,angle)*Vector2.right,f);State(a,"Exploring");Physics2D.SyncTransforms();bool bordered=false;
            for(int n=0;n<3000;n++){Call(a,"FixedUpdate");Physics2D.SyncTransforms();bordered|=(bool)Get(a,"isFollowingBorder");if(Vector2.Distance(Pos(a),f.transform.position)<.6f)break;}
            Require(bordered&&Vector2.Distance(Pos(a),f.transform.position)<.6f,"Natural sensory approach failed y="+y+" angle="+angle+" p="+Pos(a)+" state="+Get(a,"currentState")+" result="+Get(a,"lastDetourResult"));Clear();
        }
        Debug.Log("OBSTACLE SENSORY CHECK PASS: six natural angled exploration/sniff/passive/border/vision approaches");

        g=Grid();f=Food(new Vector2(7,0),8);Wall(Vector2.zero,new Vector2(.2f,8));Wall(new Vector2(3,0),new Vector2(.2f,16));a=Ant(g,new Vector2(-.7f,-1),Vector2.right,f);Physics2D.SyncTransforms();int entries=0;bool previous=false;
        for(int n=0;n<6000;n++){Call(a,"FixedUpdate");Physics2D.SyncTransforms();bool border=(bool)Get(a,"isFollowingBorder");if(border&&!previous)entries++;previous=border;if(Vector2.Distance(Pos(a),f.transform.position)<.6f)break;}
        Require(entries>=2&&Vector2.Distance(Pos(a),f.transform.position)<.6f,"Two-stick route failed entries="+entries+" p="+Pos(a)+" result="+Get(a,"lastDetourResult"));Debug.Log("OBSTACLE SENSORY CHECK PASS: two consecutive stick encounters reach food");Clear();

        g=Grid();g.foodTrailEvaporationRate=.01f/3f; // Explicit historical lifetime fixture; preserve project tuning.
        Vector2 point=Vector2.one;g.AddFoodTrailPheromone(point,.25f);Call(g,"EvaporateFoodTrails",20f);Require(g.GetFoodTrailStrength(point)>.05f,"New trail already below detection at old usable lifetime");Call(g,"EvaporateFoodTrails",39.9f);Require(g.GetFoodTrailStrength(point)>=.05f,"Trail unusable before triple lifetime");Call(g,"EvaporateFoodTrails",.2f);Require(g.GetFoodTrailStrength(point)<.05f,"Trail did not cross threshold at triple lifetime");Clear();
        g=Grid();g.foodTrailEvaporationRate=.01f/3f;g.AddFoodTrailPheromone(point,.25f);for(int n=0;n<600;n++)Call(g,"EvaporateFoodTrails",.1f);Require(Mathf.Abs(g.GetFoodTrailStrength(point)-.05f)<.0001f,"Evaporation depends on timestep");Clear();Debug.Log("OBSTACLE SENSORY CHECK PASS: 20 -> 60 second usable lifetime at 0.25/0.05, frame-independent evaporation");
    }
}
