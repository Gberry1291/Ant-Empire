using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class FoodTrailTrafficValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static FoodTrailTrafficValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("FoodTrailTrafficValidation",true);EditorApplication.EnterPlaymode();}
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
        var ant=new GameObject("TrailFollowAnt").AddComponent<AntMovement>();ant.enabled=false;ant.gameObject.layer=3;
        var body=ant.gameObject.AddComponent<CircleCollider2D>();body.radius=.2f;body.isTrigger=true;
        Set(ant,"pheromoneGrid",grid);Set(ant,"generalDirection",heading);Set(ant,"currentDirection",heading);
        Set(ant,"homeVector",-position);Set(ant,"maxDirectionErrorDegrees",0f);Set(ant,"maxDistanceErrorFraction",0f);
        Set(ant,"logFoodTrailDetection",false);Set(ant,"visionRadius",0f); // Isolate outside-vision trail behavior.
        ant.GetComponent<Rigidbody2D>().position=position;State(ant,"Exploring");return ant;
    }
    static Vector2 V(AntMovement a,string key)=>(Vector2)Get(a,key);
    static bool B(AntMovement a,string key)=>(bool)Get(a,key);
    // Drive real FixedUpdates at a fixed delta. Only the initial task, load, grid,
    // geometry and speeds are supplied. Traffic and trail decisions run normally.
    static void Scenario(string mode,bool inbound,System.IO.TextWriter trace)
    {
        UnityEngine.Random.InitState(17);
        var grid=Grid();
        bool stress=mode.StartsWith("wide");
        if(stress && mode!="wide") Vertical(grid,int.Parse(mode.Substring(4)),3,19);
        Horizontal(grid,1,mode=="lost"?12:mode=="curve"?13:45,10);
        if(mode=="curve")
        {
            Horizontal(grid,13,15,11);
            Horizontal(grid,15,45,12);
        }
        if(mode=="cross") Vertical(grid,12,1,44);
        if(mode=="branch") Vertical(grid,12,2,19);
        var ants=new AntMovement[mode=="solo"?1:mode=="queue"?4:2];
        for(int i=0;i<ants.Length;i++)
        {
            bool opposite=mode=="head" && i==0;
            bool crossing=mode=="cross"&&i==0;
            Vector2 dir=crossing?Vector2.up:opposite?Vector2.left:Vector2.right;
            float x=opposite?18:10-i*(mode=="overlap"?.35f:1.4f);
            bool edge=mode=="edge"||stress||mode=="lateral"&&i==0;
            Vector2 start=crossing?new Vector2(12.5f,7.75f):new Vector2(x,edge?10.08f:10.5f);
            var a=ants[i]=Ant(grid,start,dir);
            if(stress)a.GetComponent<CircleCollider2D>().radius=.4f;
            a.speed=i==0?(mode=="similar"?1.9f:1.4f):2;
            Set(a,"homeVector",dir*(inbound?24:-8));
            if(inbound){Set(a,"carriedFoodAmount",1f);State(a,"ReturningToNest");}
            Call(a,"TryBeginFoodTrailFollowing");
        }
        Physics2D.SyncTransforms();
        int passes=0,off=0,wait=0,maxWait=0;
        bool reverse=false,lost=false,finished=false;
        int[] recoveryTicks=new int[ants.Length];
        int maxRecovery=0,interruptions=0;
        ulong newTrafficCells=0;
        for(int t=0;t<800;t++)
        {
            if(stress||mode=="stop"||mode=="branch"||mode=="edge"||mode=="lost"||mode=="curve")
                ants[0].speed=t>=42&&t<130?0:1.4f;
            for(int i=0;i<ants.Length;i++)
            {
                var a=ants[i];
                var p=Pos(a);
                bool passing=B(a,"trafficPassing");
                var previous=Get(a,"trailTraffic").ToString();
                var anchor=V(a,"preservedTrailHeading");
                var home=V(a,"homeVector");
                var distance=(float)Get(a,"trailTravelDistance");
                var elapsed=(float)Get(a,"trailRecoveryElapsed");
                ulong generation=grid.FoodTrailGeneration;
                Call(a,"FixedUpdate");
                Physics2D.SyncTransforms();
                var h=V(a,"trailHeading");
                var status=Get(a,"trailTraffic").ToString();
                Require((V(a,"homeVector")-home+Pos(a)-p).magnitude<.0001f,"Path integration missed displacement");
                if(status=="Interrupted")
                {
                    newTrafficCells+=grid.FoodTrailGeneration-generation;
                    if(previous!="Interrupted")interruptions++;
                    Require(distance==(float)Get(a,"trailTravelDistance") && elapsed==(float)Get(a,"trailRecoveryElapsed"),
                        "Traffic counted as travel or loss");
                }
                if(status!="Normal"&&previous!="Normal")
                    Require(anchor==h && anchor==V(a,"preservedTrailHeading"),"Commitment drift in "+mode);
                if(status=="Recovering")maxRecovery=Math.Max(maxRecovery,++recoveryTicks[i]);
                if(status=="Normal")recoveryTicks[i]=0;
                var intention=V(a,"trafficIntention");
                var peer=Get(a,"trafficPeer") as AntMovement ?? Get(a,"trafficFollowingPeer") as AntMovement
                    ?? ants[(i+1)%ants.Length];
                float dot=Vector2.Dot(intention,V(peer,"trafficIntention"));
                bool on=(float)Call(a,"FollowingTrailStrength",Pos(a))>=.05f;
                if(!passing&&B(a,"trafficPassing"))passes++;
                if(!on)off++;
                if(i==ants.Length-1) { wait=(p==Pos(a))?wait+1:0;maxWait=Math.Max(wait,maxWait); }
                float forward=mode=="cross"&&i==0?h.y:h.x*(mode=="head"&&i==0?-1:1);
                reverse|=forward<-.25f && B(a,"trailJoined");
                lost|=Get(a,"currentState").ToString()!="FollowingFoodTrail";
                var kind=B(a,"trafficRetreating")?"retreat":B(a,"trafficYielding")?"yield":B(a,"trafficPassing")?"pass":
                    passing?"release":Get(a,"trafficFollowingPeer")!=null?"follow":B(a,"antMovementAdjusted")?"adjust":"direct";
                trace.WriteLine($"{mode} {inbound} {t} {i} {p:F3} {h:F3} {V(a,"currentDirection"):F3} {V(a,"taskNavigationDirection"):F3} {V(a,"homeVector"):F3} {intention:F3} {V(a,"trafficMovementIntention"):F3} {Pos(a)-p:F3} {dot:F2} {kind} {on} {Get(a,"trailPhase")} {Get(a,"trailRecoveryElapsed"):F2} {status} {V(a,"lastTrailSelection"):F3} {V(a,"preservedTrailHeading"):F3} {Get(a,"trailInterruptionReason")} {Get(a,"trafficEndReason")}");
            }
            finished=Array.TrueForAll(ants,a=>mode=="head"&&a==ants[0]?Pos(a).x<7:
                mode=="cross"&&a==ants[0]?Pos(a).y>17:Pos(a).x>21);
            if(lost||finished)break;
        }
        string result=$"TRAIL TRAFFIC {mode} {inbound} passes={passes} interruptions={interruptions} off={off} reverse={reverse} lost={lost} stall={maxWait} recovery={maxRecovery*.02f:F2}s newTrafficCells={newTrafficCells} end={string.Join("/",Array.ConvertAll(ants,a=>Pos(a).ToString()))}";
        Require(mode=="lost"?lost:finished&&!reverse&&!lost&&maxWait<150,result);
        if(mode=="lost")
        {
            Require(Get(ants[1],"currentState").ToString()==(inbound?"ReturningToNest":"Exploring"),result);
            Require(maxRecovery>=299&&maxRecovery<=301,result);
        }
        if(!inbound)Require(newTrafficCells==0,result);
        if(mode=="wide10")Require(passes>0&&off>0&&maxRecovery>0,result);
        if(mode=="overlap")Require(interruptions>0&&passes==0,result);
        if(mode=="catch"||mode=="queue")Require(interruptions==0,result);
        Debug.Log(result);
        foreach(var a in ants)UnityEngine.Object.DestroyImmediate(a.gameObject);
        UnityEngine.Object.DestroyImmediate(grid.gameObject);
    }
    // Repeat the crossing-branch catch-up with active colliders and real endpoints.
    // Remove each worker from the fixture only once it has collected or delivered.
    static void Arrivals(bool inbound)
    {
        var grid=Grid();
        Horizontal(grid,1,45,10);
        Vertical(grid,10,3,19);
        var target=new GameObject("Destination");
        var goal=new Vector2(22.5f,10.5f);
        target.transform.position=goal;
        NestStorage storage=null;
        if(inbound)
        {
            storage=target.AddComponent<NestStorage>();
            target.AddComponent<NestScent>().scentRadius=1.5f;
        }
        else
        {
            Set(target.AddComponent<FoodSource>(),"collectionTime",0f);
            target.AddComponent<FoodScent>().scentRadius=2;
            var collider=target.AddComponent<CircleCollider2D>();
            collider.isTrigger=true;
            collider.radius=.3f;
        }
        var ants=new AntMovement[2];
        for(int i=0;i<ants.Length;i++)
        {
            var a=ants[i]=Ant(grid,new Vector2(10-1.4f*i,10.08f),Vector2.right);
            a.GetComponent<CircleCollider2D>().radius=.4f;
            Set(a,"visionRadius",1.25f);
            Set(a,"homeVector",inbound?goal-Pos(a):Vector2.left*8);
            if(inbound)
            {
                Set(a,"nestStorage",storage);
                Set(a,"nestScent",target.GetComponent<NestScent>());
                Set(a,"nestPosition",goal);
                Set(a,"carriedFoodAmount",1f);
                State(a,"ReturningToNest");
            }
            a.enabled=true;
            Call(a,"TryBeginFoodTrailFollowing");
        }
        int arrivals=0;
        bool passed=false;
        var simulation=Physics2D.simulationMode;
        try
        {
            Physics2D.simulationMode=SimulationMode2D.Script;
            Physics2D.SyncTransforms();
            for(int t=0;t<800&&arrivals<2;t++)
            {
                ants[0].speed=t>=42&&t<130?0:1.4f;
                foreach(var a in ants)
                {
                    if(!a.isActiveAndEnabled)continue;
                    Call(a,"FixedUpdate");
                    passed|=B(a,"trafficPassing");
                    if(inbound?a.CarriedFoodAmount<=0:a.CarriedFoodAmount>0)
                    {
                        Require(Get(a,"trailTraffic").ToString()=="Normal","Stale interruption on arrival");
                        arrivals++;
                        a.gameObject.SetActive(false);
                    }
                }
                Physics2D.Simulate(.02f);
            }
            Require(passed&&arrivals==2&&(!inbound||storage.Sugar==2),
                $"Destination failure inbound={inbound} arrived={arrivals} pass={passed} at {Pos(ants[0])}/{Pos(ants[1])}");
            Debug.Log($"TRAIL TRAFFIC arrivals inbound={inbound} count={arrivals}");
        }
        finally
        {
            Physics2D.simulationMode=simulation;
            foreach(var a in ants)UnityEngine.Object.DestroyImmediate(a.gameObject);
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(grid.gameObject);
        }
    }

    static void Tick()
    {
        if(!Application.isPlaying||!SessionState.GetBool("FoodTrailTrafficValidation",false))return;
        Time.captureDeltaTime=.02f;
        if(Mathf.Abs(Time.deltaTime-.02f)>.00001f)return;
        SessionState.SetBool("FoodTrailTrafficValidation",false);
        try
        {
            using(var trace=new System.IO.StreamWriter("traffic.txt"))
            {
                trace.WriteLine("case inbound tick id position heading current task home intention requested delta alignment traffic onTrail phase elapsed status lastCandidate preserved reason end");
                foreach(bool inbound in new[]{false,true})
                    foreach(string mode in new[]{"wide","wide10","wide11","wide12","wide13","wide14","solo","catch","stop","edge","branch","head","overlap","queue","lost","similar","curve","cross","lateral"})
                        Scenario(mode,inbound,trace);
                Arrivals(false);
                Arrivals(true);
            }
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
