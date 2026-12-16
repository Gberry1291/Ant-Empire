using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class AntAvoidanceValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static AntAvoidanceValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("AntAvoidanceValidation",true);EditorApplication.EnterPlaymode();}
    static void Set(object target,string name,object value)=>target.GetType().GetField(name,Flags).SetValue(target,value);
    static object Get(object target,string name)=>target.GetType().GetField(name,Flags).GetValue(target);
    static void Call(object target,string name,params object[] args)=>target.GetType().GetMethod(name,Flags).Invoke(target,args);
    static void Require(bool valid,string message){if(!valid)throw new Exception(message);}
    static AntMovement Ant(Vector2 position,Vector2 heading,float radius=.15f)
    {
        var go=new GameObject("Avoidance test ant");go.layer=3;
        var ant=go.AddComponent<AntMovement>();ant.enabled=false;
        go.AddComponent<CircleCollider2D>().radius=radius;go.GetComponent<CircleCollider2D>().isTrigger=true;
        ant.GetComponent<Rigidbody2D>().position=position;
        Set(ant,"currentState",Enum.Parse(Get(ant,"currentState").GetType(),"FollowingScent"));
        Set(ant,"currentDirection",heading);Set(ant,"generalDirection",heading);Set(ant,"homeVector",Vector2.one*7);
        return ant;
    }
    static Vector2 Pos(AntMovement ant)=>ant.GetComponent<Rigidbody2D>().position;
    static void Move(AntMovement ant,Vector2 heading,bool border=false)
    {
        if(border)Call(ant,"ExecuteBorderStep",heading,ant.speed*Time.deltaTime);
        else Call(ant,"MoveWithObstacles",heading);
    }
    static void Clear()
    {
        foreach(var ant in UnityEngine.Object.FindObjectsByType<AntMovement>())UnityEngine.Object.DestroyImmediate(ant.gameObject);
        foreach(var obj in UnityEngine.Object.FindObjectsByType<GameObject>())if(obj.name=="Avoidance wall")UnityEngine.Object.DestroyImmediate(obj);
        Physics2D.SyncTransforms();
    }
    static void Tick()
    {
        if(!Application.isPlaying||!SessionState.GetBool("AntAvoidanceValidation",false))return;
        SessionState.SetBool("AntAvoidanceValidation",false);
        try
        {
            Require(Time.deltaTime>0,"No Play Mode delta");
            var a=Ant(Vector2.left*2,Vector2.right);var b=Ant(Vector2.right*2,Vector2.left);Physics2D.SyncTransforms();
            for(int i=0;i<350;i++)
            {
                Move(a,Vector2.right);Move(b,Vector2.left);Physics2D.SyncTransforms();
                Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Head-on clipping");
                Require(!(bool)Get(a,"isFollowingBorder")&&!(bool)Get(b,"isFollowingBorder"),"Ant triggered border following");
            }
            Require(Pos(a).x>1 && Pos(b).x < -1,"Head-on ants did not pass: "+Pos(a)+" "+Pos(b));
            Require((Vector2)Get(a,"homeVector")==Vector2.one*7 && (Vector2)Get(a,"generalDirection")==Vector2.right,"Avoidance overwrote goal");
            Debug.Log("ANT AVOIDANCE CHECK PASS: head-on passage, nonpenetration and goal preservation");Clear();

            a=Ant(Vector2.left*2,Vector2.right);b=Ant(Vector2.zero,Vector2.up,.5f);a.speed=30;
            b.speed=0; // The unstepped obstacle must report stationary to the priority solver.
            Physics2D.SyncTransforms();
            for(int i=0;i<25;i++){Move(a,Vector2.right);Physics2D.SyncTransforms();Require(Vector2.Distance(Pos(a),Pos(b))>=.669f,"High-speed stationary collider clipping");}
            Require(Pos(a).x>1,"High-speed mover could not pass stationary oversized collider");
            Debug.Log("ANT AVOIDANCE CHECK PASS: high-speed safety and stationary collider size");Clear();

            a=Ant(Vector2.zero,Vector2.up);b=Ant(Vector2.zero,Vector2.down);Physics2D.SyncTransforms();
            float previous=0;
            for(int i=0;i<80;i++)
            {
                Move(a,Vector2.up);Move(b,Vector2.down);Physics2D.SyncTransforms();float distance=Vector2.Distance(Pos(a),Pos(b));
                if(previous<.32f)Require(distance+.0001f>=previous,"Initial overlap deepened");previous=distance;
            }
            Require(previous>=.319f,"Coincident ants failed to separate");
            Debug.Log("ANT AVOIDANCE CHECK PASS: stable coincident overlap recovery");Clear();

            var wall=new GameObject("Avoidance wall");wall.layer=6;wall.transform.position=Vector2.zero;
            var box=wall.AddComponent<BoxCollider2D>();box.size=new Vector2(.2f,20);
            a=Ant(new Vector2(-.3f,-2),Vector2.up);b=Ant(new Vector2(-.3f,2),Vector2.down);
            Set(a,"isFollowingBorder",true);Set(b,"isFollowingBorder",true);
            Set(a,"borderHeading",Vector2.up);Set(b,"borderHeading",Vector2.down);
            Physics2D.SyncTransforms();
            for(int i=0;i<350;i++)
            {
                Move(a,Vector2.up,true);Move(b,Vector2.down,true);Physics2D.SyncTransforms();
                Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Border steps clipped another ant");
                Require(Vector2.Distance(box.ClosestPoint(Pos(a)),Pos(a))>=.149f && Vector2.Distance(box.ClosestPoint(Pos(b)),Pos(b))>=.149f,"Sidestep penetrated stick: tick="+i+" a="+Pos(a)+" b="+Pos(b)+" gapA="+Vector2.Distance(box.ClosestPoint(Pos(a)),Pos(a))+" gapB="+Vector2.Distance(box.ClosestPoint(Pos(b)),Pos(b)));
            }
            Require(Pos(a).y>1 && Pos(b).y < -1,"Opposing border steps failed to pass");
            Require((bool)Get(a,"isFollowingBorder")&&(bool)Get(b,"isFollowingBorder")&&(Vector2)Get(a,"borderHeading")==Vector2.up,"Peer avoidance abandoned detour");
            Debug.Log("ANT AVOIDANCE CHECK PASS: opposing border steps pass beside stick without clipping or losing mode");Clear();

            var ants=new AntMovement[6];var headings=new Vector2[6];
            for(int n=0;n<6;n++){float angle=n*Mathf.PI/3;Vector2 offset=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*1.2f;headings[n]=-offset.normalized;ants[n]=Ant(offset,headings[n]);}
            Physics2D.SyncTransforms();
            for(int i=0;i<400;i++)
            {
                for(int n=0;n<6;n++)Move(ants[n],headings[n]);Physics2D.SyncTransforms();
                for(int n=0;n<6;n++)for(int j=n+1;j<6;j++)Require(Vector2.Distance(Pos(ants[n]),Pos(ants[j]))>=.319f,"Group crossing clipped");
            }
            for(int n=0;n<6;n++)Require(Vector2.Dot(Pos(ants[n]),headings[n])>1,"Group ant remained stuck");
            Debug.Log("ANT AVOIDANCE CHECK PASS: six-ant crossing without clipping or permanent stalls");Clear();
            foreach(string mode in new[]{"Exploring","PersistentSearch","FollowingScent","ReturningToNest","FollowingNestScent","ReturningToFood"})
            {
                a=Ant(Vector2.left,Vector2.right);b=Ant(Vector2.zero,Vector2.up);
                Set(a,"currentState",Enum.Parse(Get(a,"currentState").GetType(),mode));
                Set(a,"homeVector",Vector2.right*7); // Align navigation intention with this direct motor test.
                if(mode=="Exploring"||mode=="PersistentSearch")
                {
                    var gridObject=new GameObject("Avoidance wall");gridObject.transform.position=new Vector2(-20,-20);
                    Set(a,"pheromoneGrid",gridObject.AddComponent<PheromoneGrid>());
                }
                Physics2D.SyncTransforms();
                for(int i=0;i<150;i++){Move(a,Vector2.right);Physics2D.SyncTransforms();Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Moving-state peer collision: "+mode);}
                Require(Pos(a).x>1,"Moving-state peer deadlock: "+mode);
                Require(Get(a,"currentState").ToString()==mode,"Peer adjustment changed behavior: "+mode);Clear();
            }
            Debug.Log("ANT AVOIDANCE CHECK PASS: shared adjustment works in all six moving behaviors");
            a=Ant(Vector2.left*20,Vector2.right);b=Ant(Vector2.right,Vector2.left);
            a.speed=20f/Time.deltaTime;b.speed=5f/Time.deltaTime;Physics2D.SyncTransforms();
            Move(a,Vector2.right);Vector2 firstPosition=Pos(a),secondStart=Pos(b);
            Move(b,Vector2.left); // Deliberately no transform/physics sync between ants.
            Vector2 segment=Pos(b)-secondStart;
            float fraction=segment.sqrMagnitude>0?Mathf.Clamp01(Vector2.Dot(firstPosition-secondStart,segment)/segment.sqrMagnitude):0;
            Require(Vector2.Distance(secondStart+segment*fraction,firstPosition)>=.319f,"Sequential high-speed peers tunneled before physics sync");
            Debug.Log("ANT AVOIDANCE CHECK PASS: sequential high-speed moves are safe before physics sync");Clear();
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
