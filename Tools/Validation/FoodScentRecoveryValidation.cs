using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class FoodScentRecoveryValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static FoodScentRecoveryValidation() { EditorApplication.update+=Tick; }
    public static void Run() { SessionState.SetBool("FoodScentRecoveryValidation",true);EditorApplication.EnterPlaymode(); }
    static void Set(object target,string name,object value)=>target.GetType().GetField(name,Flags).SetValue(target,value);
    static object Get(object target,string name)=>target.GetType().GetField(name,Flags).GetValue(target);
    static object Call(object target,string name,params object[] values)=>target.GetType().GetMethod(name,Flags).Invoke(target,values);
    static void Require(bool valid,string message) { if(!valid) throw new Exception(message); }
    static AntMovement Ant(FoodScent source,float x)
    {
        var ant=new GameObject("Recovery test ant").AddComponent<AntMovement>();ant.enabled=false;ant.speed=0;
        Set(ant,"currentState",Enum.Parse(Get(ant,"currentState").GetType(),"FollowingScent"));
        Set(ant,"trackedFoodScent",source);Set(ant,"generalDirection",Vector2.up);Set(ant,"desiredMovement",Vector2.right);
        ant.GetComponent<Rigidbody2D>().position=new Vector2(x,0);
        return ant;
    }
    static void Begin(AntMovement ant)
    {
        var wall=new GameObject("Recovery obstacle");wall.layer=6;
        wall.transform.position=ant.GetComponent<Rigidbody2D>().position+Vector2.right*.5f;
        wall.AddComponent<BoxCollider2D>().size=new Vector2(.1f,3);
        Physics2D.SyncTransforms();
        var hit=Physics2D.CircleCast(ant.GetComponent<Rigidbody2D>().position,.15f,Vector2.right,.8f,1<<6);
        Require(hit.collider!=null,"No entry obstacle for validation");Call(ant,"BeginBorder",hit);
        UnityEngine.Object.DestroyImmediate(wall);Physics2D.SyncTransforms();
    }
    static void Sample(AntMovement ant,float x)
    {
        ant.GetComponent<Rigidbody2D>().position=new Vector2(x,0);
        Set(ant,"scentCheckTimer",100f);Call(ant,"FollowScent");
    }
    static void Tick()
    {
        if(!Application.isPlaying || !SessionState.GetBool("FoodScentRecoveryValidation",false)) return;
        SessionState.SetBool("FoodScentRecoveryValidation",false);
        try
        {
            var source=new GameObject("Linear food scent").AddComponent<FoodScent>();source.scentRadius=10;source.scentStrength=2;
            var ant=Ant(source,8);Begin(ant);
            Require(Mathf.Abs((float)Get(ant,"minimumBorderFoodScent")-.4f)<.001f,"BeginBorder did not initialize minimum");
            Sample(ant,9);Require((bool)Get(ant,"isFollowingBorder") && Mathf.Abs((float)Get(ant,"minimumBorderFoodScent")-.2f)<.001f,"Weak positive scent minimum was not recorded");
            Sample(ant,8.6f);Require((bool)Get(ant,"isFollowingBorder"),"Insufficient recovery ended border mode");
            ant.transform.rotation=Quaternion.Euler(0,0,45);
            Sample(ant,7.8f);
            Require(!(bool)Get(ant,"isFollowingBorder") && (string)Get(ant,"lastDetourResult")=="Food scent recovered","Continuous-positive recovery failed exit");
            Vector2 heading=ant.transform.TransformDirection((Vector2)Get(ant,"generalDirection"));
            Require(Vector2.Dot(heading,Vector2.left)>.99f,"Exit did not use converted local gradient");
            Require(Mathf.Abs((float)Get(ant,"lastScentStrength")-source.GetScentStrength(ant.GetComponent<Rigidbody2D>().position))<.0001f && (float)Get(ant,"scentCheckTimer")==0,"Stale comparison baseline or timer on exit");
            ant.speed=2;Set(ant,"scentCheckTimer",100f);Call(ant,"FollowScent");
            Require(Vector2.Dot((Vector2)ant.transform.TransformDirection((Vector2)Get(ant,"generalDirection")),Vector2.left)>.99f,"First normal comparison reversed recovered heading");
            Debug.Log("RECOVERY CHECK PASS: positive-scent minimum, relative thresholds, rotated gradient handoff and first normal comparison");

            var strong=Ant(source,6);Begin(strong);Sample(strong,4);
            Require((bool)Get(strong,"isFollowingBorder"),"Minimum above 25 percent exited");
            var zero=Ant(source,11);Begin(zero);Sample(zero,9.5f);
            Require((bool)Get(zero,"isFollowingBorder"),"Tiny zero-to-positive encounter still triggers old exit");
            Sample(zero,8.9f);Require(!(bool)Get(zero,"isFollowingBorder"),"Recovery from zero failed");
            var center=Ant(source,9);Begin(center);Sample(center,0);
            Require((bool)Get(center,"isFollowingBorder"),"Zero local gradient reused an old heading");
            Debug.Log("RECOVERY CHECK PASS: weak-minimum requirement, zero-scent recovery threshold and no stale-heading fallback");

            var changed=Ant(source,9);Begin(changed);
            var other=new GameObject("Other source").AddComponent<FoodScent>();other.scentRadius=100;other.scentStrength=5;
            Set(changed,"trackedFoodScent",other);Sample(changed,8);
            Require((bool)Get(changed,"isFollowingBorder") && Mathf.Abs((float)Get(changed,"minimumBorderFoodScent")-other.GetScentStrength(new Vector2(8,0)))<.001f,"Source switch mixed minimum/scale");
            Set(changed,"currentState",Enum.Parse(Get(changed,"currentState").GetType(),"ReturningToNest"));
            Require(!(bool)Call(changed,"TryExitBorderOnFoodScentRecovery",5f) && (bool)Get(changed,"isFollowingBorder"),"Food recovery altered homing");
            Debug.Log("RECOVERY CHECK PASS: source isolation and homing guard");

            var clear=Ant(source,6);Begin(clear);Set(clear,"borderDistance",20f);Set(clear,"borderClearTime",100f);
            Call(clear,"MoveAlongBorder",.04f);
            Require((bool)Get(clear,"isFollowingBorder"),"Ordinary Useful route found exit remains enabled");
            Call(clear,"OnDisable");Require(!(bool)Get(clear,"isFollowingBorder"),"Safety cleanup failed");
            Debug.Log("RECOVERY CHECK PASS: ordinary exit disabled and safety cleanup retained");
            EditorApplication.Exit(0);
        }
        catch(Exception error) { Debug.LogException(error);EditorApplication.Exit(1); }
    }
}
