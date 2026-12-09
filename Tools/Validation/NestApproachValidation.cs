using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
[InitializeOnLoad]
public static class NestApproachValidation
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static NestApproachValidation(){EditorApplication.update+=Tick;}
    public static void Probe(){SessionState.SetString("NestApproachValidation","probe");EditorApplication.EnterPlaymode();}
    public static void Run(){SessionState.SetString("NestApproachValidation","run");EditorApplication.EnterPlaymode();}
    static void Set(object o,string k,object v)=>o.GetType().GetField(k,F).SetValue(o,v);
    static object Get(object o,string k)=>o.GetType().GetField(k,F).GetValue(o);
    static object Call(object o,string k,params object[] a)=>o.GetType().GetMethod(k,F).Invoke(o,a);
    static void Require(bool b,string s){if(!b)throw new Exception(s);}
    static Vector2 Pos(AntMovement a)=>a.GetComponent<Rigidbody2D>().position;
    static void State(AntMovement a,string s)=>Set(a,"currentState",Enum.Parse(Get(a,"currentState").GetType(),s));
    static PheromoneGrid Grid(){var o=new GameObject("NestApproachGrid");o.transform.position=new Vector2(-30,-30);var g=o.AddComponent<PheromoneGrid>();g.foodTrailEvaporationRate=0;return g;}
    static NestStorage Nest(Vector2 p){var o=new GameObject("NestApproachNest");o.transform.position=p;var n=o.AddComponent<NestStorage>();o.AddComponent<NestScent>().scentRadius=.1f;return n;}
    static AntMovement Ant(PheromoneGrid g,NestStorage n,Vector2 p,Vector2 d,string state="ReturningToNest")
    {
        var a=new GameObject("NestApproachAnt").AddComponent<AntMovement>();a.enabled=false;a.gameObject.layer=3;a.GetComponent<Rigidbody2D>().position=p;
        Set(a,"pheromoneGrid",g);Set(a,"nestStorage",n);Set(a,"nestScent",n.GetComponent<NestScent>());Set(a,"nestPosition",(Vector2)n.transform.position);Set(a,"homeVector",Vector2.right*20);State(a,state);
        Set(a,"carriedFoodAmount",1f);Set(a,"currentDirection",d);Set(a,"generalDirection",d);Set(a,"maxDirectionErrorDegrees",0f);Set(a,"maxDistanceErrorFraction",0f);Set(a,"logVisionEvents",false);Set(a,"logFoodTrailDetection",false);return a;
    }
    static void Step(AntMovement a){Call(a,"FixedUpdate");Physics2D.SyncTransforms();}
    static void Clear(){foreach(var o in UnityEngine.Object.FindObjectsByType<GameObject>())if(o.name.StartsWith("NestApproach"))UnityEngine.Object.DestroyImmediate(o);Physics2D.SyncTransforms();}
    static void Tick(){string s=SessionState.GetString("NestApproachValidation","");if(!Application.isPlaying||s=="")return;SessionState.SetString("NestApproachValidation","");try{if(s=="probe")Probes();else Tests();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    static void Probes()
    {
        var g=Grid();var n=Nest(Vector2.zero);var a=Ant(g,n,new Vector2(0,1.2f),Vector2.right,"FollowingFoodTrail");Set(a,"trailReturningHome",true);Call(a,"UpdateVision");Debug.Log("NEST PROBE: inside full radius at 1.2, target="+Get(a,"visualTargetKind"));
        a.GetComponent<Rigidbody2D>().position=new Vector2(0,1);Set(a,"visionCheckTimer",.08f);Call(a,"UpdateVision");Debug.Log("NEST PROBE: at 1 unit with pending scan, target="+Get(a,"visualTargetKind"));Clear();
        g=Grid();n=Nest(new Vector2(5,3));a=Ant(g,n,new Vector2(5.1f,3),Vector2.left);Call(a,"Start");Debug.Log("NEST PROBE: relocated nest, arrival="+Call(a,"CheckNestArrival")+" arrivalAnchor="+Get(a,"nestPosition")+" visualAnchor="+n.transform.position);Clear();
    }

    static void Body(AntMovement a){a.gameObject.AddComponent<CircleCollider2D>().radius=.15f;a.GetComponent<CircleCollider2D>().isTrigger=true;}
    static bool Select(AntMovement a,bool initial,out Vector2 direction){object[] args={initial,null};bool b=(bool)Call(a,"TrySelectFoodTrailDirection",args);direction=(Vector2)args[1];return b;}
    static void Tests()
    {
        foreach(string state in new[]{"ReturningToNest","FollowingNestScent","ShouldBeHome","FollowingFoodTrail"})
        {
            var g=Grid();var n=Nest(Vector2.zero);var a=Ant(g,n,new Vector2(0,1.2f),Vector2.right,state);Set(a,"trailReturningHome",true);Set(a,"visionCheckTimer",100f);Call(a,"UpdateVision");
            Require(Get(a,"visualTargetKind").ToString()=="Nest","Nest scan missed full-radius/pending-timer case: "+state);Clear();
        }
        Debug.Log("NEST APPROACH CHECK PASS: all returning modes acquire full-radius nest contact immediately despite pending timer");

        for(int i=0;i<12;i++)
        {
            var g=Grid();var n=Nest(Vector2.zero);Vector2 radial=Quaternion.Euler(0,0,i*30)*Vector2.right;var a=Ant(g,n,radial*1.2f,radial,i%2==0?"FollowingNestScent":"ReturningToNest");
            Set(a,"homeVector",radial*20);Set(a,"visionCheckTimer",100f);Vector2 start=Pos(a),estimate=(Vector2)Get(a,"homeVector");
            for(int k=0;k<400&&n.Sugar==0;k++)
            {
                Step(a);Require(Pos(a).magnitude<=1.21f,"Visual approach wandered away from nest");
                if(n.Sugar==0)Require(Vector2.Distance((Vector2)Get(a,"homeVector"),estimate-(Pos(a)-start))<.001f,"Visual approach overwrote PI estimate");
            }
            Require(n.Sugar==1&&a.CarriedFoodAmount==0,"Inaccurate-estimate approach failed angle="+i*30+" pos="+Pos(a));Require(a.nestArrivalRadius==.3f,"Arrival radius enlarged");Clear();
        }
        Debug.Log("NEST APPROACH CHECK PASS: twelve directions deliver with inaccurate home vectors, unchanged arrival radius and actual-displacement PI");

        {
            var g=Grid();g.transform.position=new Vector2(-30,-30.3f);var n=Nest(Vector2.zero);for(int x=-10;x<20;x++)g.AddFoodTrailPheromone(new Vector2(x+.5f,1.2f),.6f);
            var a=Ant(g,n,new Vector2(-4,1.2f),Vector2.right);Set(a,"visionCheckTimer",100f);Call(a,"UpdateFoodTrailDetection");Require(Get(a,"currentState").ToString()=="FollowingFoodTrail","Inefficient inbound fixture failed to join");
            bool saw=false;float maximumX=-4;for(int k=0;k<700&&n.Sugar==0;k++){Step(a);saw|=(bool)Get(a,"visualNavigationActive");maximumX=Mathf.Max(maximumX,Pos(a).x);}
            Require(saw&&n.Sugar==1&&maximumX<1.5f,"Visible nest did not override ten-unit overshoot branch: "+Pos(a));
            Require(Mathf.Abs(g.GetFoodTrailStrength(new Vector2(8.5f,1.2f))-.6f)<.0001f,"Unused detour reinforced");g.foodTrailEvaporationRate=.01f/3f;Call(g,"EvaporateFoodTrails",1000f);Require(g.GetFoodTrailStrength(new Vector2(8.5f,1.2f))==0,"Unused detour did not evaporate");Clear();
        }
        Debug.Log("NEST APPROACH CHECK PASS: established inefficient inbound branch yields to nest vision, unused overshoot stays unreinforced and evaporates");

        {
            var g=Grid();var n=Nest(Vector2.zero);var a=Ant(g,n,new Vector2(0,1.2f),Vector2.down);Body(a);var peer=Ant(g,n,new Vector2(0,.45f),Vector2.up,"Collecting");Body(peer);Set(peer,"carriedFoodAmount",0f);peer.speed=0;Physics2D.SyncTransforms();
            for(int k=0;k<700&&n.Sugar==0;k++){Step(a);Require(Vector2.Distance(Pos(a),Pos(peer))>=.319f,"Nest traffic overlapped");}
            Require(n.Sugar==1,"Nest traffic lost visual objective: "+Pos(a));Clear();
        }
        Debug.Log("NEST APPROACH CHECK PASS: stationary traffic near entrance passes safely and visual return still delivers");

        {
            var g=Grid();var n=Nest(Vector2.zero);var a=Ant(g,n,new Vector2(-1,.4f),Vector2.right);Set(a,"homeVector",-Pos(a));
            var wall=new GameObject("NestApproachWall");wall.layer=6;wall.transform.position=new Vector2(-.5f,0);var box=wall.AddComponent<BoxCollider2D>();box.size=new Vector2(.1f,1f);Physics2D.SyncTransforms();
            Call(a,"UpdateVision");Require(Get(a,"visualTargetKind").ToString()=="None","Occluded nest acquired");bool detour=false;
            for(int k=0;k<1000&&n.Sugar==0;k++){Step(a);detour|=(bool)Get(a,"isFollowingBorder");Require(Vector2.Distance(Pos(a),box.ClosestPoint(Pos(a)))>=.149f,"Nest detour clipped obstacle");}
            Require(detour&&n.Sugar==1,"Partially obstructed nest did not deliver: "+Pos(a));Clear();
        }
        Debug.Log("NEST APPROACH CHECK PASS: occluded nest remains hidden, safe perimeter detour exposes a clear approach and delivers");

        {
            var g=Grid();var n=Nest(new Vector2(5,3));var a=Ant(g,n,new Vector2(5.1f,3),Vector2.left);Call(a,"Start");Require(Vector2.Distance((Vector2)Get(a,"nestPosition"),n.transform.position)<.001f,"Initialization uses origin instead of nest");
            Step(a);Require(n.Sugar==1,"Relocated nest vision/arrival disagree");Clear();
        }
        Debug.Log("NEST APPROACH CHECK PASS: non-origin nest uses matching visual/arrival anchors and deposits normally");

        {
            var g=Grid();var n=Nest(Vector2.zero);for(int x=-4;x<16;x++)g.AddFoodTrailPheromone(new Vector2(x+.5f,.1f),.6f);var a=Ant(g,n,Vector2.zero,Vector2.left,"Exploring");Set(a,"carriedFoodAmount",0f);Set(a,"hasRememberedFood",true);Set(a,"rememberedFoodDestination",Vector2.right*10);Set(a,"homeVector",Vector2.zero);Set(a,"trailReturningHome",false);
            Require(Select(a,true,out var chosen)&&chosen.x>.9f,"Zero-vector departure ignored remembered food direction");a.GetComponent<Rigidbody2D>().position=new Vector2(1.1f,.1f);Set(a,"hasRememberedFood",false);Set(a,"currentDirection",Vector2.left);
            Require(Select(a,true,out chosen)&&chosen.x>.8f,"Visible-nest departure chose an immediate returning branch");Clear();
        }
        Debug.Log("NEST APPROACH CHECK PASS: outgoing polarity uses food memory at zero PI and avoids immediate return toward locally visible nest");

        {
            var g=Grid();g.cellSize=.25f;g.width=g.height=240;Call(g,"Awake");var n=Nest(new Vector2(0,.125f));for(int x=-8;x<40;x++)g.AddFoodTrailPheromone(new Vector2(x*.25f+.125f,.125f),.6f);
            var a=Ant(g,n,new Vector2(1.125f,.125f),Vector2.left,"FollowingFoodTrail");Set(a,"carriedFoodAmount",0f);Set(a,"trailReturningHome",false);Set(a,"trailJoined",true);Set(a,"trailHeading",Vector2.left);Set(a,"trailTravelDistance",10f);Set(a,"homeVector",Vector2.left);Set(a,"trailResumeState",Enum.Parse(Get(a,"currentState").GetType(),"ReturningToFood"));Set(a,"rememberedFoodDestination",Vector2.right*10);
            Call(a,"FollowFoodTrail");Require(Get(a,"currentState").ToString()=="ReturningToFood","Outgoing return-to-nest branch was followed");Require(g.GetFoodTrailStrength(new Vector2(.625f,.125f))>.5f,"Incorrect trail deleted instead of abandoned");Clear();
        }
        Debug.Log("NEST APPROACH CHECK PASS: local trail returning into visible entrance is abandoned for existing food memory without deleting pheromone");
    }
}
