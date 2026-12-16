using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class FoodTrailDetectionValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static FoodTrailDetectionValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("FoodTrailDetectionValidation",true);EditorApplication.EnterPlaymode();}
    static void Set(object target,string key,object value)=>target.GetType().GetField(key,Flags).SetValue(target,value);
    static object Get(object target,string key)=>target.GetType().GetField(key,Flags).GetValue(target);
    static object Call(object target,string key,params object[] args)=>target.GetType().GetMethod(key,Flags).Invoke(target,args);
    static void Require(bool valid,string message){if(!valid)throw new Exception(message);}
    static PheromoneGrid Grid()=>new GameObject("Detection grid").AddComponent<PheromoneGrid>();
    static void State(AntMovement ant,string mode)=>Set(ant,"currentState",Enum.Parse(Get(ant,"currentState").GetType(),mode));
    static AntMovement Ant(PheromoneGrid grid,Vector2 position)
    {
        var ant=new GameObject("Trail detecting ant").AddComponent<AntMovement>();ant.enabled=false;
        Set(ant,"pheromoneGrid",grid);ant.GetComponent<Rigidbody2D>().position=position;
        Set(ant,"currentDirection",Vector2.right);Set(ant,"generalDirection",Vector2.right);
        Set(ant,"homeVector",-position);Set(ant,"rememberedFoodDestination",new Vector2(10,2.5f));
        Set(ant,"maxDirectionErrorDegrees",0f);Set(ant,"maxDistanceErrorFraction",0f);
        State(ant,"Exploring");return ant;
    }
    static void Sense(AntMovement ant){Set(ant,"foodTrailDetectionTimer",0f);Call(ant,"UpdateFoodTrailDetection");}
    static void Tick()
    {
        if(!Application.isPlaying||!SessionState.GetBool("FoodTrailDetectionValidation",false))return;
        SessionState.SetBool("FoodTrailDetectionValidation",false);
        try
        {
            var grid=Grid();grid.AddFoodTrailPheromone(new Vector2(3.5f,2.5f),.3f);
            Require(grid.GetFoodTrailStrength(new Vector2(1.75f,2.5f))==0,"Test observer is standing on trail");
            Require(grid.TrySenseFoodTrail(new Vector2(1.75f,2.5f),1.3f,.05f,out var strength,out var direction)&&Mathf.Abs(strength-.3f)<.001f&&direction.x>.99f,"Local cell-edge sensing/direction failed");
            Require(!grid.TrySenseFoodTrail(Vector2.zero,1,.05f,out strength,out direction)&&strength==0&&direction==Vector2.zero,"Out-of-range trail sensed");
            Require(!grid.TrySenseFoodTrail(new Vector2(2.5f,2.5f),2,.4f,out strength,out direction),"Below-threshold trail sensed");
            grid.AddFoodTrailPheromone(new Vector2(2.5f,3.5f),.7f);
            Require(grid.TrySenseFoodTrail(new Vector2(2.5f,2.5f),1,.05f,out strength,out direction)&&strength>.69f&&direction.y>.99f,"Strongest local concentration not selected");
            var shifted=Grid();shifted.transform.position=new Vector2(-10,-10);shifted.AddFoodTrailPheromone(new Vector2(-7.5f,-7.5f),.4f);
            Require(shifted.TrySenseFoodTrail(new Vector2(-8.5f,-7.5f),1,.05f,out strength,out direction)&&direction.x>.99f,"Translated grid sensing failed");
            Require(!grid.TrySenseFoodTrail(Vector2.zero,0,0,out strength,out direction),"Zero concentration accepted at zero threshold");
            Debug.Log("TRAIL DETECTION CHECK PASS: local range, cell-edge sensing, threshold, strongest direction and translated grid");

            var ant=Ant(grid,new Vector2(2.5f,2.5f));int detects=0,losses=0;
            Set(ant,"logFoodTrailDetection",true);
            Application.LogCallback capture=(message,stack,type)=>{if(message.StartsWith("[FoodTrail ")){if(message.Contains("] detected"))detects++;if(message.EndsWith("] lost"))losses++;}};
            Application.logMessageReceived+=capture;
            try
            {
                Sense(ant);Require(ant.FoodTrailNearby&&detects==1,"First encounter not recorded/logged");
                for(int i=0;i<10;i++)Sense(ant);Require(detects==1&&losses==0,"Continuous detection logged repeatedly");
                Set(ant,"foodTrailDetectionTimer",100f);ant.GetComponent<Rigidbody2D>().position=new Vector2(20,20);Call(ant,"UpdateFoodTrailDetection");
                Require(ant.FoodTrailNearby,"Sample interval ignored");
                Sense(ant);Require(!ant.FoodTrailNearby&&ant.StrongestDetectedFoodTrail==0&&ant.DetectedFoodTrailDirection==Vector2.zero&&losses==1,"Range loss did not clear/log once");
                Sense(ant);Require(losses==1,"Repeated loss log");
                ant.GetComponent<Rigidbody2D>().position=new Vector2(2.5f,2.5f);Sense(ant);Require(detects==2,"Reentry not detected");
                Call(grid,"EvaporateFoodTrails",2f/grid.foodTrailEvaporationRate);Sense(ant);Require(!ant.FoodTrailNearby&&losses==2,"Evaporated trail did not clear memory");
            }
            finally{Application.logMessageReceived-=capture;}
            Debug.Log("TRAIL DETECTION CHECK PASS: interval sampling, transition-only logs, reentry and evaporation loss");

            grid.AddFoodTrailPheromone(new Vector2(3.5f,2.5f),.5f);
            foreach(string mode in new[]{"Exploring","SearchingForUnexplored","PersistentSearch","FollowingScent","ReturningToFood"})
            {State(ant,mode);Sense(ant);Require(ant.FoodTrailNearby,"Eligible behavior ignored trail: "+mode);}
            Set(ant,"isFollowingBorder",true);State(ant,"FollowingScent");Set(ant,"generalDirection",Vector2.down);Sense(ant);
            Require((bool)Get(ant,"isFollowingBorder")&&Get(ant,"currentState").ToString()=="FollowingScent"&&(Vector2)Get(ant,"generalDirection")==Vector2.down,"Detection changed scent target/steering/border mode");
            foreach(string mode in new[]{"ReturningToNest","FollowingNestScent","ShouldBeHome","Collecting","AtNest","Resting"})
            {State(ant,mode);Sense(ant);Require(!ant.FoodTrailNearby&&ant.StrongestDetectedFoodTrail==0&&ant.DetectedFoodTrailDirection==Vector2.zero,"Unrelated behavior retained memory: "+mode);}
            State(ant,"Exploring");Set(ant,"carriedFoodAmount",1f);Sense(ant);Require(!ant.FoodTrailNearby,"Loaded ant detected trail");
            Debug.Log("TRAIL DETECTION CHECK PASS: eligibility, immediate clear when ineligible, scent/border objective preservation");

            var blank=Grid();var observer=Ant(grid,new Vector2(2.5f,2.5f));var control=Ant(blank,new Vector2(2.5f,2.5f));
            State(observer,"ReturningToFood");State(control,"ReturningToFood");Set(observer,"logFoodTrailDetection",false);Set(control,"logFoodTrailDetection",false);
            for(int i=0;i<60;i++)
            {
                Call(observer,"FixedUpdate");Call(control,"FixedUpdate");
                Require(Vector2.Distance(observer.GetComponent<Rigidbody2D>().position,control.GetComponent<Rigidbody2D>().position)<.00001f,"Detected trail changed movement");
                Require((Vector2)Get(observer,"generalDirection")== (Vector2)Get(control,"generalDirection")&&(Vector2)Get(observer,"homeVector")== (Vector2)Get(control,"homeVector"),"Detection changed heading/PI");
            }
            Require(observer.FoodTrailDetectionStatus.Contains("Nearby trail"),"Debug status missing");
            Debug.Log("TRAIL DETECTION CHECK PASS: trail-present and trail-absent ants have identical movement and PI");
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
