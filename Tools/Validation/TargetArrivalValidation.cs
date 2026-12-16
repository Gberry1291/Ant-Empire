using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Isolated Play Mode checks for the controlled no-goal-clear-exit experiment.
[InitializeOnLoad]
public static class TargetArrivalValidation
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static TargetArrivalValidation() { EditorApplication.update += Tick; }
    public static void Run() { SessionState.SetBool("TargetArrivalValidation", true); EditorApplication.EnterPlaymode(); }
    static void Tick()
    {
        if (!Application.isPlaying || !SessionState.GetBool("TargetArrivalValidation", false)) return;
        SessionState.SetBool("TargetArrivalValidation", false); Checks();
    }
    static void Set(object target,string key,object value) => target.GetType().GetField(key,Flags).SetValue(target,value);
    static object Get(object target,string key) => target.GetType().GetField(key,Flags).GetValue(target);
    static object Call(object target,string key,params object[] args) => target.GetType().GetMethod(key,Flags).Invoke(target,args);
    static void Require(bool condition,string message) { if(!condition) throw new Exception(message); }
    static AntMovement Ant(string mode)
    {
        var go=new GameObject("Arrival test ant");go.layer=3;
        var ant=go.AddComponent<AntMovement>();ant.enabled=false;
        Set(ant,"currentState",Enum.Parse(typeof(AntMovement).GetField("currentState",Flags).FieldType,mode));
        Set(ant,"generalDirection",Vector2.right);Set(ant,"currentDirection",Vector2.right);
        Set(ant,"maxDirectionErrorDegrees",0f);Set(ant,"maxDistanceErrorFraction",0f);
        return ant;
    }
    static void Checks()
    {
        try
        {
            var ant=Ant("FollowingScent");var body=ant.GetComponent<Rigidbody2D>();
            var antContact=ant.gameObject.AddComponent<CircleCollider2D>();antContact.radius=.15f;antContact.isTrigger=true;
            var foodObject=new GameObject("Physical food");foodObject.transform.position=new Vector2(1,0);
            var food=foodObject.AddComponent<FoodSource>();Set(food,"collectionTime",0f);
            var foodContact=foodObject.AddComponent<CircleCollider2D>();foodContact.radius=.2f;foodContact.isTrigger=true;
            var scent=foodObject.AddComponent<FoodScent>();scent.scentRadius=10f;Set(ant,"trackedFoodScent",scent);
            Set(ant,"isFollowingBorder",true);
            Require(scent.GetScentStrength(body.position)>0,"Food scent setup failed");
            Call(ant,"CheckForFoodScent");
            Require((bool)Get(ant,"isFollowingBorder") && Get(ant,"currentState").ToString()=="FollowingScent","Food scent ended border mode");
            // Move into actual collider overlap and dispatch real Physics2D callbacks.
            ant.enabled=true;
            var simulationMode=Physics2D.simulationMode;Physics2D.simulationMode=SimulationMode2D.Script;
            body.position=new Vector2(1,0);Physics2D.SyncTransforms();Physics2D.Simulate(Time.fixedDeltaTime);
            Physics2D.simulationMode=simulationMode;
            Require(Get(ant,"currentState").ToString()=="Collecting" && !(bool)Get(ant,"isFollowingBorder"),"Physical food contact did not interrupt border following");
            Require((string)Get(ant,"lastDetourResult")=="Food reached","Food arrival reason missing");
            Set(ant,"homeVector",-body.position); // Match the test placement to the existing PI origin.
            Vector2 contactPosition=body.position;
            Call(ant,"FixedUpdate");
            Require(body.position==contactPosition && ant.CarriedFoodAmount==1f && food.RemainingAmount==99f,"Collection failed or moved on collection tick");
            Require(Get(ant,"currentState").ToString()=="OrientingForReturn","Missing return orientation");
            for(int i=0;i<500 && Get(ant,"currentState").ToString()=="OrientingForReturn";i++)
            {
                Call(ant,"FixedUpdate");
                Require(body.position==contactPosition && ant.CarriedFoodAmount==1f,"Orientation moved or lost food");
            }
            Require(Get(ant,"currentState").ToString()=="ReturningToNest","Existing food return transition failed");
            Debug.Log("TARGET CHECK PASS: scent alone retains border; real contact collects without extra movement");

            var storage=new GameObject("Storage").AddComponent<NestStorage>();Set(ant,"nestStorage",storage);
            Set(ant,"nestPosition",Vector2.zero);Set(ant,"homeVector",Vector2.left*.1f);
            Set(ant,"isFollowingBorder",true);body.position=new Vector2(.1f,0);
            Vector2 arrivalPosition=body.position;Call(ant,"FixedUpdate");
            Require(!(bool)Get(ant,"isFollowingBorder") && storage.Sugar==1f && ant.CarriedFoodAmount==0f,"Nest arrival/deposit failed");
            Require(body.position==arrivalPosition,"Extra movement on nest arrival tick");
            Debug.Log("TARGET CHECK PASS: confirmed nest arrival clears border and deposits once without movement");
            var nestScent=new GameObject("Nest scent").AddComponent<NestScent>();nestScent.scentRadius=10;
            var returning=Ant("ReturningToNest");returning.GetComponent<Rigidbody2D>().position=new Vector2(2,0);
            Set(returning,"nestScent",nestScent);Set(returning,"homeVector",new Vector2(-2,0));Set(returning,"isFollowingBorder",true);
            Call(returning,"FixedUpdate");
            Require((bool)Get(returning,"isFollowingBorder") && Get(returning,"currentState").ToString()=="FollowingNestScent","Nest scent radius treated as arrival");
            Debug.Log("TARGET CHECK PASS: nest scent alone does not terminate border mode");

            // Artificially established boundary, clear goal: ordinary exit stays disabled.
            var following=Ant("FollowingScent");Set(following,"trackedFoodScent",scent);Set(following,"isFollowingBorder",true);
            Set(following,"borderHeading",Vector2.up);Set(following,"borderSide",1);Set(following,"borderDistance",10f);
            Set(following,"borderClearTime",10f);Set(following,"borderAnchorPending",true);
            Call(following,"MoveAlongBorder",.04f);
            Require((bool)Get(following,"isFollowingBorder"),"Ordinary goal-clear exit was restored");
            Debug.Log("TARGET CHECK PASS: clear goal does not end the experimental border commitment");

            // Seed valid loop evidence and let the normal loop condition evaluate it.
            var loopAnt=Ant("FollowingScent");var loopBody=loopAnt.GetComponent<Rigidbody2D>();loopBody.position=new Vector2(20,0);
            var wall=new GameObject("Loop wall");wall.layer=6;wall.transform.position=new Vector2(20.35f,0);wall.AddComponent<BoxCollider2D>().size=new Vector2(.2f,4);
            Set(loopAnt,"isFollowingBorder",true);Set(loopAnt,"borderSide",1);Set(loopAnt,"borderHeading",Vector2.down);
            Set(loopAnt,"borderNormal",Vector2.left);Set(loopAnt,"borderStartPosition",loopBody.position);
            Set(loopAnt,"borderStartDirection",Vector2.down);Set(loopAnt,"borderGoalDirection",Vector2.right);
            Set(loopAnt,"borderGoalCheckTime",100f);Set(loopAnt,"borderBehavior",Get(loopAnt,"currentState"));
            Set(loopAnt,"borderDistance",10f);Set(loopAnt,"borderLeftStart",true);Set(loopAnt,"borderAnchorPending",false);
            Physics2D.SyncTransforms();Call(loopAnt,"MoveAlongBorder",.04f);
            Require(!(bool)Get(loopAnt,"isFollowingBorder") && (string)Get(loopAnt,"lastDetourResult")=="Likely unsuccessful loop","Loop detection no longer terminates attempt");
            Debug.Log("TARGET CHECK PASS: existing loop condition still ends unsuccessful detour");
            Set(loopAnt,"isFollowingBorder",true);Call(loopAnt,"OnDisable");Require(!(bool)Get(loopAnt,"isFollowingBorder"),"Disable cleanup failed");
            Set(loopAnt,"isFollowingBorder",true);Set(loopAnt,"currentState",Enum.Parse(Get(loopAnt,"currentState").GetType(),"ShouldBeHome"));
            Call(loopAnt,"FixedUpdate");Require(!(bool)Get(loopAnt,"isFollowingBorder"),"Stationary safety cleanup failed");
            Debug.Log("TARGET CHECK PASS: disable and paused-behavior safety exits remain active");
            EditorApplication.Exit(0);
        }
        catch(Exception error) { Debug.LogException(error);EditorApplication.Exit(1); }
    }
}
