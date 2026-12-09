using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class FoodTrailValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static FoodTrailValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("FoodTrailValidation",true);EditorApplication.EnterPlaymode();}
    static void Set(object target,string name,object value)=>target.GetType().GetField(name,Flags).SetValue(target,value);
    static object Get(object target,string name)=>target.GetType().GetField(name,Flags).GetValue(target);
    static object Call(object target,string name,params object[] args)=>target.GetType().GetMethod(name,Flags).Invoke(target,args);
    static void Require(bool valid,string message){if(!valid)throw new Exception(message);}
    static PheromoneGrid Grid()=>new GameObject("Trail test grid").AddComponent<PheromoneGrid>();
    static AntMovement Ant(PheromoneGrid grid,float load=1)
    {
        var ant=new GameObject("Trail test ant").AddComponent<AntMovement>();ant.enabled=false;
        Set(ant,"pheromoneGrid",grid);Set(ant,"carriedFoodAmount",load);
        Set(ant,"maxDirectionErrorDegrees",0f);Set(ant,"maxDistanceErrorFraction",0f);
        return ant;
    }
    static object State(AntMovement ant,string name)=>Enum.Parse(Get(ant,"currentState").GetType(),name);
    static void Drop(AntMovement ant,Vector2 start,Vector2 displacement,string state="ReturningToNest")=>Call(ant,"DepositFoodTrailForMovement",start,displacement,State(ant,state));
    static float Total(PheromoneGrid grid)
    {
        float sum=0;foreach(var cell in (GridCell[,])Get(grid,"cells"))sum+=cell.foodTrail;return sum;
    }
    static void Tick()
    {
        if(!Application.isPlaying||!SessionState.GetBool("FoodTrailValidation",false))return;
        SessionState.SetBool("FoodTrailValidation",false);
        try
        {
            var grid=Grid();Vector2 point=new Vector2(2.25f,2.25f);
            Require(Total(grid)==0,"New channel not empty");
            grid.AddExplorationPheromone(point,.3f);float explored=grid.GetExplorationStrength(point);
            grid.AddFoodTrailPheromone(point,.25f);Require(Mathf.Abs(grid.GetFoodTrailStrength(point)-.25f)<.0001f,"Deposit failed");
            grid.AddFoodTrailPheromone(point,.25f);Require(Mathf.Abs(grid.GetFoodTrailStrength(point)-.5f)<.0001f,"Reinforcement failed");
            grid.AddFoodTrailPheromone(point,100);Require(grid.GetFoodTrailStrength(point)==1,"Strength unbounded");
            Require(grid.GetFoodTrailStrength(point+Vector2.right)==0,"Trail diffused to neighbor");
            Require(grid.GetExplorationStrength(point)==explored,"Exploration changed");
            var cells=(GridCell[,])Get(grid,"cells");Require(cells[2,2].food==0&&cells[2,2].home==0,"Other channels changed");
            Call(grid,"EvaporateFoodTrails",2f/grid.foodTrailEvaporationRate);Require(Total(grid)==0,"Trail failed to disappear");
            Require(((System.Collections.Generic.List<int>)Get(grid,"activeFoodTrailCells")).Count==0,"Expired cell remained active");
            grid.AddFoodTrailPheromone(point,.25f);Require(grid.GetFoodTrailStrength(point)>.2f,"Expired cell could not reactivate");
            Debug.Log("FOOD TRAIL CHECK PASS: empty channel, reinforcement/cap, no diffusion, channel isolation, expiry/reactivation");

            var coarse=Grid();var fine=Grid();coarse.AddFoodTrailPheromone(point,1);fine.AddFoodTrailPheromone(point,1);
            Call(coarse,"EvaporateFoodTrails",10f);for(int i=0;i<100;i++)Call(fine,"EvaporateFoodTrails",.1f);
            Require(Mathf.Abs(coarse.GetFoodTrailStrength(point)-fine.GetFoodTrailStrength(point))<.0001f,"Frame-rate dependent evaporation");
            coarse=Grid();fine=Grid();var fast=Ant(coarse);var slow=Ant(fine);
            Drop(fast,new Vector2(.25f,.25f),Vector2.right*4);
            for(int i=0;i<32;i++)Drop(slow,new Vector2(.25f+i*.125f,.25f),Vector2.right*.125f);
            for(int x=0;x<6;x++)Require(Mathf.Abs(coarse.GetFoodTrailStrength(new Vector2(x+.25f,.25f))-fine.GetFoodTrailStrength(new Vector2(x+.25f,.25f)))<.0001f,"Distance deposition depends on step size");
            float prior=Total(coarse);var reinforcement=Ant(coarse);Drop(reinforcement,new Vector2(.25f,.25f),Vector2.right*4);
            Require(Total(coarse)>prior,"Second ant failed to reinforce");
            Debug.Log("FOOD TRAIL CHECK PASS: time-independent evaporation and distance-based deposition across multiple ants");

            var excluded=Grid();var empty=Ant(excluded,0);Drop(empty,point,Vector2.right*3);
            var loaded=Ant(excluded);Drop(loaded,point,Vector2.zero);
            foreach(string mode in new[]{"Exploring","PersistentSearch","FollowingScent","ReturningToFood","Collecting","AtNest"})Drop(loaded,point,Vector2.right*3,mode);
            Require(Total(excluded)==0,"Empty, stationary or non-return ant deposited");
            Set(loaded,"isFollowingBorder",true);Drop(loaded,point,Vector2.up*3,"FollowingNestScent");
            Require(Total(excluded)>0,"Loaded border/scent return failed deposition");
            prior=Total(excluded);Set(loaded,"carriedFoodAmount",0f);Drop(loaded,point,Vector2.right*3);
            Require(Total(excluded)==prior,"Deposition continued after food was lost/delivered");
            Debug.Log("FOOD TRAIL CHECK PASS: loaded-return-only gating, border independence and stop-on-unload");

            var routeGrid=Grid();routeGrid.foodTrailEvaporationRate=0;
            var ant=Ant(routeGrid,0);var body=ant.GetComponent<Rigidbody2D>();body.position=new Vector2(1,3);
            Set(ant,"homeVector",new Vector2(7,0));Set(ant,"nestPosition",new Vector2(8,3));Set(ant,"generalDirection",Vector2.right);Set(ant,"currentDirection",Vector2.right);
            var storage=new GameObject("Trail test storage").AddComponent<NestStorage>();storage.transform.position=new Vector2(8,3);Set(ant,"nestStorage",storage);
            var food=new GameObject("Trail test food").AddComponent<FoodSource>();Set(food,"collectionTime",0f);Set(ant,"contactedFoodSource",food);Set(ant,"currentState",State(ant,"Collecting"));
            Call(ant,"FixedUpdate");Require(ant.CarriedFoodAmount==1&&Total(routeGrid)==0,"Collection did not load or deposited while stationary");
            var wall=new GameObject("Trail test wall");wall.layer=6;wall.transform.position=new Vector2(4,3);wall.AddComponent<BoxCollider2D>().size=new Vector2(.2f,4);Physics2D.SyncTransforms();
            bool border=false;
            for(int i=0;i<10000&&ant.CarriedFoodAmount>0;i++)
            {
                Call(ant,"FixedUpdate");Physics2D.SyncTransforms();border|=(bool)Get(ant,"isFollowingBorder");
            }
            Require(border&&storage.Sugar==1&&ant.CarriedFoodAmount==0,"Loaded obstacle route/delivery failed");
            bool cornerTrail=false;for(int x=0;x<9;x++)if(routeGrid.GetFoodTrailStrength(new Vector2(x+.5f,.5f))>0||routeGrid.GetFoodTrailStrength(new Vector2(x+.5f,5.5f))>0)cornerTrail=true;
            Require(cornerTrail,"Trail omitted obstacle-end detour");
            prior=Total(routeGrid);Drop(ant,body.position,Vector2.right);Require(Total(routeGrid)==prior,"Delivered ant deposited");
            Debug.Log("FOOD TRAIL CHECK PASS: real collection, actual border detour, nest delivery and deposition stop");
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
