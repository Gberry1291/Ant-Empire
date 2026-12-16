using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class FoodTrailFollowingValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static FoodTrailFollowingValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("FoodTrailFollowingValidation",true);EditorApplication.EnterPlaymode();}
    static void Set(object target,string key,object value)=>target.GetType().GetField(key,Flags).SetValue(target,value);
    static object Get(object target,string key)=>target.GetType().GetField(key,Flags).GetValue(target);
    static object Call(object target,string key,params object[] args)=>target.GetType().GetMethod(key,Flags).Invoke(target,args);
    static void Require(bool valid,string message){if(!valid)throw new Exception(message);}
    static void State(AntMovement ant,string mode)=>Set(ant,"currentState",Enum.Parse(Get(ant,"currentState").GetType(),mode));
    static Vector2 Pos(AntMovement ant)=>ant.GetComponent<Rigidbody2D>().position;
    static PheromoneGrid Grid(){var grid=new GameObject("TrailFollowGrid").AddComponent<PheromoneGrid>();grid.foodTrailEvaporationRate=0;return grid;}
    static void Horizontal(PheromoneGrid grid,int x0,int x1,int y){for(int x=x0;x<=x1;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,y+.5f),.6f);}
    static void Vertical(PheromoneGrid grid,int x,int y0,int y1){for(int y=y0;y<=y1;y++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,y+.5f),.6f);}
    static AntMovement Ant(PheromoneGrid grid,Vector2 position,Vector2 heading)
    {
        var ant=new GameObject("TrailFollowAnt").AddComponent<AntMovement>();ant.enabled=false;
        Set(ant,"pheromoneGrid",grid);Set(ant,"generalDirection",heading);Set(ant,"currentDirection",heading);
        Set(ant,"homeVector",-position);Set(ant,"maxDirectionErrorDegrees",0f);Set(ant,"maxDistanceErrorFraction",0f);
        Set(ant,"logFoodTrailDetection",false);Set(ant,"visionRadius",0f); // Isolate outside-vision trail behavior.
        ant.GetComponent<Rigidbody2D>().position=position;State(ant,"Exploring");return ant;
    }
    static void Join(AntMovement ant){Set(ant,"foodTrailDetectionTimer",0f);Call(ant,"UpdateFoodTrailDetection");}
    static bool Select(AntMovement ant,bool initial,out Vector2 direction)
    {
        object[] args={initial,null};bool found=(bool)Call(ant,"TrySelectFoodTrailDirection",args);direction=(Vector2)args[1];return found;
    }
    static void Step(AntMovement ant){Call(ant,"FixedUpdate");Physics2D.SyncTransforms();}
    static void Clear()
    {
        foreach(var obj in UnityEngine.Object.FindObjectsByType<GameObject>())if(obj.name.StartsWith("TrailFollow"))UnityEngine.Object.DestroyImmediate(obj);
        Physics2D.SyncTransforms();
    }
    static void Tick()
    {
        if(!Application.isPlaying||!SessionState.GetBool("FoodTrailFollowingValidation",false))return;
        SessionState.SetBool("FoodTrailFollowingValidation",false);
        try
        {
            var grid=Grid();Horizontal(grid,1,25,5);
            var ant=Ant(grid,new Vector2(8.5f,5.5f),Vector2.left);Set(ant,"homeVector",Vector2.left*8);
            Join(ant);Require(Get(ant,"currentState").ToString()=="FollowingFoodTrail","Eligible searcher did not enter trail behavior");
            Require(Select(ant,true,out var direction)&&direction.x>.9f,"Initial home vector failed to dominate opposite heading");
            Set(ant,"homeVector",Vector2.zero);Set(ant,"currentDirection",Vector2.right);
            Require(Select(ant,true,out direction)&&direction.x>.9f,"Near-zero home vector fallback failed");
            Set(ant,"trailHeading",Vector2.right);Set(ant,"trailTravelDistance",20f);Set(ant,"homeVector",Vector2.right*10);
            Require(Select(ant,false,out direction)&&direction.x>.9f,"Following reversed because committed direction points toward home");
            foreach(string mode in new[]{"ReturningToNest","FollowingNestScent","Collecting","Resting"})
            {State(ant,mode);Join(ant);Require(Get(ant,"currentState").ToString()==mode,"Trail replaced existing task: "+mode);}
            State(ant,"Exploring");Set(ant,"carriedFoodAmount",1f);Join(ant);Require(Get(ant,"currentState").ToString()=="Exploring","Loaded ant joined trail");
            Debug.Log("TRAIL FOLLOW CHECK PASS: initial outward preference, near-zero fallback, polarity commitment and eligibility");Clear();

            grid=Grid();Horizontal(grid,1,25,5);ant=Ant(grid,new Vector2(5.5f,3.5f),Vector2.up);
            Join(ant);Require(Get(ant,"trailPhase").ToString()=="Approaching","Side encounter not approaching");
            bool traveled=false;
            for(int i=0;i<350;i++){Step(ant);traveled|=Get(ant,"trailPhase").ToString()=="Traveling";if(Pos(ant).x>12)break;}
            Require(traveled&&Pos(ant).x>12&&Mathf.Abs(Pos(ant).y-5.5f)<1.5f,"Side join failed: "+Pos(ant)+" "+ant.FoodTrailFollowingStatus);
            Debug.Log("TRAIL FOLLOW CHECK PASS: approach from side and sustained outward travel");Clear();

            grid=Grid();Horizontal(grid,2,12,5);Vertical(grid,12,5,12);Horizontal(grid,5,12,12);Vertical(grid,5,12,18);
            ant=Ant(grid,new Vector2(3.5f,5.5f),Vector2.right);Join(ant);bool west=false;
            for(int i=0;i<1800;i++){Step(ant);if(Pos(ant).y>11&&Pos(ant).x<10)west=true;if(Pos(ant).y>16)break;}
            Require(west&&Pos(ant).y>16,"Curved trail with homeward portion failed: "+Pos(ant)+" "+ant.FoodTrailFollowingStatus+" state="+Get(ant,"currentState"));
            Debug.Log("TRAIL FOLLOW CHECK PASS: curved route including homeward segment without reversal");Clear();

            grid=Grid();Horizontal(grid,1,9,5);Horizontal(grid,12,25,5);ant=Ant(grid,new Vector2(5.5f,5.5f),Vector2.right);Join(ant);bool lost=false,recovered=false;
            for(int i=0;i<500;i++){Step(ant);lost|=Get(ant,"trailPhase").ToString()=="Reacquiring";if(lost&&Get(ant,"trailPhase").ToString()=="Traveling")recovered=true;if(Pos(ant).x>17)break;}
            Require(lost&&recovered&&Pos(ant).x>17,"Gap reacquisition failed: "+Pos(ant)+" "+ant.FoodTrailFollowingStatus);
            Call(grid,"EvaporateFoodTrails",1000f); // Explicitly enable decay for disappearance.
            grid.foodTrailEvaporationRate=1;Call(grid,"EvaporateFoodTrails",1000f);
            for(int i=0;i<400&&Get(ant,"currentState").ToString()=="FollowingFoodTrail";i++)Step(ant);
            Require(Get(ant,"currentState").ToString()=="Exploring"&&(float)Get(ant,"failedTrailUntil")>Time.time,"Missing trail was not abandoned/suppressed");
            grid.AddFoodTrailPheromone(Pos(ant),.6f);Join(ant);Require(Get(ant,"currentState").ToString()=="Exploring","Failed segment immediately reacquired");
            Debug.Log("TRAIL FOLLOW CHECK PASS: local gap recovery, loss timeout and failed-segment suppression");Clear();

            // Continuous deposited-style ribbon around a stick: cross to its far side,
            // then follow the return-facing leg back toward home before departing.
            grid=Grid();Horizontal(grid,2,7,5);Vertical(grid,7,5,11);Horizontal(grid,7,10,11);Vertical(grid,10,5,11);Horizontal(grid,10,20,5);
            var wall=new GameObject("TrailFollowWall");wall.layer=6;wall.transform.position=new Vector2(9,8);wall.AddComponent<BoxCollider2D>().size=new Vector2(.4f,5);
            ant=Ant(grid,new Vector2(3.5f,5.5f),Vector2.right);Join(ant);Physics2D.SyncTransforms();
            for(int i=0;i<1800&&Pos(ant).x<16;i++)Step(ant);
            Require(Pos(ant).x>16,"Trail around stick failed: "+Pos(ant)+" "+Get(ant,"currentState")+" "+ant.FoodTrailFollowingStatus);
            Debug.Log("TRAIL FOLLOW CHECK PASS: ribbon around stick with homeward leg");Clear();

            // Reuse an active border mode to verify the new exit independently.
            grid=Grid();Horizontal(grid,1,25,5);ant=Ant(grid,new Vector2(5.5f,5.5f),Vector2.right);Join(ant);Step(ant);
            Set(ant,"isFollowingBorder",true);Set(ant,"borderDistance",2f);Set(ant,"borderClearTime",2f);Set(ant,"borderBehavior",Get(ant,"currentState"));Set(ant,"trailSteeringTimer",0f);
            Step(ant);Require(!(bool)Get(ant,"isFollowingBorder")&&(string)Get(ant,"lastDetourResult")=="Food trail reacquired","New behavior lacks border exit");
            Debug.Log("TRAIL FOLLOW CHECK PASS: trail-specific confirmed border exit");Clear();

            grid=Grid();Horizontal(grid,1,25,5);
            wall=new GameObject("TrailFollowWall");wall.layer=6;wall.transform.position=new Vector2(8,5.5f);wall.AddComponent<BoxCollider2D>().size=new Vector2(.2f,4);
            ant=Ant(grid,new Vector2(4.5f,5.5f),Vector2.right);Join(ant);Physics2D.SyncTransforms();bool detoured=false,exitedBorder=false;
            for(int i=0;i<1000;i++)
            {
                Step(ant);detoured|=(bool)Get(ant,"isFollowingBorder");
                if(detoured && !(bool)Get(ant,"isFollowingBorder")&&(string)Get(ant,"lastDetourResult")=="Food trail reacquired")exitedBorder=true;
                if(Pos(ant).x>12)break;
            }
            Require(detoured&&exitedBorder&&Pos(ant).x>12,"Physical detour/reacquisition failed: "+Pos(ant)+" "+Get(ant,"currentState")+" "+ant.FoodTrailFollowingStatus);
            Debug.Log("TRAIL FOLLOW CHECK PASS: actual obstacle encounter, border detour and trail reacquisition");Clear();

            grid=Grid();grid.AddFoodTrailPheromone(new Vector2(5.5f,5.5f),.8f);ant=Ant(grid,new Vector2(5.5f,5.5f),Vector2.right);Join(ant);
            bool isolatedJoined=false;
            for(int i=0;i<500;i++){Step(ant);isolatedJoined|=Get(ant,"trailPhase").ToString()=="Traveling";if((float)Get(ant,"failedTrailUntil")>Time.time)break;}
            Require(!isolatedJoined&&(float)Get(ant,"failedTrailUntil")>Time.time,"Isolated deposit treated as an established continuous trail");
            Debug.Log("TRAIL FOLLOW CHECK PASS: isolated deposit rejected after bounded approach");Clear();

            grid=Grid();Horizontal(grid,5,12,5);Vertical(grid,12,5,12);Horizontal(grid,5,12,12);Vertical(grid,5,5,12);
            ant=Ant(grid,new Vector2(6.5f,5.5f),Vector2.right);Join(ant);
            for(int i=0;i<2000;i++){Step(ant);if((float)Get(ant,"failedTrailUntil")>Time.time)break;}
            Require((float)Get(ant,"failedTrailUntil")>Time.time,"Closed trail circuit never abandoned");
            Debug.Log("TRAIL FOLLOW CHECK PASS: bounded detection of an unproductive trail circuit");Clear();

            grid=Grid();Horizontal(grid,2,15,5);ant=Ant(grid,new Vector2(3.5f,5.5f),Vector2.right);Join(ant);Step(ant);
            var foodObject=new GameObject("TrailFollowFood");foodObject.transform.position=new Vector2(7.5f,5.5f);var source=foodObject.AddComponent<FoodSource>();Set(source,"collectionTime",0f);
            foodObject.AddComponent<FoodScent>().scentRadius=2;var foodCollider=foodObject.AddComponent<CircleCollider2D>();foodCollider.isTrigger=true;foodCollider.radius=.3f;
            var antCollider=ant.gameObject.AddComponent<CircleCollider2D>();antCollider.isTrigger=true;antCollider.radius=.15f;
            var nest=new GameObject("TrailFollowNest");nest.transform.position=new Vector2(3.5f,5.5f);var storage=nest.AddComponent<NestStorage>();Set(ant,"nestStorage",storage);Set(ant,"nestPosition",new Vector2(3.5f,5.5f));Set(ant,"homeVector",new Vector2(3.5f,5.5f)-Pos(ant));
            var nestScent=nest.AddComponent<NestScent>();nestScent.scentRadius=1.5f;Set(ant,"nestScent",nestScent);
            Set(ant,"visionRadius",1.25f);bool visualPriority=false,loaded=false;float beforeTrail=0;foreach(var cell in (GridCell[,])Get(grid,"cells"))beforeTrail+=cell.foodTrail;
            var previousSimulation=Physics2D.simulationMode;Physics2D.simulationMode=SimulationMode2D.Script;
            ant.enabled=true; // Physical collection requires an active worker.
            for(int i=0;i<2500&&storage.Sugar==0;i++){Step(ant);Physics2D.Simulate(Time.fixedDeltaTime);visualPriority|=(bool)Get(ant,"visualNavigationActive");loaded|=ant.CarriedFoodAmount>0;}
            Physics2D.simulationMode=previousSimulation;
            float afterTrail=0;foreach(var cell in (GridCell[,])Get(grid,"cells"))afterTrail+=cell.foodTrail;
            Require(visualPriority&&loaded&&storage.Sugar==1&&afterTrail>beforeTrail,"Visual priority/collection/reinforcement/delivery failed: "+Get(ant,"currentState")+" "+Pos(ant));
            Debug.Log("TRAIL FOLLOW CHECK PASS: visual priority over committed trail, physical collection, return reinforcement and delivery");Clear();
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
