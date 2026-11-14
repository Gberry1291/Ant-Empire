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
    public static void RunTraffic(){SessionState.SetString("AdvancedNavigationPhase","6");EditorApplication.EnterPlaymode();}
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
        try {if(phase=="52")Sensing();else if(phase=="53")Commitment();else if(phase=="6")Traffic();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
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
        Set(ant,"investigationActive",true);Call(ant,"UpdateFoodTrailDetection");Require(!(bool)Get(ant,"investigationActive"),"Trail acquisition retained competing sensory steering");for(int i=0;i<160;i++)Step(ant);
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
        var contactFood=Food(Pos(ant));var contactShape=contactFood.gameObject.AddComponent<CircleCollider2D>();contactShape.isTrigger=true;Call(ant,"OnTriggerEnter2D",contactShape);
        Require(ant.CarriedFoodAmount==1&&Get(ant,"currentState").ToString()=="FollowingFoodTrail","Inbound food contact discarded its existing load");UnityEngine.Object.DestroyImmediate(contactFood.gameObject);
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

    static void Body(AntMovement ant){ant.gameObject.AddComponent<CircleCollider2D>().radius=.15f;ant.GetComponent<CircleCollider2D>().isTrigger=true;}
    static void Motor(AntMovement ant,Vector2 direction){Call(ant,"CommitAntAwareMovement",direction,ant.speed*Time.deltaTime);Physics2D.SyncTransforms();}
    static void Traffic()
    {
        var grid=Grid();var a=Ant(grid,new Vector2(-2,0),Vector2.right,"FollowingScent");var b=Ant(grid,new Vector2(2,0),Vector2.left,"FollowingScent");Body(a);Body(b);Physics2D.SyncTransforms();
        bool pass=false;float lower=0,upper=0;
        for(int i=0;i<400;i++){Motor(a,Vector2.right);Motor(b,Vector2.left);pass|=(bool)Get(a,"trafficPassing");lower=Mathf.Min(lower,Pos(a).y);upper=Mathf.Max(upper,Pos(b).y);Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Head-on overlap");}
        Require(pass&&lower<-.08f&&upper>.08f&&Pos(a).x>2&&Pos(b).x< -2,"No symmetric keep-right progress");
        Require(!(bool)Get(a,"trafficPassing")&&!(bool)Get(b,"trafficPassing"),"Stale passing/tiny-circle risk after peer clear");
        Require(((Vector2)Get(a,"generalDirection"))==Vector2.right,"Traffic overwrote scent intention");
        Debug.Log("PHASE6 CHECK PASS: intended-reference keep-right, no overlap, forward progress and maneuver cleared");Clear();

        grid=Grid();a=Ant(grid,new Vector2(-1,0),Vector2.right,"FollowingScent");b=Ant(grid,Vector2.zero,Vector2.right,"FollowingScent");Body(a);Body(b);a.speed=3;b.speed=.8f;Physics2D.SyncTransforms();
        for(int i=0;i<300;i++){Motor(a,Vector2.right);Motor(b,Vector2.right);Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Follower overlap");Require(Mathf.Abs(Pos(a).y)<.001f,"Same-direction unnecessary lateral movement");}
        Require(Pos(a).x>1&&Pos(a).x<Pos(b).x,"Follower did not slow/follow");State(b,"Collecting");Vector2 stopped=Pos(b);
        for(int i=0;i<200;i++)Motor(a,Vector2.right);Require(Vector2.Distance(Pos(a),stopped)>=.319f,"Stationary collector clipping");
        Debug.Log("PHASE6 CHECK PASS: faster follower spacing and stationary target avoidance");Clear();

        grid=Grid();for(int x=-15;x<20;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,.5f),.5f);
        a=Ant(grid,new Vector2(1.5f,.5f),Vector2.right);b=Ant(grid,new Vector2(8.5f,.5f),Vector2.left,"ReturningToNest");Body(a);Body(b);Set(b,"carriedFoodAmount",1f);Set(b,"homeVector",new Vector2(-18,0));Set(b,"nestPosition",new Vector2(-9.5f,.5f));
        Call(a,"UpdateFoodTrailDetection");Call(b,"UpdateFoodTrailDetection");Physics2D.SyncTransforms();
        for(int i=0;i<400&&Pos(a).x<11;i++){Step(a);Step(b);Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Trail opposing overlap");}
        Require(Pos(a).x>9&&Pos(b).x<3&&Get(a,"currentState").ToString()=="FollowingFoodTrail"&&Get(b,"currentState").ToString()=="FollowingFoodTrail","Opposing trail lost commitment/progress: "+Pos(a)+" "+Pos(b));
        Require(b.CarriedFoodAmount==1,"Traffic lost inbound load");Debug.Log("PHASE6 CHECK PASS: opposing outbound/inbound trail traffic retains tasks and load");Clear();

        grid=Grid();a=Ant(grid,new Vector2(-.4f,0),Vector2.up);Body(a);Wall(Vector2.zero,new Vector2(.2f,20));Set(a,"isFollowingBorder",true);Set(a,"borderNormal",Vector2.left);Set(a,"borderSide",-1);float inner=(float)Call(a,"PreferredBorderTrafficClearance");Set(a,"borderSide",1);float outer=(float)Call(a,"PreferredBorderTrafficClearance");
        Require(outer-inner>=.339f,"Outer lane lacks footprint separation");Wall(new Vector2(-.9f,0),new Vector2(.2f,20));Physics2D.SyncTransforms();Require(Mathf.Abs((float)Call(a,"PreferredBorderTrafficClearance")-inner)<.001f,"Outer lane forced into second wall");
        Debug.Log("PHASE6 CHECK PASS: physical-sized inner/outer lanes and blocked outer-lane fallback");Clear();

        grid=Grid();a=Ant(grid,new Vector2(-.4f,0),Vector2.right,"FollowingScent");b=Ant(grid,new Vector2(.4f,0),Vector2.left,"FollowingScent");Body(a);Body(b);Physics2D.SyncTransforms();Motor(a,Vector2.right);Require((bool)Get(a,"trafficPassing"),"Passing not started for lifecycle test");
        Set(a,"trafficElapsed",3f);Motor(a,Vector2.right);Require(!(bool)Get(a,"trafficPassing"),"Passing duration unbounded");Set(a,"trafficRetryRemaining",0f);Motor(a,Vector2.right);State(a,"Collecting");Call(a,"ValidateTrafficTask");Require(!(bool)Get(a,"trafficPassing"),"Arrival kept passing memory");
        Debug.Log("PHASE6 CHECK PASS: bounded passing timeout and task/arrival cleanup");Clear();

        grid=Grid();var stick=Wall(Vector2.zero,new Vector2(.2f,12));a=Ant(grid,new Vector2(-.35f,-3),Vector2.up,"FollowingScent");b=Ant(grid,new Vector2(-.7f,3),Vector2.down,"FollowingScent");Body(a);Body(b);Physics2D.SyncTransforms();
        foreach(var ant in new[]{a,b})
        {
            Set(ant,"desiredMovement",ant==a?Vector2.up:Vector2.down);object[] args={Vector2.right,1f,null};Call(ant,"SenseObstacle",args);Call(ant,"BeginBorder",args[2]);
        }
        Require((int)Get(a,"borderSide")==-1&&(int)Get(b,"borderSide")==1,"Wall-side convention reversed");
        for(int i=0;i<400;i++)
        {
            Call(a,"MoveAlongBorder",a.speed*Time.deltaTime);Call(b,"MoveAlongBorder",b.speed*Time.deltaTime);Physics2D.SyncTransforms();
            Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"True border lanes overlapped");
            Require(Vector2.Distance(Pos(a),stick.GetComponent<Collider2D>().ClosestPoint(Pos(a)))>=.149f&&Vector2.Distance(Pos(b),stick.GetComponent<Collider2D>().ClosestPoint(Pos(b)))>=.149f,"True border lanes clipped solid");
            if(Pos(a).y>2&&Pos(b).y< -2)break;
        }
        Require(Pos(a).y>2&&Pos(b).y< -2&&(bool)Get(a,"isFollowingBorder")&&(bool)Get(b,"isFollowingBorder"),"Actual opposing border lanes failed: "+Pos(a)+" "+Pos(b));Debug.Log("PHASE6 CHECK PASS: actual opposing inner/outer border movement passes along stick and retains detour");Clear();

        grid=Grid();a=Ant(grid,new Vector2(-1,0),Vector2.right,"FollowingScent");b=Ant(grid,new Vector2(1,0),Vector2.left,"FollowingScent");Body(a);Body(b);var top=Wall(new Vector2(0,.375f),new Vector2(4,.1f));var bottom=Wall(new Vector2(0,-.375f),new Vector2(4,.1f));Physics2D.SyncTransforms();
        for(int i=0;i<1200;i++)
        {
            Motor(a,Vector2.right);Motor(b,Vector2.left);Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Narrow-passage overlap");
            foreach(var ant in new[]{a,b})foreach(var wall in new[]{top,bottom})Require(Vector2.Distance(Pos(ant),wall.GetComponent<Collider2D>().ClosestPoint(Pos(ant)))>=.149f,"Narrow-passage solid clipping");
            if(Pos(a).x>2.5f&&Pos(b).x< -2.5f)break;
        }
        Require(Pos(a).x>2.5f&&Pos(b).x< -2.5f,"Narrow corridor remained deadlocked: "+Pos(a)+" "+Pos(b));Debug.Log("PHASE6 CHECK PASS: one-ant-wide corridor backs out using local priority, passes at opening, resumes goals");Clear();

        grid=Grid();var nestObject=new GameObject("AdvancedTestNest");var storage=nestObject.AddComponent<NestStorage>();var nest=nestObject.AddComponent<NestScent>();nest.scentRadius=1;
        var group=new AntMovement[6];for(int i=0;i<group.Length;i++)
        {
            float angle=i*Mathf.PI/3;Vector2 point=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*3;
            group[i]=Ant(grid,point,-point.normalized,"ReturningToNest");Body(group[i]);Set(group[i],"carriedFoodAmount",1f);Set(group[i],"nestStorage",storage);Set(group[i],"nestScent",nest);Set(group[i],"visionRadius",1.25f);
        }
        Physics2D.SyncTransforms();for(int frame=0;frame<1600&&storage.Sugar<6;frame++)
        {
            foreach(var ant in group)Step(ant);
            for(int i=0;i<group.Length;i++)for(int j=i+1;j<group.Length;j++)Require(Vector2.Distance(Pos(group[i]),Pos(group[j]))>=.319f,"Nest group overlapped");
        }
        Require(storage.Sugar==6,"Congested nest did not deliver all loads: "+storage.Sugar);Debug.Log("PHASE6 CHECK PASS: six simultaneous loaded returns, safe nest congestion and all deliveries");Clear();
    }

}

