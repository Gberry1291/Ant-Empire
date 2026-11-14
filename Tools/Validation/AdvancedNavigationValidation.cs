using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class AdvancedNavigationValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static AdvancedNavigationValidation(){EditorApplication.update+=Tick;}
    public static void RunSensing(){SessionState.SetString("AdvancedNavigationPhase","52");EditorApplication.EnterPlaymode();}
    public static void RunCommitment(){SessionState.SetString("AdvancedNavigationPhase","53");EditorApplication.EnterPlaymode();}
    static void Set(object target,string key,object value)=>target.GetType().GetField(key,Flags).SetValue(target,value);
    static object Get(object target,string key)=>target.GetType().GetField(key,Flags).GetValue(target);
    static object Call(object target,string key,params object[] args)=>target.GetType().GetMethod(key,Flags).Invoke(target,args);
    static void Require(bool valid,string message){if(!valid)throw new Exception(message);}
    static Vector2 Pos(AntMovement ant)=>ant.GetComponent<Rigidbody2D>().position;
    static void State(AntMovement ant,string mode)=>Set(ant,"currentState",Enum.Parse(Get(ant,"currentState").GetType(),mode));
    static PheromoneGrid Grid(){var obj=new GameObject("AdvancedTestGrid");obj.transform.position=new Vector2(-30,-30);var grid=obj.AddComponent<PheromoneGrid>();grid.foodTrailEvaporationRate=0;return grid;}
    static AntMovement Ant(PheromoneGrid grid,Vector2 position,Vector2 direction,string mode="Exploring")
    {
        var ant=new GameObject("AdvancedTestAnt").AddComponent<AntMovement>();ant.enabled=false;ant.gameObject.layer=3;
        ant.GetComponent<Rigidbody2D>().position=position;State(ant,mode);Set(ant,"pheromoneGrid",grid);
        Set(ant,"generalDirection",direction);Set(ant,"currentDirection",direction);Set(ant,"homeVector",-position);
        Set(ant,"visionRadius",0f);Set(ant,"maxDirectionErrorDegrees",0f);Set(ant,"maxDistanceErrorFraction",0f);Set(ant,"logFoodTrailDetection",false);return ant;
    }
    static FoodScent Food(Vector2 point,float radius=2)
    {
        var obj=new GameObject("AdvancedTestFood");obj.transform.position=point;obj.AddComponent<FoodSource>();var scent=obj.AddComponent<FoodScent>();scent.scentRadius=radius;return scent;
    }
    static GameObject Wall(Vector2 point,Vector2 size){var obj=new GameObject("AdvancedTestWall");obj.layer=6;obj.transform.position=point;obj.AddComponent<BoxCollider2D>().size=size;return obj;}
    static void Step(AntMovement ant){Call(ant,"FixedUpdate");Physics2D.SyncTransforms();}
    static void Clear(){foreach(var obj in UnityEngine.Object.FindObjectsByType<GameObject>())if(obj.name.StartsWith("AdvancedTest"))UnityEngine.Object.DestroyImmediate(obj);Physics2D.SyncTransforms();}
    static void Tick()
    {
        string phase=SessionState.GetString("AdvancedNavigationPhase","");if(!Application.isPlaying||phase=="")return;
        SessionState.SetString("AdvancedNavigationPhase","");
        try {if(phase=="52")Sensing();else if(phase=="53")Commitment();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    static void Sensing()
    {
        var grid=Grid();var ant=Ant(grid,Vector2.zero,Vector2.right);var food=Food(new Vector2(5.5f,0));Physics2D.SyncTransforms();
        Require(food.GetScentStrength(Pos(ant))==0,"Not outside passive scent");Call(ant,"TryStartActiveSniff");
        Require((bool)Get(ant,"investigationActive")&&((Vector2)Get(ant,"investigationDirection")).x>.9f,"Extended food samples failed");
        for(int i=0;i<200&&Get(ant,"currentState").ToString()!="FollowingScent";i++){Step(ant);Require(Vector2.Distance((Vector2)Get(ant,"homeVector"),-Pos(ant))<.001f,"Investigation fabricated PI");}
        Require(Get(ant,"currentState").ToString()=="FollowingScent"&&!(bool)Get(ant,"investigationActive"),"No passive handoff");
        food.gameObject.AddComponent<CircleCollider2D>().isTrigger=true;Set(ant,"visionRadius",1.25f);
        bool saw=false;for(int i=0;i<200;i++){Step(ant);saw|=(bool)Get(ant,"visualNavigationActive");if(saw)break;}
        Require(saw,"Investigation did not ultimately hand off to vision");Debug.Log("PHASE52 CHECK PASS: extended food samples -> committed investigation -> passive scent -> vision, actual PI");Clear();

        grid=Grid();ant=Ant(grid,Vector2.zero,Vector2.right);Food(new Vector2(5.5f,0));Wall(new Vector2(2,0),new Vector2(.2f,20));Physics2D.SyncTransforms();Call(ant,"TryStartActiveSniff");
        Require(!(bool)Get(ant,"investigationActive"),"Active sniff obtained occluded sample direction through wall");Debug.Log("PHASE52 CHECK PASS: obstructed scent samples rejected");Clear();

        grid=Grid();ant=Ant(grid,new Vector2(3.5f,0),Vector2.left,"ReturningToNest");Set(ant,"carriedFoodAmount",1f);
        var nestObj=new GameObject("AdvancedTestNest");var nest=nestObj.AddComponent<NestScent>();nest.scentRadius=2;Set(ant,"nestScent",nest);Food(new Vector2(3.6f,0));
        Call(ant,"TryStartActiveSniff");Require((bool)Get(ant,"investigationActive")&&Get(ant,"investigationChannel").ToString()=="Nest","Loaded return chose irrelevant food");
        for(int i=0;i<200&&Get(ant,"currentState").ToString()!="FollowingNestScent";i++)Step(ant);
        Require(Get(ant,"currentState").ToString()=="FollowingNestScent"&&ant.CarriedFoodAmount==1,"Nest investigation handoff lost delivery");Debug.Log("PHASE52 CHECK PASS: task-relevant loaded nest investigation and passive homing handoff");Clear();

        grid=Grid();for(int x=4;x<15;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,.5f),.6f);ant=Ant(grid,new Vector2(0,.5f),Vector2.right);
        Call(ant,"TryStartActiveSniff");Require((bool)Get(ant,"investigationActive")&&Get(ant,"investigationChannel").ToString()=="Trail","Extended trail trace missed");
        for(int i=0;i<200&&Get(ant,"currentState").ToString()!="FollowingFoodTrail";i++)Step(ant);
        Require(Get(ant,"currentState").ToString()=="FollowingFoodTrail","Extended trail failed existing follower handoff");Debug.Log("PHASE52 CHECK PASS: extended trail investigation joins local trail behavior");Clear();

        grid=Grid();ant=Ant(grid,Vector2.zero,Vector2.right);food=Food(new Vector2(5.5f,0));Call(ant,"TryStartActiveSniff");UnityEngine.Object.DestroyImmediate(food.gameObject);
        for(int i=0;i<400&&(bool)Get(ant,"investigationActive");i++)Step(ant);
        Require(!(bool)Get(ant,"investigationActive")&&(float)Get(ant,"activeSniffTimer")>0,"Investigation never expired/cooled down");
        State(ant,"Resting");Set(ant,"activeSniffTimer",0f);Call(ant,"TryStartActiveSniff");Require(!(bool)Get(ant,"investigationActive"),"Unrelated task sniffed");Debug.Log("PHASE52 CHECK PASS: bounded failure, retry cooldown and unrelated-task exclusion");Clear();
    }
    static void Commitment()
    {
        var grid=Grid();for(int x=0;x<25;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,.5f),.6f);
        var ant=Ant(grid,new Vector2(4.5f,.5f),Vector2.right);var food=Food(new Vector2(12,.5f),20);
        Call(ant,"UpdateFoodTrailDetection");for(int i=0;i<160;i++)Step(ant);
        Require(Get(ant,"currentState").ToString()=="FollowingFoodTrail"&&Pos(ant).x>8,"Food scent interrupted viable trail");
        Require(Get(ant,"trackedFoodScent")==food,"Lost fallback scent awareness");
        Call(ant,"AbandonFoodTrail","validation loss");Require(Get(ant,"currentState").ToString()=="FollowingScent","No relevant scent fallback");
        Debug.Log("PHASE53 CHECK PASS: viable trail over scent, local scent awareness, scent fallback");Clear();

        grid=Grid();for(int x=0;x<25;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,.5f),.2f);
        ant=Ant(grid,new Vector2(14.5f,.5f),Vector2.right,"ReturningToNest");Set(ant,"carriedFoodAmount",1f);Set(ant,"nestPosition",new Vector2(.5f,.5f));Set(ant,"homeVector",new Vector2(-14,0));
        Call(ant,"UpdateFoodTrailDetection");Require((bool)Get(ant,"trailReturningHome")&&Get(ant,"currentState").ToString()=="FollowingFoodTrail","Loaded ant did not join inbound");
        float before=grid.GetFoodTrailStrength(new Vector2(12.5f,.5f));
        for(int i=0;i<250;i++)Step(ant);
        Require(Pos(ant).x<11&&ant.CarriedFoodAmount==1,"Inbound polarity/load lost: "+Pos(ant));
        Require(grid.GetFoodTrailStrength(new Vector2(12.5f,.5f))>before,"Inbound trail not reinforced");
        Require(Vector2.Distance((Vector2)Get(ant,"homeVector"),new Vector2(.5f,.5f)-Pos(ant))<.001f,"Inbound fabricated PI");
        var nestObj=new GameObject("AdvancedTestNest");var nest=nestObj.AddComponent<NestScent>();nest.scentRadius=30;Set(ant,"nestScent",nest);
        Set(ant,"trailSteeringTimer",0f);Step(ant);Require(Get(ant,"currentState").ToString()=="FollowingFoodTrail","Nest scent interrupted viable trail");
        Set(ant,"visionRadius",20f);Step(ant);Require((bool)Get(ant,"visualNavigationActive")&&Get(ant,"visualTargetKind").ToString()=="Nest","Inbound vision lost nest relevance");
        Set(ant,"visionRadius",0f);Call(ant,"AbandonFoodTrail","validation loss");Require(Get(ant,"currentState").ToString()=="FollowingNestScent"&&ant.CarriedFoodAmount==1,"Inbound lost homing fallback");
        Debug.Log("PHASE53 CHECK PASS: loaded inbound polarity, reinforcement, PI, commitment over nest scent, nest vision and homing fallback");Clear();

        grid=Grid();ant=Ant(grid,new Vector2(8,0),Vector2.left,"ReturningToNest");Set(ant,"carriedFoodAmount",1f);Call(ant,"UpdateFoodTrailDetection");
        Require(Get(ant,"currentState").ToString()=="ReturningToNest","Homing without a trail changed");
        Debug.Log("PHASE53 CHECK PASS: ordinary loaded homing preserved without a trail");Clear();
    }

}

