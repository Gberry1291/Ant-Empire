using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class ReturnHomeExitValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static ReturnHomeExitValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("ReturnHomeExitValidation",true);EditorApplication.EnterPlaymode();}
    static void Set(object target,string name,object value)=>target.GetType().GetField(name,Flags).SetValue(target,value);
    static object Get(object target,string name)=>target.GetType().GetField(name,Flags).GetValue(target);
    static object Call(object target,string name,params object[] args)=>target.GetType().GetMethod(name,Flags).Invoke(target,args);
    static void Require(bool valid,string message){if(!valid)throw new Exception(message);}
    static AntMovement Ant(string mode="ReturningToNest")
    {
        var ant=new GameObject("Home exit ant").AddComponent<AntMovement>();ant.enabled=false;
        Set(ant,"currentState",Enum.Parse(Get(ant,"currentState").GetType(),mode));
        Set(ant,"homeVector",Vector2.right*2);Set(ant,"currentDirection",Vector2.up);Set(ant,"generalDirection",Vector2.right);
        Set(ant,"maxDirectionErrorDegrees",0f);Set(ant,"maxDistanceErrorFraction",0f);
        Set(ant,"isFollowingBorder",true);Set(ant,"borderSide",1);Set(ant,"borderHeading",Vector2.up);
        Set(ant,"borderEntryHomeDistance",3f);Set(ant,"borderDistance",1f);Set(ant,"borderClearTime",1f);
        Set(ant,"borderBehavior",Get(ant,"currentState"));Set(ant,"borderGoalDirection",Vector2.up);
        Set(ant,"borderGoalCheckTime",100f);Set(ant,"borderAnchorPending",true);
        if(mode=="Exploring")
        {
            var gridObject=new GameObject("Home exit test grid");gridObject.transform.position=new Vector2(-20,-20);
            Set(ant,"pheromoneGrid",gridObject.AddComponent<PheromoneGrid>());
        }
        return ant;
    }
    static void CheckBlockedExit(string field,object value)
    {
        var ant=Ant();Set(ant,field,value);Call(ant,"MoveAlongBorder",.04f);
        Require((bool)Get(ant,"isFollowingBorder"),"Exit ignored gate: "+field);
        UnityEngine.Object.DestroyImmediate(ant.gameObject);
    }
    static void Tick()
    {
        if(!Application.isPlaying||!SessionState.GetBool("ReturnHomeExitValidation",false))return;
        SessionState.SetBool("ReturnHomeExitValidation",false);
        try
        {
            var ant=Ant();Call(ant,"MoveAlongBorder",.04f);
            Require(!(bool)Get(ant,"isFollowingBorder")&&(string)Get(ant,"lastDetourResult")=="Useful route found","Clear progressed home route failed to exit");
            Require(ant.GetComponent<Rigidbody2D>().position.x>0 && Mathf.Abs(ant.GetComponent<Rigidbody2D>().position.y)<.001f,"Exit used cached heading instead of current PI home vector");
            UnityEngine.Object.DestroyImmediate(ant.gameObject);
            CheckBlockedExit("borderEntryHomeDistance",2f);
            CheckBlockedExit("borderEntryHomeDistance",2.1f);
            CheckBlockedExit("borderDistance",0f);
            CheckBlockedExit("borderClearTime",0f);
            var wall=new GameObject("Home wall");wall.layer=6;wall.transform.position=new Vector2(.4f,0);wall.AddComponent<BoxCollider2D>().size=new Vector2(.1f,4);Physics2D.SyncTransforms();
            ant=Ant();Call(ant,"MoveAlongBorder",.04f);Require((bool)Get(ant,"isFollowingBorder"),"Blocked home direction exited");
            UnityEngine.Object.DestroyImmediate(ant.gameObject);UnityEngine.Object.DestroyImmediate(wall);Physics2D.SyncTransforms();
            foreach(string mode in new[]{"FollowingScent","FollowingNestScent","Exploring"})
            {
                ant=Ant(mode);Set(ant,"borderGoalDirection",Vector2.right);Call(ant,"MoveAlongBorder",.04f);
                Require((bool)Get(ant,"isFollowingBorder"),"Goal-clear exit incorrectly enabled for "+mode);
                UnityEngine.Object.DestroyImmediate(ant.gameObject);
            }
            Debug.Log("HOME EXIT CHECK PASS: clear current PI goal, progress/noise, distance/confirmation, blocked route, and behavior gates");

            ant=Ant();Set(ant,"isFollowingBorder",false);Set(ant,"homeVector",new Vector2(5,0));Set(ant,"nestPosition",new Vector2(5,0));
            Set(ant,"carriedFoodAmount",1f);Set(ant,"currentDirection",Vector2.right);Set(ant,"borderClearTime",0f);
            wall=new GameObject("Home wall");wall.layer=6;wall.transform.position=new Vector2(2,0);wall.AddComponent<BoxCollider2D>().size=new Vector2(.2f,4);Physics2D.SyncTransforms();
            bool entered=false,exited=false;
            for(int i=0;i<10000;i++)
            {
                Vector2 beforeHome=(Vector2)Get(ant,"homeVector");bool beforeBorder=(bool)Get(ant,"isFollowingBorder");
                Call(ant,"FixedUpdate");Physics2D.SyncTransforms();
                bool border=(bool)Get(ant,"isFollowingBorder");
                if(!entered&&border){entered=true;Require(Mathf.Abs((float)Get(ant,"borderEntryHomeDistance")-beforeHome.magnitude)<.001f,"Entry distance snapshot incorrect");}
                Require(Vector2.Distance((Vector2)Get(ant,"homeVector"),new Vector2(5,0)-ant.GetComponent<Rigidbody2D>().position)<.002f,"PI no longer reflects actual motion");
                if(entered&&beforeBorder&&!border&&(string)Get(ant,"lastDetourResult")=="Useful route found"){exited=true;break;}
            }
            Require(exited&&ant.CarriedFoodAmount==1f&&Get(ant,"currentState").ToString()=="ReturningToNest","Loaded ant did not complete home detour exit");
            Debug.Log("HOME EXIT CHECK PASS: loaded stick detour, entry snapshot, current progress and actual PI");
            UnityEngine.Object.DestroyImmediate(ant.gameObject);UnityEngine.Object.DestroyImmediate(wall);Physics2D.SyncTransforms();

            ant=Ant();Set(ant,"carriedFoodAmount",1f);Set(ant,"homeVector",Vector2.right*2);Set(ant,"borderEntryHomeDistance",1f);
            Set(ant,"borderHeading",Vector2.down);Set(ant,"borderStartDirection",Vector2.down);Set(ant,"borderStartPosition",Vector2.zero);
            Set(ant,"borderDistance",10f);Set(ant,"borderLeftStart",true);Set(ant,"borderAnchorPending",false);
            wall=new GameObject("Home wall");wall.layer=6;wall.transform.position=new Vector2(.35f,0);wall.AddComponent<BoxCollider2D>().size=new Vector2(.2f,4);Physics2D.SyncTransforms();
            Call(ant,"MoveAlongBorder",.04f);
            Require(!(bool)Get(ant,"isFollowingBorder")&&(string)Get(ant,"lastDetourResult")=="Likely unsuccessful loop"&&ant.CarriedFoodAmount==1f&&Get(ant,"currentState").ToString()=="ReturningToNest","Loop fallback lost delivery goal");
            Debug.Log("HOME EXIT CHECK PASS: insufficient-progress loop fallback preserves food and homing");
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
