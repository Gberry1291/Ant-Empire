using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class RouteTrafficValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static RouteTrafficValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("RouteTrafficValidation",true);EditorApplication.EnterPlaymode();}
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
        var body=ant.gameObject.AddComponent<CircleCollider2D>();body.radius=.1f;body.isTrigger=true;
        Set(ant,"pheromoneGrid",grid);Set(ant,"generalDirection",heading);Set(ant,"currentDirection",heading);
        Set(ant,"homeVector",-position);Set(ant,"maxDirectionErrorDegrees",0f);Set(ant,"maxDistanceErrorFraction",0f);
        Set(ant,"logFoodTrailDetection",false);Set(ant,"visionRadius",0f); // Isolate outside-vision trail behavior.
        ant.GetComponent<Rigidbody2D>().position=position;State(ant,"Exploring");return ant;
    }

    static bool B(AntMovement a,string key)=>(bool)Get(a,key);
    static void Encounter(string name,int count,Vector2 crossing,bool trail,bool loaded,bool stop)
    {
        var grid=Grid();
        var ants=new AntMovement[count+1];
        var center=new Vector2(20,20);
        for(int i=0;i<=count;i++)
        {
            Vector2 h=i==count?crossing:Vector2.right;
            float offset=name=="occupied"?(i==count?.15f:.48f):.8f+(i==count?0:i*.52f);
            var a=ants[i]=Ant(grid,center-h*offset,h);
            a.enabled=true;
            Set(a,"trafficIntention",h); Set(a,"nestPosition",center); a.maxExplorationDistance=40f;
            if(i<count||trail)
            {
                State(a,"FollowingFoodTrail");
                Set(a,"trailJoined",true);
                Set(a,"trailHeading",h);
            }
            if(loaded && i<count)Set(a,"carriedFoodAmount",1f);
        }
        int passes=0,wait=0,crossed=-1;
        float side=0,min=100;
        for(int tick=0;tick<350;tick++)
        {
            Physics2D.SyncTransforms();
            for(int i=0;i<=count;i++)
            {
                var a=ants[i];
                Vector2 h=i==count?crossing:Vector2.right;
                a.speed=i==0&&stop?(tick<8?1:tick<49?0:2):2;
                bool passing=B(a,"trafficPassing");
                var p=Pos(a);
                if(a.speed>0)Call(a,"CommitAntAwareMovement",h,a.speed*.02f);
                if(!passing&&B(a,"trafficPassing"))passes++;
                if(a.speed>0&&Pos(a)==p)wait++;
                if(i==count&&crossed<0&&Vector2.Dot(Pos(a)-center,h)>0f)crossed=tick;
                side=Mathf.Max(side,Mathf.Abs(Vector2.Dot(Pos(a)-center,Vector2.Perpendicular(h))));
                foreach(var b in ants)if(b!=a)min=Mathf.Min(min,Vector2.Distance(Pos(a),Pos(b)));
            }
        }
        bool clear=Array.TrueForAll(ants,a=>Vector2.Dot(Pos(a)-center,a==ants[count]?crossing:Vector2.right)>1);
        Debug.Log($"ROUTE {name} pass={passes} waitTicks={wait} lateral={side:F3} min={min:F3} clear={clear} crossed={crossed}");
        foreach(var a in ants)UnityEngine.Object.DestroyImmediate(a.gameObject);
        UnityEngine.Object.DestroyImmediate(grid.gameObject);
        Require(clear&&min>=.319f,"Blocked or unsafe "+name);
        if(name!="opposite")Require(passes==0&&wait>0&&side<.001f,"Unnecessary deviation "+name);
        if(name=="stream")Require(crossed<200,"Waited for the whole stream");
        if(name=="explorer"||name=="loaded")Require(crossed>20,"Lower priority entered first");
        if(name=="opposite")Require(passes>0,"Expected head-on passing");
    }

    static void RepeatedCrossing()
    {
        var grid=Grid();
        var center=new Vector2(10,10);
        var first=Ant(grid,center-Vector2.right*.5f,Vector2.right);
        var second=Ant(grid,center-Vector2.up*.5f,Vector2.up);
        first.enabled=second.enabled=true;
        second.maxExplorationDistance=40;
        State(first,"FollowingFoodTrail");
        Set(first,"trailJoined",true);
        Set(first,"trailHeading",Vector2.right);
        Set(first,"trafficIntention",Vector2.right);
        Physics2D.SyncTransforms();
        void Step()=>Call(second,"CommitAntAwareMovement",Vector2.up,.04f);
        Step();
        Require(ReferenceEquals(Get(second,"yieldTo"),first),"Missing agreement in reverse update order");
        first.enabled=false;
        Step();
        Require(Get(second,"yieldTo")==null,"Disabled peer retained");
        first.enabled=true;
        Set(first,"trailJoined",true);
        State(first,"FollowingFoodTrail");
        Step();
        Require(ReferenceEquals(Get(second,"yieldTo"),first),"Second encounter not recognized");
        // The priority worker remains blocked upstream and makes no progress.
        for(int i=0;i<125;i++)Step();
        Require(Pos(second).y>center.y,"Stalled priority worker prevented crossing");
        Debug.Log("ROUTE repeat, invalidation and stalled priority clearance passed");
        foreach(var o in new[]{first.gameObject,second.gameObject,grid.gameObject})UnityEngine.Object.DestroyImmediate(o);
    }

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
                        arrivals++;
                        a.gameObject.SetActive(false);
                    }
                }
                Physics2D.Simulate(.02f);
            }
            Require(arrivals==2&&(!inbound||storage.Sugar==2),
                $"Destination failure inbound={inbound} arrived={arrivals} pass={passed} at {Pos(ants[0])}/{Pos(ants[1])}");
            Debug.Log($"ROUTE arrivals inbound={inbound} count={arrivals}");
        }
        finally
        {
            Physics2D.simulationMode=simulation;
            foreach(var a in ants)UnityEngine.Object.DestroyImmediate(a.gameObject);
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(grid.gameObject);
        }
    }

    // Real triggers, normal sensing, collection and in-place turns. No seeded route or load.
    static void Cycles(bool together)
    {
        UnityEngine.Random.InitState(741);
        var grid=new GameObject("Grid").AddComponent<PheromoneGrid>();
        var nest=new GameObject("Nest");
        Vector2 origin=new Vector2(20,20);
        nest.transform.position=origin;
        var storage=nest.AddComponent<NestStorage>();
        var scent=nest.AddComponent<NestScent>();
        var food=new GameObject("Food");
        food.transform.position=origin+Vector2.right*(together?1.65f:1.2f);
        food.AddComponent<FoodSource>();
        food.AddComponent<FoodScent>();
        var shape=food.AddComponent<CircleCollider2D>();
        shape.radius=.35f;
        shape.isTrigger=true;
        var ants=new AntMovement[3];
        for(int i=0;i<ants.Length;i++)
        {
            var a=ants[i]=new GameObject("Worker").AddComponent<AntMovement>();
            a.gameObject.layer=3;
            var circle=a.gameObject.AddComponent<CircleCollider2D>();
            circle.radius=.1f;
            circle.isTrigger=true;
            Vector2 start=origin+(i==2?Vector2.left*.55f:Vector2.up*(i==0?.21f:-.21f));
            if(together)
            {
                a.nestArrivalRadius=1f;
                if(i<2)start+=Vector2.right*1.3f;
            }
            a.GetComponent<Rigidbody2D>().position=start;
            Set(a,"nestPosition",origin);
            Set(a,"nestStorage",storage);
            Set(a,"nestScent",scent);
            Set(a,"pheromoneGrid",grid);
            Set(a,"homeVector",origin-start);
            Set(a,"generalDirection",Vector2.right);
            Set(a,"currentDirection",Vector2.right);
        }
        var previous=Physics2D.simulationMode;
        int pickups=0,simultaneous=0,turns=0;
        int[] delivered=new int[ants.Length];
        try
        {
            Physics2D.simulationMode=SimulationMode2D.Script;
            Physics2D.SyncTransforms();
            for(int tick=0;tick<1500;tick++)
            {
                int collected=0;
                for(int i=0;i<ants.Length;i++)
                {
                    var a=ants[i];
                    bool loaded=a.IsLoaded;
                    Call(a,"FixedUpdate");
                    if(!loaded&&a.IsLoaded)collected++;
                    if(loaded&&!a.IsLoaded)delivered[i]++;
                    string state=Get(a,"currentState").ToString();
                    if(state=="OrientingForReturn")turns++;
                    if(state=="OrientingForReturn"||state=="Collecting")
                        Require(Get(a,"yieldTo")==null,"Stationary worker yielding");
                }
                if(tick%250==249)foreach(var ant in ants)Debug.Log($"WORKER {tick} {Pos(ant)} {Get(ant,"currentState")} {ant.TrafficStatus}");
                pickups+=collected;
                simultaneous=Math.Max(simultaneous,collected);
                Physics2D.Simulate(.02f);
                Call(grid,"Update");
            }
            Debug.Log($"ROUTE cycles together={together} 30s pickups={pickups} simultaneous={simultaneous} turnTicks={turns} deliveries={storage.Sugar} perWorker={string.Join("/",delivered)}");
            if(together)Require(simultaneous>=2,"Expected simultaneous collection");
            Require(turns>0&&Array.TrueForAll(delivered,n=>n>=2),"Repeated deliveries failed");
        }
        finally
        {
            Physics2D.simulationMode=previous;
            foreach(var a in ants)UnityEngine.Object.DestroyImmediate(a.gameObject);
            foreach(var o in new[]{food,nest,grid.gameObject})UnityEngine.Object.DestroyImmediate(o);
        }
    }

    static void Tick()
    {
        if(!Application.isPlaying||!SessionState.GetBool("RouteTrafficValidation",false))return;
        Time.captureDeltaTime=.02f;
        if(Mathf.Abs(Time.deltaTime-.02f)>.00001f)return;
        SessionState.SetBool("RouteTrafficValidation",false);
        try
        {
            Encounter("explorer",1,Vector2.up,false,false,false);
            Encounter("equal",1,Vector2.up,true,false,false);
            Encounter("loaded",1,Vector2.up,true,true,false);
            Encounter("oblique",1,new Vector2(-.3f,.954f).normalized,false,false,false);
            Encounter("four",4,Vector2.up,false,false,true);
            Encounter("stream",16,Vector2.up,false,true,false);
            Encounter("opposite",1,Vector2.left,true,true,false);
            Encounter("occupied",1,Vector2.up,false,false,false);
            Arrivals(false);
            Arrivals(true);
            Cycles(false);
            Cycles(true);
            RepeatedCrossing();
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
