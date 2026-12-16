using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class AdvancedNavigationValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static AdvancedNavigationValidation(){EditorApplication.update+=Tick;}
    public static void RunSensing(){SessionState.SetString("AdvancedNavigationPhase","52");EditorApplication.EnterPlaymode();}
    public static void RunCommitment(){SessionState.SetString("AdvancedNavigationPhase","53");EditorApplication.EnterPlaymode();}
    public static void RunTraffic(){SessionState.SetString("AdvancedNavigationPhase","6");EditorApplication.EnterPlaymode();}
    public static void RunReturnTrail(){SessionState.SetString("AdvancedNavigationPhase","return");EditorApplication.EnterPlaymode();}
    static void Set(object target,string key,object value)=>target.GetType().GetField(key,Flags).SetValue(target,value);
    static object Get(object target,string key)=>target.GetType().GetField(key,Flags).GetValue(target);
    static object Call(object target,string key,params object[] args)=>target.GetType().GetMethod(key,Flags).Invoke(target,args);
    static void Require(bool valid,string message){if(!valid)throw new Exception(message);}
    static Vector2 Pos(AntMovement ant)=>ant.GetComponent<Rigidbody2D>().position;
    static void State(AntMovement ant,string mode)=>Set(ant,"currentState",Enum.Parse(Get(ant,"currentState").GetType(),mode));
    static PheromoneGrid Grid(){var obj=new GameObject("AdvancedTestGrid");obj.transform.position=new Vector2(-30,-30);var grid=obj.AddComponent<PheromoneGrid>();grid.foodTrailEvaporationRate=0;return grid;}
    static AntMovement Ant(PheromoneGrid grid,Vector2 position,Vector2 direction,string mode="Exploring")
    {
        var ant=new GameObject("AdvancedTestAnt").AddComponent<AntMovement>();ant.enabled=false;ant.gameObject.layer=3;
        ant.GetComponent<Rigidbody2D>().position=position;State(ant,mode);Set(ant,"pheromoneGrid",grid);
        Set(ant,"generalDirection",direction);Set(ant,"currentDirection",direction);Set(ant,"homeVector",-position);
        Set(ant,"visionRadius",0f);Set(ant,"maxDirectionErrorDegrees",0f);Set(ant,"maxDistanceErrorFraction",0f);Set(ant,"logFoodTrailDetection",false);return ant;
    }
    static FoodScent Food(Vector2 point,float radius=2)
    {
        var obj=new GameObject("AdvancedTestFood");obj.transform.position=point;obj.AddComponent<FoodSource>();var scent=obj.AddComponent<FoodScent>();scent.scentRadius=radius;return scent;
    }
    static GameObject Wall(Vector2 point,Vector2 size){var obj=new GameObject("AdvancedTestWall");obj.layer=6;obj.transform.position=point;obj.AddComponent<BoxCollider2D>().size=size;return obj;}
    static void Step(AntMovement ant){Call(ant,"FixedUpdate");Physics2D.SyncTransforms();}
    static void Clear(){foreach(var obj in UnityEngine.Object.FindObjectsByType<GameObject>())if(obj.name.StartsWith("AdvancedTest"))UnityEngine.Object.DestroyImmediate(obj);Physics2D.SyncTransforms();}
    static void Tick()
    {
        string phase=SessionState.GetString("AdvancedNavigationPhase","");if(!Application.isPlaying||phase=="")return;
        SessionState.SetString("AdvancedNavigationPhase","");
        try {if(phase=="52")Sensing();else if(phase=="53")Commitment();else if(phase=="6")Traffic();else if(phase=="return")ReturnTrail();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    static void Sensing()
    {
        var grid=Grid();var ant=Ant(grid,Vector2.zero,Vector2.right);var food=Food(new Vector2(5.5f,0));Physics2D.SyncTransforms();
        Require(food.GetScentStrength(Pos(ant))==0,"Not outside passive scent");Call(ant,"TryStartActiveSniff");
        Require((bool)Get(ant,"investigationActive")&&((Vector2)Get(ant,"investigationDirection")).x>.9f,"Extended food samples failed");
        for(int i=0;i<200&&Get(ant,"currentState").ToString()!="FollowingScent";i++){Step(ant);Require(Vector2.Distance((Vector2)Get(ant,"homeVector"),-Pos(ant))<.001f,"Investigation fabricated PI");}
        Require(Get(ant,"currentState").ToString()=="FollowingScent"&&!(bool)Get(ant,"investigationActive"),"No passive handoff");
        food.gameObject.AddComponent<CircleCollider2D>().isTrigger=true;Set(ant,"visionRadius",1.25f);
        bool saw=false;for(int i=0;i<200;i++){Step(ant);saw|=(bool)Get(ant,"visualNavigationActive");if(saw)break;}
        Require(saw,"Investigation did not ultimately hand off to vision");Debug.Log("PHASE52 CHECK PASS: extended food samples -> committed investigation -> passive scent -> vision, actual PI");Clear();

        grid=Grid();ant=Ant(grid,Vector2.zero,Vector2.right);Food(new Vector2(5.5f,0));Wall(new Vector2(2,0),new Vector2(.2f,20));Physics2D.SyncTransforms();Call(ant,"TryStartActiveSniff");
        Require(!(bool)Get(ant,"investigationActive"),"Active sniff obtained occluded sample direction through wall");Debug.Log("PHASE52 CHECK PASS: obstructed scent samples rejected");Clear();

        grid=Grid();ant=Ant(grid,new Vector2(3.5f,0),Vector2.left,"ReturningToNest");Set(ant,"carriedFoodAmount",1f);
        var nestObj=new GameObject("AdvancedTestNest");var nest=nestObj.AddComponent<NestScent>();nest.scentRadius=2;Set(ant,"nestScent",nest);Food(new Vector2(3.6f,0));
        Call(ant,"TryStartActiveSniff");Require((bool)Get(ant,"investigationActive")&&Get(ant,"investigationChannel").ToString()=="Nest","Loaded return chose irrelevant food");
        for(int i=0;i<200&&Get(ant,"currentState").ToString()!="FollowingNestScent";i++)Step(ant);
        Require(Get(ant,"currentState").ToString()=="FollowingNestScent"&&ant.CarriedFoodAmount==1,"Nest investigation handoff lost delivery");Debug.Log("PHASE52 CHECK PASS: task-relevant loaded nest investigation and passive homing handoff");Clear();

        grid=Grid();for(int x=4;x<15;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,.5f),.6f);ant=Ant(grid,new Vector2(0,.5f),Vector2.right);
        Call(ant,"TryStartActiveSniff");Require((bool)Get(ant,"investigationActive")&&Get(ant,"investigationChannel").ToString()=="Trail","Extended trail trace missed");
        for(int i=0;i<200&&Get(ant,"currentState").ToString()!="FollowingFoodTrail";i++)Step(ant);
        Require(Get(ant,"currentState").ToString()=="FollowingFoodTrail","Extended trail failed existing follower handoff");Debug.Log("PHASE52 CHECK PASS: extended trail investigation joins local trail behavior");Clear();

        grid=Grid();ant=Ant(grid,Vector2.zero,Vector2.right);food=Food(new Vector2(5.5f,0));Call(ant,"TryStartActiveSniff");UnityEngine.Object.DestroyImmediate(food.gameObject);
        for(int i=0;i<400&&(bool)Get(ant,"investigationActive");i++)Step(ant);
        Require(!(bool)Get(ant,"investigationActive")&&(float)Get(ant,"activeSniffTimer")>0,"Investigation never expired/cooled down");
        State(ant,"Resting");Set(ant,"activeSniffTimer",0f);Call(ant,"TryStartActiveSniff");Require(!(bool)Get(ant,"investigationActive"),"Unrelated task sniffed");Debug.Log("PHASE52 CHECK PASS: bounded failure, retry cooldown and unrelated-task exclusion");Clear();
    }
    static void Commitment()
    {
        var grid=Grid();for(int x=0;x<25;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,.5f),.6f);
        var ant=Ant(grid,new Vector2(4.5f,.5f),Vector2.right);var food=Food(new Vector2(12,.5f),20);
        Set(ant,"investigationActive",true);Call(ant,"UpdateFoodTrailDetection");Require(!(bool)Get(ant,"investigationActive"),"Trail acquisition retained competing sensory steering");for(int i=0;i<160;i++)Step(ant);
        Require(Get(ant,"currentState").ToString()=="FollowingFoodTrail"&&Pos(ant).x>8,"Food scent interrupted viable trail");
        Require(Get(ant,"trackedFoodScent")==food,"Lost fallback scent awareness");
        Call(ant,"AbandonFoodTrail","validation loss");Require(Get(ant,"currentState").ToString()=="FollowingScent","No relevant scent fallback");
        Debug.Log("PHASE53 CHECK PASS: viable trail over scent, local scent awareness, scent fallback");Clear();

        grid=Grid();for(int x=0;x<25;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,.5f),.2f);
        ant=Ant(grid,new Vector2(14.5f,.5f),Vector2.right,"ReturningToNest");Set(ant,"carriedFoodAmount",1f);Set(ant,"nestPosition",new Vector2(.5f,.5f));Set(ant,"homeVector",new Vector2(-14,0));
        Call(ant,"UpdateFoodTrailDetection");Require((bool)Get(ant,"trailReturningHome")&&Get(ant,"currentState").ToString()=="FollowingFoodTrail","Loaded ant did not join inbound");
        float before=grid.GetFoodTrailStrength(new Vector2(12.5f,.5f));
        for(int i=0;i<250;i++)Step(ant);
        Require(Pos(ant).x<11&&ant.CarriedFoodAmount==1,"Inbound polarity/load lost: "+Pos(ant));
        var contactFood=Food(Pos(ant));var contactShape=contactFood.gameObject.AddComponent<CircleCollider2D>();contactShape.isTrigger=true;Call(ant,"OnTriggerEnter2D",contactShape);
        Require(ant.CarriedFoodAmount==1&&Get(ant,"currentState").ToString()=="FollowingFoodTrail","Inbound food contact discarded its existing load");UnityEngine.Object.DestroyImmediate(contactFood.gameObject);
        Require(grid.GetFoodTrailStrength(new Vector2(12.5f,.5f))>before,"Inbound trail not reinforced");
        Require(Vector2.Distance((Vector2)Get(ant,"homeVector"),new Vector2(.5f,.5f)-Pos(ant))<.001f,"Inbound fabricated PI");
        var nestObj=new GameObject("AdvancedTestNest");var nest=nestObj.AddComponent<NestScent>();nest.scentRadius=30;Set(ant,"nestScent",nest);
        Set(ant,"trailSteeringTimer",0f);Step(ant);Require(Get(ant,"currentState").ToString()=="FollowingFoodTrail","Nest scent interrupted viable trail");
        Set(ant,"visionRadius",20f);Step(ant);Require((bool)Get(ant,"visualNavigationActive")&&Get(ant,"visualTargetKind").ToString()=="Nest","Inbound vision lost nest relevance");
        Set(ant,"visionRadius",0f);Call(ant,"AbandonFoodTrail","validation loss");Require(Get(ant,"currentState").ToString()=="ReturningToNest"&&ant.CarriedFoodAmount==1,"Inbound lost homing fallback");
        Debug.Log("PHASE53 CHECK PASS: loaded inbound polarity, reinforcement, PI, commitment over nest scent, nest vision and homing fallback");Clear();

        grid=Grid();ant=Ant(grid,new Vector2(8,0),Vector2.left,"ReturningToNest");Set(ant,"carriedFoodAmount",1f);Call(ant,"UpdateFoodTrailDetection");
        Require(Get(ant,"currentState").ToString()=="ReturningToNest","Homing without a trail changed");
        Debug.Log("PHASE53 CHECK PASS: ordinary loaded homing preserved without a trail");Clear();
    }

    static void Body(AntMovement ant){ant.gameObject.AddComponent<CircleCollider2D>().radius=.15f;ant.GetComponent<CircleCollider2D>().isTrigger=true;}
    static void Motor(AntMovement ant,Vector2 direction){Call(ant,"CommitAntAwareMovement",direction,ant.speed*Time.fixedDeltaTime);Physics2D.SyncTransforms();}
    static void ObstructionClassification()
    {
        foreach (bool soil in new[] { false, true })
        foreach (int peerPosition in new[] { 0, 1, 2 })
        {
            var grid = Grid();
            var ant = Ant(grid, Vector2.zero, Vector2.right);
            Body(ant);
            if (soil) Wall(new Vector2(.85f, 0), new Vector2(.1f, 2));
            AntMovement peer = null;
            if (peerPosition != 0)
            {
                peer = Ant(grid, new Vector2(.6f, peerPosition == 1 ? 0f : .6f), Vector2.left);
                Body(peer);
            }
            Physics2D.SyncTransforms();
            Require((bool)Call(ant, "GatherNearbyAnts", 1f, .16f), "Obstruction query saturated");
            object[] args = { Vector2.right, 1f, .16f, null, null };
            float distance = (float)Call(ant, "EvaluateLocalTravel", args);
            string expected = soil ? (peerPosition == 1 ? "Terrain, Ant" : "Terrain") :
                (peerPosition == 1 ? "Ant" : "None");
            Require(args[3].ToString() == expected && (AntMovement)args[4] == (peerPosition == 1 ? peer : null),
                "Incorrect obstruction classification: " + args[3] + " expected " + expected);
            Require((distance < 1f) == (expected != "None"), "Incorrect obstruction distance");
            Clear();
        }
        Debug.Log("PHASE6 CHECK PASS: independent terrain and ant restrictions, including nearby non-blocker");
    }

    static void LoadedPriority()
    {
        foreach (bool firstLoaded in new[] { false, true })
        foreach (bool secondLoaded in new[] { false, true })
        {
            var grid = Grid();
            var first = Ant(grid, new Vector2(-1, 0), Vector2.right, "FollowingScent");
            var second = Ant(grid, new Vector2(1, 0), Vector2.left, "FollowingScent");
            Body(first);
            Body(second);
            Set(first, "carriedFoodAmount", firstLoaded ? 1f : 0f);
            Set(second, "carriedFoodAmount", secondLoaded ? 1f : 0f);
            bool expected = firstLoaded == secondLoaded
                ? first.GetEntityId().GetHashCode() < second.GetEntityId().GetHashCode()
                : firstLoaded;
            for (int step = 0; step < 500 && (Pos(first).x < 1.4f || Pos(second).x > -1.4f); step++)
            {
                Motor(first, Vector2.right);
                Motor(second, Vector2.left);
                Require((bool)Call(first, "HasTrafficPriority", second) == expected &&
                    (bool)Call(second, "HasTrafficPriority", first) != expected, "Inconsistent right of way");
                Require(Vector2.Distance(Pos(first), Pos(second)) >= .319f, "Priority encounter overlapped");
            }
            Require(Pos(first).x >= 1.4f && Pos(second).x <= -1.4f, "Priority encounter did not clear");
            Require(first.IsLoaded == firstLoaded && second.IsLoaded == secondLoaded &&
                Get(first, "currentState").ToString() == "FollowingScent" &&
                Get(second, "currentState").ToString() == "FollowingScent", "Encounter changed a task or load");
            Clear();
        }
        Debug.Log("PHASE6 CHECK PASS: both mixed-load orderings and the two equal-load priority cases");
    }

    static void OpenYield()
    {
        var grid = Grid();
        var loaded = Ant(grid, new Vector2(-.8f, 0), Vector2.right, "FollowingScent");
        var empty = Ant(grid, new Vector2(.25f, 0), Vector2.left, "FollowingScent");
        Body(loaded);
        Body(empty);
        Set(loaded, "carriedFoodAmount", 1f);
        loaded.speed = .65f;
        empty.speed = 1.3f;
        loaded.antAvoidanceStrength = 0f;
        empty.antAvoidanceStrength = 4f;
        Set(empty, "passingCommitmentDuration", 4f);
        Physics2D.SyncTransforms();
        int heldSteps = 0;
        for (int frame = 0; frame < 420 && Pos(empty).x > -1.2f; frame++)
        {
            Motor(loaded, Vector2.right);
            Vector2 before = Pos(empty);
            bool holding = (bool)Get(empty, "trafficYielding");
            Motor(empty, Vector2.left);
            if (holding && Pos(loaded).x < before.x + .32f)
            {
                Require(Pos(empty) == before, "Yielding ant returned while the opposing ant was passing");
                heldSteps++;
            }
            Require(Vector2.Distance(Pos(loaded), Pos(empty)) >= .319f, "Chamber yield overlapped");
        }
        Require(heldSteps >= 2 && Pos(empty).x <= -1.2f && !(bool)Get(empty, "trafficYielding"),
            "Chamber yield did not hold and resume");
        Debug.Log("PHASE6 CHECK PASS: open chamber sidestep holds until the opposing ant passes");
        Clear();
    }

    static void FollowingQueue()
    {
        var grid = Grid();
        var queue = new AntMovement[4];
        var followed = new bool[queue.Length];
        for (int i = 0; i < queue.Length; i++)
        {
            queue[i] = Ant(grid, new Vector2(-.55f * i, 0f), Vector2.right, "FollowingScent");
            Body(queue[i]);
            queue[i].speed = i == 0 ? .65f : 1.8f;
            queue[i].scentCheckTime = 1000f;
        }
        Physics2D.SyncTransforms();
        for (int frame = 0; frame < 160; frame++)
        {
            if (frame == 90) queue[0].speed = 3.5f;
            for (int i = 0; i < queue.Length; i++)
            {
                Step(queue[i]);
                followed[i] |= Get(queue[i], "trafficFollowingPeer") != null;
                Require(!(bool)Get(queue[i], "trafficPassing"), "Same-direction queue attempted a pass");
                if (i > 0) Require(Pos(queue[i - 1]).x - Pos(queue[i]).x >= .319f,
                    "Same-direction queue lost spacing or order");
            }
        }
        Require(followed[1] && followed[2] && followed[3], "Queue did not propagate following");
        Require(Get(queue[1], "trafficFollowingPeer") == null, "Follower did not release after leader pulled away");
        Debug.Log("PHASE6 CHECK PASS: four-ant queue through FixedUpdate, safe separation and following release");
        Clear();
    }

    static void CurvedRetreat()
    {
        var grid = Grid();
        Vector2 corner = Vector2.zero;
        Vector2 tangent = new Vector2(.8660254f, .5f);
        Vector2 normal = new Vector2(-tangent.y, tangent.x);
        Vector2 mouth = tangent * 2.05f;
        Vector2 outside = tangent * 2.5f;
        var solids = new Collider2D[4];
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? 1f : -1f;
            solids[i] = Wall(new Vector2(-1f, .29f * side), new Vector2(2.14f, .10f)).GetComponent<Collider2D>();
            var wall = Wall(mouth * .5f + normal * .29f * side, new Vector2(mouth.magnitude + .11f, .10f));
            wall.transform.rotation = Quaternion.Euler(0f, 0f, 30f);
            solids[i + 2] = wall.GetComponent<Collider2D>();
        }
        var loaded = Ant(grid, new Vector2(-1.32f, 0), Vector2.right, "FollowingScent");
        var empty = Ant(grid, tangent * 1.25f, -tangent, "FollowingScent");
        Body(loaded);
        Body(empty);
        loaded.speed = empty.speed = 1.1f;
        Set(loaded, "carriedFoodAmount", 1f);
        Physics2D.SyncTransforms();
        // Enter through the bend first to build history using the movement path.
        for (int i = 0; i < 80 && Pos(empty).x > -.14f; i++)
        {
            Vector2 heading = Pos(empty).x > .021f ? (corner - Pos(empty)).normalized : Vector2.left;
            Set(empty, "taskNavigationDirection", Vector2.left);
            Motor(empty, heading);
        }
        Require(Pos(empty).x < -.05f, "Curved approach did not seed recent movement");
        int retreatFrames = 0;
        float retreatHeight = 0f;
        bool pocket = false;
        bool reentering = false;
        for (int i = 0; i < 1000; i++)
        {
            Vector2 heading = Pos(loaded).x < -.035f ? (corner - Pos(loaded)).normalized : (outside + tangent * 2f - Pos(loaded)).normalized;
            Set(loaded, "taskNavigationDirection", heading);
            Motor(loaded, heading);
            Vector2 position = Pos(empty);
            bool retreating = (bool)Get(empty, "trafficRetreating");
            if (retreating)
            {
                retreatFrames++;
                retreatHeight = Mathf.Max(retreatHeight, position.y);
                pocket |= (bool)Get(empty, "trafficYielding");
            }
            if (!retreating && pocket && Vector2.Dot(position, tangent) > 1.8f && Mathf.Abs(Vector2.Dot(position, normal)) > .05f)
                reentering = true;
            heading = position.x < .035f ? Vector2.left : (corner - position).normalized;
            if (reentering)
            {
                if (Vector2.Distance(position, outside) < .03f) reentering = false;
                else if (Vector2.Dot(position, tangent) < 2.38f) heading = tangent;
                else heading = (outside - position).normalized;
            }
            Set(empty, "taskNavigationDirection", heading);
            Motor(empty, heading);
            Require(Vector2.Distance(Pos(loaded), Pos(empty)) >= .319f, "Curved encounter overlapped");
            foreach (var solid in solids)
                Require(Vector2.Distance(Pos(empty), solid.ClosestPoint(Pos(empty))) >= .149f, "Curved retreat clipped terrain");
            if (Pos(empty).x < -1.1f && Vector2.Dot(Pos(loaded), tangent) > 2.8f) break;
        }
        Require(retreatFrames > 10 && retreatHeight > .5f && pocket &&
            Pos(empty).x < -1.1f && Vector2.Dot(Pos(loaded), tangent) > 2.8f,
            $"Curved retreat did not clear (steps={retreatFrames}, height={retreatHeight:F2}, pocket={pocket}): {Pos(empty)} {Pos(loaded)}");
        Debug.Log("PHASE6 CHECK PASS: committed retreat follows previously traversed bend and resumes through the mouth");
        Clear();
    }

    static void RetreatCooperation(bool reverseOrder, bool sealedPassage)
    {
        var grid = Grid();
        float wallLength = sealedPassage ? 20f : 4f;
        var top = Wall(new Vector2(0, .30f), new Vector2(wallLength, .10f)).GetComponent<Collider2D>();
        var bottom = Wall(new Vector2(0, -.30f), new Vector2(wallLength, .10f)).GetComponent<Collider2D>();
        var left = sealedPassage ? Wall(new Vector2(-1.3f, 0), new Vector2(.1f, 1f)).GetComponent<Collider2D>() : null;
        var right = sealedPassage ? Wall(new Vector2(1.3f, 0), new Vector2(.1f, 1f)).GetComponent<Collider2D>() : null;
        var group = new[]
        {
            Ant(grid, new Vector2(-.85f, 0), Vector2.right, "FollowingScent"),
            Ant(grid, new Vector2(-.1f, 0), Vector2.left, "FollowingScent"),
            Ant(grid, new Vector2(.32f, 0), Vector2.left, "FollowingScent"),
            Ant(grid, new Vector2(reverseOrder ? .85f : .75f, 0), Vector2.left, "FollowingScent")
        };
        var walls = sealedPassage ? new[] { top, bottom, left, right } : new[] { top, bottom };
        foreach (var ant in group)
        {
            Body(ant);
            ant.speed = 1.2f;
        }
        Set(group[0], "carriedFoodAmount", 1f);
        var retreatFrames = new int[group.Length];
        var reentering = new bool[group.Length];
        int maxDepth = 0;
        bool timedOut = false;
        Physics2D.SyncTransforms();
        for (int frame = 0; frame < 1650; frame++)
        {
            for (int order = 0; order < group.Length; order++)
            {
                int i = reverseOrder ? group.Length - 1 - order : order;
                AntMovement ant = group[i];
                Vector2 position = Pos(ant);
                Vector2 heading = i == 0 ? Vector2.right : Vector2.left;
                // Route intent leads back through the mouth after the motor
                // relinquishes the pocket. A fixed left vector would hit its end wall.
                if (!sealedPassage && i > 0 && (position.x > 2f && Mathf.Abs(position.y) > .055f || Mathf.Abs(position.y) > .22f) &&
                    !(bool)Get(ant, "trafficRetreating")) reentering[i] = true;
                if (reentering[i])
                {
                    Vector2 mouth = new Vector2(2.45f, 0f);
                    if (Vector2.Distance(position, mouth) < .03f) reentering[i] = false;
                    else if (position.x < 2.35f && Mathf.Abs(position.y) > .22f) heading = Vector2.right;
                    else heading = (mouth - position).normalized;
                }
                Set(ant, "taskNavigationDirection", heading);
                Motor(ant, heading);
                if ((bool)Get(group[i], "trafficRetreating")) retreatFrames[i]++;
                maxDepth = Mathf.Max(maxDepth, (int)Get(group[i], "retreatDepth"));
                timedOut |= Get(group[i], "trafficEndReason").ToString().Contains("timed out");
                foreach (var wall in walls)
                    Require(Vector2.Distance(Pos(group[i]), wall.ClosestPoint(Pos(group[i]))) >= .149f,
                        $"Retreat crossed {wall.transform.position:F3} at {Pos(ant):F3}, frame {frame}, ant {i}, {ant.TrafficStatus}");
            }
            for (int i = 0; i < group.Length; i++)
            for (int j = i + 1; j < group.Length; j++)
                Require(Vector2.Distance(Pos(group[i]), Pos(group[j])) >= .319f, "Retreat cooperation overlapped");
            Require(group[0].CarriedFoodAmount == 1f, "Retreat lost cargo");
            if (!sealedPassage && Pos(group[0]).x > 3f &&
                Array.TrueForAll(group, ant => ant == group[0] || Pos(ant).x < -.75f)) break;
        }
        Require(retreatFrames[1] > 1 && maxDepth >= 2, "Retreat did not propagate through the queue, depth=" + maxDepth);
        if (sealedPassage) Require(timedOut, "Impossible encounter never timed out");
        else
        {
            Require(Pos(group[0]).x > 3f && Array.TrueForAll(group, ant => ant == group[0] || Pos(ant).x < -.75f),
                "Retreat chain did not clear: " + string.Join("\n", Array.ConvertAll(group, ant => Pos(ant) + " " + ant.TrafficStatus)));
            Require(Array.TrueForAll(group, ant => !(bool)Get(ant, "trafficRetreating") && Get(ant, "retreatSpaceRequest") == null),
                "Successful chain left cooperation state");
        }
        Require(Array.TrueForAll(group, ant => Get(ant, "currentState").ToString() == "FollowingScent"), "Retreat changed tasks");
        Debug.Log("PHASE6 CHECK PASS: " + (sealedPassage ? "bounded impossible encounter" : "retreat chain in chamber-connected passage, reverse order=" + reverseOrder));
        Clear();
    }

    static void Traffic()
    {
        ObstructionClassification();
        LoadedPriority();
        FollowingQueue();
        OpenYield();
        var grid=Grid();var a=Ant(grid,new Vector2(-2,0),Vector2.right,"FollowingScent");var b=Ant(grid,new Vector2(2,0),Vector2.left,"FollowingScent");Body(a);Body(b);Physics2D.SyncTransforms();
        bool pass=false;float lower=0,upper=0;
        for(int i=0;i<400;i++){Motor(a,Vector2.right);Motor(b,Vector2.left);pass|=(bool)Get(a,"trafficPassing");lower=Mathf.Min(lower,Pos(a).y);upper=Mathf.Max(upper,Pos(b).y);Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Head-on overlap");}
        Require(pass&&lower<-.08f&&upper>.08f&&Pos(a).x>2&&Pos(b).x< -2,"No symmetric keep-right progress");
        Require(!(bool)Get(a,"trafficPassing")&&!(bool)Get(b,"trafficPassing"),"Stale passing/tiny-circle risk after peer clear");
        Require(((Vector2)Get(a,"generalDirection"))==Vector2.right,"Traffic overwrote scent intention");
        Debug.Log("PHASE6 CHECK PASS: intended-reference keep-right, no overlap, forward progress and maneuver cleared");Clear();

        grid=Grid();a=Ant(grid,new Vector2(-1,0),Vector2.right,"FollowingScent");b=Ant(grid,Vector2.zero,Vector2.right,"FollowingScent");Body(a);Body(b);a.speed=3;b.speed=.8f;Physics2D.SyncTransforms();
        for(int i=0;i<300;i++){Motor(a,Vector2.right);Motor(b,Vector2.right);Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Follower overlap");Require(Mathf.Abs(Pos(a).y)<.001f,"Same-direction unnecessary lateral movement");}
        Require(Pos(a).x>1&&Pos(a).x<Pos(b).x,"Follower did not slow/follow");State(b,"Collecting");Vector2 stopped=Pos(b);
        for(int i=0;i<200;i++)Motor(a,Vector2.right);Require(Vector2.Distance(Pos(a),stopped)>=.319f,"Stationary collector clipping");
        Debug.Log("PHASE6 CHECK PASS: faster follower spacing and stationary target avoidance");Clear();

        grid=Grid();for(int x=-15;x<20;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,.5f),.5f);
        a=Ant(grid,new Vector2(1.5f,.5f),Vector2.right);b=Ant(grid,new Vector2(8.5f,.5f),Vector2.left,"ReturningToNest");Body(a);Body(b);Set(b,"carriedFoodAmount",1f);Set(b,"homeVector",new Vector2(-18,0));Set(b,"nestPosition",new Vector2(-9.5f,.5f));
        Call(a,"UpdateFoodTrailDetection");Call(b,"UpdateFoodTrailDetection");Physics2D.SyncTransforms();
        for(int i=0;i<400&&Pos(a).x<11;i++){Step(a);Step(b);Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Trail opposing overlap");}
        Require(Pos(a).x>9&&Pos(b).x<3&&Get(a,"currentState").ToString()=="FollowingFoodTrail"&&Get(b,"currentState").ToString()=="FollowingFoodTrail","Opposing trail lost commitment/progress: "+Pos(a)+" "+Pos(b));
        Require(b.CarriedFoodAmount==1,"Traffic lost inbound load");Debug.Log("PHASE6 CHECK PASS: opposing outbound/inbound trail traffic retains tasks and load");Clear();

        grid=Grid();a=Ant(grid,new Vector2(-.4f,0),Vector2.up);Body(a);Wall(Vector2.zero,new Vector2(.2f,20));Set(a,"isFollowingBorder",true);Set(a,"borderNormal",Vector2.left);Set(a,"borderSide",-1);float inner=(float)Call(a,"PreferredBorderTrafficClearance");Set(a,"borderSide",1);float outer=(float)Call(a,"PreferredBorderTrafficClearance");
        Require(outer-inner>=.339f,"Outer lane lacks footprint separation");Wall(new Vector2(-.9f,0),new Vector2(.2f,20));Physics2D.SyncTransforms();Require(Mathf.Abs((float)Call(a,"PreferredBorderTrafficClearance")-inner)<.001f,"Outer lane forced into second wall");
        Debug.Log("PHASE6 CHECK PASS: physical-sized inner/outer lanes and blocked outer-lane fallback");Clear();

        grid=Grid();a=Ant(grid,new Vector2(-.4f,0),Vector2.right,"FollowingScent");b=Ant(grid,new Vector2(.4f,0),Vector2.left,"FollowingScent");Body(a);Body(b);Physics2D.SyncTransforms();Motor(a,Vector2.right);Require((bool)Get(a,"trafficPassing"),"Passing not started for lifecycle test");
        Set(a,"trafficElapsed",3f);Motor(a,Vector2.right);Require(!(bool)Get(a,"trafficPassing"),"Passing duration unbounded");Set(a,"trafficRetryRemaining",0f);Motor(a,Vector2.right);State(a,"Collecting");Call(a,"ValidateTrafficTask");Require(!(bool)Get(a,"trafficPassing"),"Arrival kept passing memory");
        Debug.Log("PHASE6 CHECK PASS: bounded passing timeout and task/arrival cleanup");Clear();

        grid=Grid();var stick=Wall(Vector2.zero,new Vector2(.2f,12));a=Ant(grid,new Vector2(-.35f,-3),Vector2.up,"FollowingScent");b=Ant(grid,new Vector2(-.7f,3),Vector2.down,"FollowingScent");Body(a);Body(b);Physics2D.SyncTransforms();
        foreach(var ant in new[]{a,b})
        {
            Set(ant,"desiredMovement",ant==a?Vector2.up:Vector2.down);object[] args={Vector2.right,1f,null};Call(ant,"SenseObstacle",args);Call(ant,"BeginBorder",args[2]);
        }
        Require((int)Get(a,"borderSide")==-1&&(int)Get(b,"borderSide")==1,"Wall-side convention reversed");
        for(int i=0;i<400;i++)
        {
            Call(a,"MoveAlongBorder",a.speed*Time.deltaTime);Call(b,"MoveAlongBorder",b.speed*Time.deltaTime);Physics2D.SyncTransforms();
            Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"True border lanes overlapped");
            Require(Vector2.Distance(Pos(a),stick.GetComponent<Collider2D>().ClosestPoint(Pos(a)))>=.149f&&Vector2.Distance(Pos(b),stick.GetComponent<Collider2D>().ClosestPoint(Pos(b)))>=.149f,"True border lanes clipped solid");
            if(Pos(a).y>2&&Pos(b).y< -2)break;
        }
        Require(Pos(a).y>2&&Pos(b).y< -2&&(bool)Get(a,"isFollowingBorder")&&(bool)Get(b,"isFollowingBorder"),"Actual opposing border lanes failed: "+Pos(a)+" "+Pos(b));Debug.Log("PHASE6 CHECK PASS: actual opposing inner/outer border movement passes along stick and retains detour");Clear();

        grid=Grid();a=Ant(grid,new Vector2(-1,0),Vector2.right,"FollowingScent");b=Ant(grid,new Vector2(1,0),Vector2.left,"FollowingScent");Body(a);Body(b);var top=Wall(new Vector2(0,.375f),new Vector2(4,.1f));var bottom=Wall(new Vector2(0,-.375f),new Vector2(4,.1f));Physics2D.SyncTransforms();
        for(int i=0;i<1200;i++)
        {
            Motor(a,Vector2.right);Motor(b,Vector2.left);Require(Vector2.Distance(Pos(a),Pos(b))>=.319f,"Narrow-passage overlap");
            foreach(var ant in new[]{a,b})foreach(var wall in new[]{top,bottom})Require(Vector2.Distance(Pos(ant),wall.GetComponent<Collider2D>().ClosestPoint(Pos(ant)))>=.149f,"Narrow-passage solid clipping");
            if(Pos(a).x>2.5f&&Pos(b).x< -2.5f)break;
        }
        Require(Pos(a).x>2.5f&&Pos(b).x< -2.5f,"Narrow corridor remained deadlocked: "+Pos(a)+" "+Pos(b));Debug.Log("PHASE6 CHECK PASS: one-ant-wide corridor backs out using local priority, passes at opening, resumes goals");Clear();

        CurvedRetreat();
        RetreatCooperation(false, false);
        RetreatCooperation(true, false);
        RetreatCooperation(false, true);

        grid=Grid();var nestObject=new GameObject("AdvancedTestNest");var storage=nestObject.AddComponent<NestStorage>();var nest=nestObject.AddComponent<NestScent>();nest.scentRadius=1;
        var group=new AntMovement[6];for(int i=0;i<group.Length;i++)
        {
            float angle=i*Mathf.PI/3;Vector2 point=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*3;
            group[i]=Ant(grid,point,-point.normalized,"ReturningToNest");Body(group[i]);Set(group[i],"carriedFoodAmount",1f);Set(group[i],"nestStorage",storage);Set(group[i],"nestScent",nest);Set(group[i],"visionRadius",1.25f);
        }
        Physics2D.SyncTransforms();for(int frame=0;frame<1600&&storage.Sugar<6;frame++)
        {
            foreach(var ant in group)Step(ant);
            for(int i=0;i<group.Length;i++)for(int j=i+1;j<group.Length;j++)Require(Vector2.Distance(Pos(group[i]),Pos(group[j]))>=.319f,"Nest group overlapped");
        }
        Require(storage.Sugar==6,"Congested nest did not deliver all loads: "+storage.Sugar+"\n"+
            string.Join("\n",Array.ConvertAll(group, ant => $"{Pos(ant):F3} {Get(ant,"currentState")} {ant.TrafficStatus}")));
        Debug.Log("PHASE6 CHECK PASS: six simultaneous loaded returns, safe nest congestion and all deliveries");Clear();
    }

    static void CheckOrientation()
    {
        var empty=Ant(Grid(),new Vector2(8,0),Vector2.right,"Collecting");
        var unavailable=Food(Pos(empty)).GetComponent<FoodSource>();
        Set(unavailable,"collectionTime",0f);unavailable.enabled=false;
        Set(empty,"contactedFoodSource",unavailable);Step(empty);
        Require(empty.CarriedFoodAmount==0 && Get(empty,"currentState").ToString()=="Exploring","Failed pickup started orientation");
        Clear();
        foreach(float turn in new[]{45f,-90f,180f})
        {
            var grid=Grid();
            var ant=Ant(grid,new Vector2(8,0),Vector2.left,"Collecting");
            var body=ant.GetComponent<Rigidbody2D>();
            body.rotation=90-turn;
            Physics2D.SyncTransforms();
            var source=Food(Pos(ant)).GetComponent<FoodSource>();
            Set(source,"collectionTime",0f);Set(ant,"contactedFoodSource",source);
            Step(ant);
            Require(Get(ant,"currentState").ToString()=="OrientingForReturn" && !(bool)Get(ant,"orientToTrail"),"Missing PI turn");
            float elapsed=0, arc=0;
            while(Get(ant,"currentState").ToString()=="OrientingForReturn" && elapsed<3)
            {
                float before=body.rotation;
                Step(ant);
                float delta=Mathf.DeltaAngle(before,body.rotation);
                Require(Mathf.Abs(delta)<=90*Time.deltaTime+.001f && (turn==180 || delta*turn>=0),"Wrong turn rate or sign");
                arc+=Mathf.Abs(delta);elapsed+=Time.deltaTime;
                Require(Pos(ant)==new Vector2(8,0) && (Vector2)Get(ant,"homeVector")==-Pos(ant) &&
                    ant.CarriedFoodAmount==1 && grid.FoodTrailGeneration==0 && (float)Get(ant,"depositionTravel")==0,
                    "Turn moved, deposited, or lost load");
                Require(Vector2.Dot(ant.transform.up,(Vector2)Get(ant,"currentDirection"))>.9999f &&
                    Mathf.Abs(Mathf.DeltaAngle(ant.transform.eulerAngles.z,body.rotation))<.01f,"Body, sprite and heading diverged");
            }
            Require(Get(ant,"currentState").ToString()=="ReturningToNest" && Mathf.Abs(Mathf.DeltaAngle(body.rotation,90))<=5.01f &&
                Mathf.Abs(arc-Mathf.Abs(turn))<=5.01f && Mathf.Abs(elapsed-Mathf.Abs(turn)/90)<=.06f+Time.deltaTime,"Incorrect turn duration");
            if(turn==180) { Wall(new Vector2(7.4f,0),new Vector2(.1f,2));Physics2D.SyncTransforms(); }
            Step(ant);
            Require(grid.FoodTrailGeneration>0 && (turn==180 ? (bool)Get(ant,"isFollowingBorder") : Pos(ant).x<8),"Return movement or deposit missing");
            Debug.Log($"RETURN TRAIL CHECK PASS: turn={turn} arc={arc:F2} seconds={elapsed:F2}, stationary, PI, heading, deposit and handoff");
            Clear();
        }
        foreach(bool evaporate in new[]{false,true})
        {
            var grid=Grid();
            for(int x=2;x<17;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,.5f),x>10?1:.4f);
            var ant=Ant(grid,new Vector2(10.5f,.5f),Vector2.right,"Collecting");
            Set(ant,"homeVector",new Vector2(-8,4));
            var source=Food(Pos(ant)).GetComponent<FoodSource>();
            Set(source,"collectionTime",0f);Set(ant,"contactedFoodSource",source);Step(ant);
            Vector2 heading=(Vector2)Get(ant,"returnHeading");
            Require((bool)Get(ant,"orientToTrail") && heading.x<-.9f,"Wrong trail polarity");
            if(evaporate){grid.foodTrailEvaporationRate=1;Call(grid,"EvaporateFoodTrails",1000f);}
            for(int i=0;i<500 && Get(ant,"currentState").ToString()=="OrientingForReturn";i++) Step(ant);
            Require(Get(ant,"currentState").ToString()==(evaporate?"ReturningToNest":"FollowingFoodTrail") &&
                Pos(ant)==new Vector2(10.5f,.5f) && ant.CarriedFoodAmount==1,"Trail handoff or fallback failed");
            Step(ant);
            Require(Pos(ant).x<10.5f && (evaporate || (Vector2)Get(ant,"trailHeading")==heading),"First step lost committed route");
            Debug.Log($"RETURN TRAIL CHECK PASS: established inbound turn, evaporated={evaporate}");
            Clear();
        }
        CheckInterruptedOrientation();
    }

    static void CheckInterruptedOrientation()
    {
        var grid=Grid();
        var worker=Ant(grid,new Vector2(8,0),Vector2.right,"Collecting");
        var priority=Ant(grid,new Vector2(9,0),Vector2.left,"Collecting");
        if(worker.GetEntityId().GetHashCode()<priority.GetEntityId().GetHashCode())
            (worker,priority)=(priority,worker);
        var requester=Ant(grid,Pos(worker)+Vector2.left*.45f,Vector2.left);
        Body(worker);Body(requester);
        Set(priority,"carriedFoodAmount",1f);State(priority,"ReturningToNest");
        var source=Food(Pos(worker)).GetComponent<FoodSource>();
        Set(source,"collectionTime",0f);Set(worker,"contactedFoodSource",source);Step(worker);
        // Seed a valid higher-priority retreat chain. Only the traffic solver can move this worker.
        Set(requester,"trafficPeer",priority);Set(requester,"trafficReference",Vector2.left);
        Call(requester,"BeginRetreat");Set(requester,"retreatSpaceRequest",worker);
        Vector2 start=Pos(worker);
        Step(worker);
        Require((bool)Get(worker,"trafficOwnedStep") && Pos(worker)!=start &&
            Get(worker,"currentState").ToString()=="OrientingForReturn" && worker.transform.up==Vector3.up &&
            Vector2.Distance((Vector2)Get(worker,"homeVector"),-Pos(worker))<.001f && grid.FoodTrailGeneration==0,
            "Safety retreat lost priority, PI or stationary turn");
        Call(requester,"ClearTrafficManeuver","Test release");
        Vector2 after=Pos(worker);
        for(int i=0;i<500 && Get(worker,"currentState").ToString()=="OrientingForReturn";i++)Step(worker);
        Require(Pos(worker)==after && worker.CarriedFoodAmount==1 && Get(worker,"currentState").ToString()=="ReturningToNest",
            "Interrupted turn failed to resume");
        Debug.Log("RETURN TRAIL CHECK PASS: failed collection, requested safety retreat and orientation resumption");
        Clear();
    }

    static void ReturnTrail()
    {
        CheckOrientation();
        var grid=Grid();var ant=Ant(grid,new Vector2(12.5f,.5f),Vector2.left,"Collecting");
        var food=Food(Pos(ant));Set(food.GetComponent<FoodSource>(),"collectionTime",0f);Set(ant,"contactedFoodSource",food.GetComponent<FoodSource>());Call(ant,"CollectFood");
        Require(Get(ant,"currentState").ToString()=="OrientingForReturn","Collection skipped return turn");
        for(int n=0;n<500 && Get(ant,"currentState").ToString()=="OrientingForReturn";n++)Step(ant);
        Require(Get(ant,"currentState").ToString()=="ReturningToNest"&&ant.CarriedFoodAmount==1,"Collection did not default to PI return");
        UnityEngine.Object.DestroyImmediate(food.gameObject);
        for(int n=0;n<200;n++){Step(ant);Require(Get(ant,"currentState").ToString()=="ReturningToNest","First ant followed its new deposits");}
        Require(Pos(ant).x<10&&grid.FoodTrailGeneration>0,"First return failed movement/deposition");
        Require(Vector2.Distance((Vector2)Get(ant,"homeVector"),-Pos(ant))<.001f,"Return fabricated PI");
        float start=Pos(ant).x;UnityEngine.Object.DestroyImmediate(ant.gameObject);
        Debug.Log("RETURN TRAIL CHECK PASS: actual collection defaults to PI; first loaded return deposits without following itself");

        ant=Ant(grid,new Vector2(start+2,.5f),Vector2.right);Call(ant,"UpdateFoodTrailDetection");
        Require(Get(ant,"currentState").ToString()=="FollowingFoodTrail","Second outbound ant could not follow established trail");UnityEngine.Object.DestroyImmediate(ant.gameObject);
        ant=Ant(grid,new Vector2(11.5f,.5f),Vector2.right,"Collecting");
        food=Food(Pos(ant));Set(food.GetComponent<FoodSource>(),"collectionTime",0f);
        Set(ant,"contactedFoodSource",food.GetComponent<FoodSource>());Step(ant);
        Require((bool)Get(ant,"orientToTrail"),"Second pickup ignored first worker's deposits");
        for(int n=0;n<500 && Get(ant,"currentState").ToString()=="OrientingForReturn";n++)Step(ant);
        UnityEngine.Object.DestroyImmediate(food.gameObject);
        Require(Get(ant,"currentState").ToString()=="FollowingFoodTrail"&&(bool)Get(ant,"trailReturningHome"),"Subsequent loaded return rejected established route");
        Step(ant);Require(((Vector2)Get(ant,"trailHeading")).x<-.9f,"Inbound polarity wrong");
        Debug.Log("RETURN TRAIL CHECK PASS: next outbound ant and subsequent loaded inbound ant use established route");

        grid.foodTrailEvaporationRate=1;Call(grid,"EvaporateFoodTrails",1000f);grid.foodTrailEvaporationRate=0;Set(ant,"foodTrailReacquisitionTimeout",.2f);Set(ant,"trailSteeringTimer",0f);
        for(int n=0;n<100&&Get(ant,"currentState").ToString()=="FollowingFoodTrail";n++)Step(ant);
        Require(Get(ant,"currentState").ToString()=="ReturningToNest"&&ant.CarriedFoodAmount==1,"Lost inbound trail did not return to PI");
        Require((float)Get(ant,"failedTrailUntil")>Time.time,"Invalid segment not suppressed");
        Set(ant,"failedTrailUntil",Time.time-1);for(int n=0;n<100;n++){Step(ant);Require(Get(ant,"currentState").ToString()=="ReturningToNest","Self reinforcement restarted invalid inbound attempt");}
        Debug.Log("RETURN TRAIL CHECK PASS: own reinforcement cannot mask trail loss; timeout -> PI with load and invalid-segment protection");Clear();

        grid=Grid();grid.AddFoodTrailPheromone(new Vector2(1.5f,.5f),.3f);ulong snapshot=grid.FoodTrailGeneration;
        grid.AddFoodTrailPheromone(new Vector2(1.5f,.5f),.3f);Require(grid.GetEstablishedFoodTrailStrength(new Vector2(1.5f,.5f),snapshot)>.5f,"Reinforcement invalidated established cell");
        grid.AddFoodTrailPheromone(new Vector2(2.5f,.5f),.3f);Require(grid.GetEstablishedFoodTrailStrength(new Vector2(2.5f,.5f),snapshot)==0,"Fresh cell eligible");
        grid.foodTrailEvaporationRate=1;Call(grid,"EvaporateFoodTrails",1000f);grid.AddFoodTrailPheromone(new Vector2(1.5f,.5f),.3f);
        Require(grid.GetEstablishedFoodTrailStrength(new Vector2(1.5f,.5f),snapshot)==0,"Evaporated/reactivated cell reused old eligibility");
        Debug.Log("RETURN TRAIL CHECK PASS: reinforcement retains eligibility; new and reactivated deposits are excluded");Clear();

        grid=Grid();for(int x=10;x<25;x++)grid.AddFoodTrailPheromone(new Vector2(x+.5f,.5f),.6f);ant=Ant(grid,new Vector2(10.5f,.5f),Vector2.right,"ReturningToNest");Set(ant,"carriedFoodAmount",1f);Call(ant,"UpdateFoodTrailDetection");
        Require(Get(ant,"currentState").ToString()=="ReturningToNest","Inbound joined only available route away from home");
        Debug.Log("RETURN TRAIL CHECK PASS: continuous but wrong-way candidate cannot interrupt homing");Clear();

        grid=Grid();grid.AddFoodTrailPheromone(new Vector2(10.5f,.5f),.6f);ant=Ant(grid,new Vector2(10.5f,.5f),Vector2.left,"ReturningToNest");Set(ant,"carriedFoodAmount",1f);Call(ant,"CaptureReturnTrailSnapshot");
        grid.AddFoodTrailPheromone(new Vector2(9.5f,.5f),.6f);grid.AddFoodTrailPheromone(new Vector2(8.5f,.5f),.6f);Call(ant,"UpdateFoodTrailDetection");
        Require(Get(ant,"currentState").ToString()=="ReturningToNest","Fresh farther samples completed an unestablished candidate");
        Debug.Log("RETURN TRAIL CHECK PASS: all three continuity samples must predate collection, not just the nearest cell");Clear();
    }

}

