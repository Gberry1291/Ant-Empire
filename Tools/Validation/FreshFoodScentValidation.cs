using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class FreshFoodScentValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static FreshFoodScentValidation() { EditorApplication.update+=Tick; }
    public static void Run() { SessionState.SetBool("FreshFoodScentValidation",true);EditorApplication.EnterPlaymode(); }
    static void Set(object target,string name,object value)=>target.GetType().GetField(name,Flags).SetValue(target,value);
    static object Get(object target,string name)=>target.GetType().GetField(name,Flags).GetValue(target);
    static object Call(object target,string name,params object[] values)=>target.GetType().GetMethod(name,Flags).Invoke(target,values);
    static void Require(bool valid,string message) { if(!valid) throw new Exception(message); }
    static AntMovement Ant(string state)
    {
        var ant=new GameObject("Fresh scent test ant").AddComponent<AntMovement>();ant.enabled=false;ant.speed=0;
        Set(ant,"currentState",Enum.Parse(Get(ant,"currentState").GetType(),state));Set(ant,"generalDirection",Vector2.right);
        return ant;
    }
    static void Sample(AntMovement ant) { Set(ant,"scentCheckTimer",100f);Call(ant,"FollowScent"); }
    static void Tick()
    {
        if(!Application.isPlaying || !SessionState.GetBool("FreshFoodScentValidation",false)) return;
        SessionState.SetBool("FreshFoodScentValidation",false);
        try
        {
            var source=new GameObject("Local food scent").AddComponent<FoodScent>();source.transform.position=Vector2.right;source.scentRadius=10;
            var ant=Ant("FollowingScent");Set(ant,"trackedFoodScent",source);Call(ant,"CheckForFoodScent");
            Set(ant,"isFollowingBorder",true);Sample(ant);
            Require((bool)Get(ant,"isFollowingBorder"),"Continuous scent ended border mode");
            ant.GetComponent<Rigidbody2D>().position=new Vector2(30,0);Sample(ant);
            Require(!(bool)Get(ant,"hadDetectableFoodScent") && (bool)Get(ant,"isFollowingBorder"),"Scent loss failed to rearm encounter");
            ant.GetComponent<Rigidbody2D>().position=Vector2.zero;
            Vector2 goal=(Vector2)Get(ant,"generalDirection");Sample(ant);
            Require(!(bool)Get(ant,"isFollowingBorder") && (string)Get(ant,"lastDetourResult")=="Fresh food scent detected","Reacquisition failed to exit");
            Require(Get(ant,"currentState").ToString()=="FollowingScent" && (Vector2)Get(ant,"generalDirection")==goal,"Handoff reversed or changed behavior");
            Require(ant.NavigationStatus.Contains("Fresh food scent detected"),"Inspector reason missing");
            Set(ant,"isFollowingBorder",true);Sample(ant);
            Require((bool)Get(ant,"isFollowingBorder"),"Continuous encounter exited twice");
            var first=Ant("Exploring");Set(first,"isFollowingBorder",true);Call(first,"CheckForFoodScent");
            Require(!(bool)Get(first,"isFollowingBorder") && Get(first,"currentState").ToString()=="FollowingScent","Initial encounter failed handoff");
            var lost=Ant("Exploring");Call(lost,"CheckForFoodScent");lost.GetComponent<Rigidbody2D>().position=new Vector2(30,0);Call(lost,"CheckForFoodScent");
            Require(!(bool)Get(lost,"hadDetectableFoodScent"),"Normal detection failed to record scent absence");
            Debug.Log("FRESH SCENT CHECK PASS: continuous encounter, loss/reacquisition while FollowingScent, initial detection, no handoff reversal, inspector reason");
            EditorApplication.Exit(0);
        }
        catch(Exception error) { Debug.LogException(error);EditorApplication.Exit(1); }
    }
}
