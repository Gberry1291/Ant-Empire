using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class ExcavationReturnValidation
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static IEnumerator routine;
    static ExcavationReturnValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("ReturnRouteValidation",true);EditorApplication.EnterPlaymode();}
    static void Tick()
    {
        if(!Application.isPlaying)return;
        if(routine==null&&SessionState.GetBool("ReturnRouteValidation",false)){SessionState.SetBool("ReturnRouteValidation",false);routine=Tests();}
        if(routine==null)return;
        try{if(!routine.MoveNext()){routine=null;EditorApplication.Exit(0);}}catch(Exception e){Debug.LogException(e);routine=null;EditorApplication.Exit(1);}
    }
    static void Check(bool value,string reason){if(!value)throw new Exception(reason);}
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    static object Get(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
    static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,F).Invoke(o,args);
    static GameObject Child(Transform parent,string name,Vector2 p)
    {var o=new GameObject(name);o.transform.SetParent(parent,false);o.transform.localPosition=p;return o;}
    static void SeedReturn(AntExcavation dig,AntMovement actor,Vector2 position,Vector2 destination)
    {
        Call(actor,"EndExcavationCycleNavigation");Set(dig,"recoveryDistance",0f);Set(dig,"navigationWaitUntil",0f);Set(dig,"recoveryAttempts",0);
        actor.GetComponent<Rigidbody2D>().position=position;Physics2D.SyncTransforms();
        Set(dig,"carryingDirt",false);Set(dig,"workStage",AntExcavation.ExcavationWorkStage.ReturningToDigSite);Set(dig,"rememberedWorkingPosition",destination);Set(dig,"cycleGoal",destination);Set(dig,"hasDigSite",true);Call(dig,"BeginRouteReturn");
    }
    static IEnumerator Tests()
    {
        var root=new GameObject("Return route fixture");root.transform.position=Vector3.forward*4096;
        var world=root.AddComponent<WorldLayer>();world.Configure(-2,"Return fixture",Color.black,true);
        var terrainObject=Child(root.transform,"Terrain",Vector2.zero);terrainObject.SetActive(false);
        var terrain=terrainObject.AddComponent<UndergroundTerrain>();Set(terrain,"width",128);Set(terrain,"height",24);Set(terrain,"cellSize",.5f);Set(terrain,"gridOrigin",new Vector2(-2,-6));Set(terrain,"initialChamberSize",new Vector2Int(6,6));terrainObject.SetActive(true);terrain.Initialize();
        for(int x=7;x<=86;x++)for(int y=12;y<=13;y++)terrain.TryExcavate(new Vector2Int(x,y));
        for(int x=83;x<=84;x++)for(int y=14;y<=23;y++)terrain.TryExcavate(new Vector2Int(x,y));
        var antObject=Child(root.transform,"Ant",new Vector2(0,.25f));antObject.layer=3;antObject.AddComponent<CircleCollider2D>().radius=.1f;
        var actor=antObject.AddComponent<AntMovement>();actor.enabled=false;Set(actor,"currentDirection",Vector2.down);
        var dig=antObject.AddComponent<AntExcavation>();dig.DigMode=true;Set(dig,"terrain",terrain);Set(dig,"rememberedTerrain",terrain);Set(dig,"modeActive",true);Set(dig,"excavationRouteFollowingInfluence",0f);Set(dig,"logExcavationEvents",true);
        Physics2D.SyncTransforms();
        Vector2 origin=new Vector2(0,.25f);Set(dig,"rememberedWorkingPosition",origin);Set(dig,"carryingDirt",true);Set(dig,"workStage",AntExcavation.ExcavationWorkStage.CarryingDirt);Call(dig,"StartCarriedRoute",origin);
        for(int i=1;i<=160;i++)Call(dig,"DepositCarriedRoute",new Vector2((i-1)*.25f,.25f),new Vector2(i*.25f,.25f));
        Check(dig.RouteRawSamples>64&&dig.StoredRouteWaypoints<=64&&dig.RouteCompressionOperations>0&&!dig.RouteRepresentationTruncated&&dig.RouteOriginRepresented,"Long straight route failed bounded faithful compression");
        Check((Vector2)Call(dig,"PersonalRoutePoint",0)==origin&&(Vector2)Call(dig,"PersonalRoutePoint",dig.StoredRouteWaypoints-1)==new Vector2(40,.25f),"Long route endpoints lost");
        Debug.Log("RETURN ROUTE CHECK PASS: 40m / more than 64 raw samples compressed without oldest overwrite; origin, endpoint and order retained without a pheromone grid");
        for(int i=1;i<=20;i++)Call(dig,"AddPersonalRoutePoint",new Vector2(40,.25f+i*.25f));
        Check(dig.StoredRouteWaypoints>=3&&dig.RouteOriginRepresented,"Essential bend was lost");
        Vector2 endpoint=new Vector2(40,5.25f),bend=new Vector2(40,.25f);
        SeedReturn(dig,actor,endpoint,origin);
        Vector2 direction=(Vector2)Call(dig,"ReturnGuidance",.2f);
        Check(direction.y<-.99f&&dig.ImmediateNavigationObjective==bend&&!dig.PheromoneGuidanceActive&&dig.ReturnWaypointIndex==1,"Pheromone-off route did not choose bend instead of final site");
        Vector2 cached=(Vector2)Call(dig,"ReturnGuidance",.01f);Check(cached.y<-.99f&&dig.ImmediateNavigationObjective==bend,"Sensing cache reverted to direct memory");
        Check(!(bool)Call(actor,"ExcavationNavigationSegmentClear",endpoint,origin)&&(bool)Call(actor,"ExcavationNavigationSegmentClear",endpoint,bend),"L-shaped corridor fixture invalid");
        Debug.Log("RETURN ROUTE CHECK PASS: independent personal waypoints and cached guidance retain a reachable bend when direct final-site steering crosses soil");
        Call(actor,"SetExcavationImmediateObjective",bend);
        object[] sense={Vector2.right,.8f,null};Call(actor,"SenseObstacle",sense);var hit=(RaycastHit2D)sense[2];Check(hit.collider!=null,"Border fixture has no side wall");Call(actor,"BeginBorder",hit);
        Vector2 borderGoal=(Vector2)Call(actor,"BorderGoal",false);Check(borderGoal.y<-.99f,"Border following used final destination instead of immediate waypoint");
        int side=(int)Get(actor,"borderSide");Set(actor,"borderClearTime",1f);Call(actor,"SetExcavationImmediateObjective",origin);
        Check((bool)Get(actor,"isFollowingBorder")&&(int)Get(actor,"borderSide")==side&&(float)Get(actor,"borderClearTime")==0f,"Objective transition silently changed border mode/side or retained old confirmation");
        Call(actor,"SetExcavationImmediateObjective",bend);Set(actor,"borderDistance",1f);Set(actor,"borderClearTime",1f);Set(actor,"borderExitConfirmation",.05f);
        Call(actor,"MoveAlongBorder",.04f);Check(!(bool)Get(actor,"isFollowingBorder"),"Border did not exit for accessible waypoint while final site was occluded");
        Check(dig.ReturnWaypointIndex==1,"Border handling skipped the held waypoint");
        Debug.Log("RETURN ROUTE CHECK PASS: immediate border goal, deliberate confirmation reset with preserved side, and goal-clear exit without final-site visibility");
        var entrance=Child(root.transform,"Recorded-route entrance",endpoint);Set(terrain,"entrance",entrance.transform);
        SeedReturn(dig,actor,endpoint,origin);Set(dig,"excavationRouteFollowingInfluence",0f);
        int previousReturns=dig.SuccessfulDigSiteReturns;float previousScale=Time.timeScale;Time.timeScale=4f;actor.enabled=true;
        float until=Time.realtimeSinceStartup+25f;var body=actor.GetComponent<Rigidbody2D>();var solidsFilter=new ContactFilter2D();solidsFilter.SetLayerMask(1<<6);solidsFilter.useTriggers=false;var contacts=new Collider2D[8];
        Vector2 lastPosition=body.position;float lastTime=Time.time;
        while(dig.SuccessfulDigSiteReturns==previousReturns&&Time.realtimeSinceStartup<until)
        {
            Check(Vector2.Distance(lastPosition,body.position)<=actor.speed*Mathf.Max(0f,Time.time-lastTime)+.1f,"Recorded L-route return teleported");
            Check(world.Physics.OverlapCircle(body.position,.099f,solidsFilter,contacts)==0,"Recorded L-route return clipped through soil");
            lastPosition=body.position;lastTime=Time.time;yield return null;
        }
        actor.enabled=false;Time.timeScale=previousScale;
        Check(dig.SuccessfulDigSiteReturns==previousReturns+1&&dig.ReturnWaypointsAdvanced>=2&&!dig.PheromoneGuidanceActive&&Vector2.Distance(body.position,origin)<=.35f,"Full no-pheromone L-route return failed: "+dig.ReturnNavigationStatus);
        Debug.Log("RETURN ROUTE CHECK PASS: real fixed-step return traverses the 45m L-corridor with pheromone disabled, advances waypoints, reaches remembered area and preserves physical safety");
        actor.GetComponent<Rigidbody2D>().position=endpoint;Set(actor,"currentDirection",Vector2.up);Physics2D.SyncTransforms();
        var beyond=Child(root.transform,"Obstacle beyond waypoint",new Vector2(40,5.75f));beyond.layer=6;beyond.AddComponent<BoxCollider2D>().size=new Vector2(1,.12f);Physics2D.SyncTransforms();
        Call(actor,"MoveExcavationCycleGuided",new Vector2(40,5.5f),Vector2.up);Check(!(bool)Get(actor,"isFollowingBorder"),"Obstacle beyond immediate waypoint prematurely triggered border following");
        UnityEngine.Object.DestroyImmediate(beyond);Physics2D.SyncTransforms();
        actor.GetComponent<Rigidbody2D>().position=new Vector2(40,3.25f);Set(actor,"currentDirection",Vector2.right);Vector2 beforeTurn=actor.GetComponent<Rigidbody2D>().position;
        Call(actor,"MoveExcavationCycleGuided",bend,Vector2.down);Check(actor.GetComponent<Rigidbody2D>().position==beforeTurn&&!(bool)Get(actor,"isFollowingBorder"),"Old heading caused motion/obstacle detour instead of turning to local objective");
        Debug.Log("RETURN ROUTE CHECK PASS: near-waypoint sensing excludes obstacles beyond the objective and sharp heading changes turn safely in place");
        Call(dig,"StartCarriedRoute",origin);
        for(int i=1;i<=110;i++)Call(dig,"AddPersonalRoutePoint",new Vector2(i*.25f,i%2==0?.25f:.75f));
        Check(dig.StoredRouteWaypoints==64&&dig.RouteRepresentationTruncated&&dig.RouteDiscardedPoints>0&&dig.RouteSaturationEvents>0&&dig.RouteOriginRepresented,"Overcomplex route was silently overwritten or grew unbounded");
        Check((Vector2)Call(dig,"PersonalRoutePoint",0)==origin&&(Vector2)Call(dig,"PersonalRoutePoint",63)==new Vector2(27.5f,.25f),"Truncated route did not retain both endpoints");
        Debug.Log("RETURN ROUTE CHECK PASS: overcomplex route explicitly reports saturation/truncation/discards while retaining origin and latest endpoint within 64 slots");
        Vector2 final=new Vector2(40,3.25f),awayWaypoint=new Vector2(40,5.25f),entry=new Vector2(40,4.25f);
        Call(dig,"StartCarriedRoute",final);Call(dig,"AddPersonalRoutePoint",awayWaypoint);Call(dig,"AddPersonalRoutePoint",entry);SeedReturn(dig,actor,entry,final);Call(dig,"ReturnGuidance",.2f);
        int recoveries=(int)Get(dig,"totalRecoveries");
        for(int i=1;i<=5;i++){actor.GetComponent<Rigidbody2D>().position=entry+Vector2.up*(i*.1f);Call(dig,"MeasureReturnProgress",.5f,true);}
        Check((int)Get(dig,"totalRecoveries")==recoveries&&(bool)Get(dig,"routeProgressWithoutFinalProgress"),"Valid waypoint progress away from final destination triggered recovery");
        Check(dig.TimeWithoutRouteProgress<.01f,"Local progress timer ignored approach toward waypoint");
        Call(dig,"ResetReturnProgress");Set(dig,"returnRouteProgressTimeout",2f);bool recovered=false;
        for(int i=0;i<30&&!recovered;i++)
        {actor.GetComponent<Rigidbody2D>().position=entry+Vector2.up*.5f+new Vector2(Mathf.Sin(i*1.5f),Mathf.Cos(i*1.5f))*.04f;recovered=(bool)Call(dig,"MeasureReturnProgress",.5f,true);}
        Check(recovered&&(int)Get(dig,"totalRecoveries")>recoveries&&dig.RememberedExcavationPosition==final&&dig.ReturnWaypointIndex==1,"Wandering indefinitely reset progress or discarded destination/waypoint");
        Check((float)Get(dig,"routeSuppressedUntil")>Time.time,"Unhelpful guidance not suppressed during bounded correction");
        Vector2 recoveryExpected=Quaternion.Euler(0,0,60)*(dig.ImmediateNavigationObjective-actor.GetComponent<Rigidbody2D>().position).normalized;
        Check(Vector2.Dot((Vector2)Get(dig,"recoveryDirection"),recoveryExpected)>.999f,"Recovery reverted to the competing final-site objective");
        Debug.Log("RETURN ROUTE CHECK PASS: independent local/final progress permits valid detours but detects physical wandering with pheromone disabled and preserves route/memory during recovery");
        Vector2 gapOrigin=new Vector2(20.35f,.25f),gapEntry=new Vector2(19.65f,.25f);
        Call(dig,"StartCarriedRoute",gapOrigin);Call(dig,"AddPersonalRoutePoint",gapEntry);SeedReturn(dig,actor,gapEntry,gapOrigin);
        var lower=Child(root.transform,"Narrow gap lower",new Vector2(20,.065f));lower.layer=6;lower.AddComponent<BoxCollider2D>().size=new Vector2(.12f,.13f);
        var upper=Child(root.transform,"Narrow gap upper",new Vector2(20,.685f));upper.layer=6;upper.AddComponent<BoxCollider2D>().size=new Vector2(.12f,.63f);Physics2D.SyncTransforms();
        Check((bool)Call(actor,"ExcavationInteractionClear",gapEntry,gapOrigin)&&!(bool)Call(actor,"ExcavationNavigationSegmentClear",gapEntry,gapOrigin),"Narrow passage fixture did not separate ray visibility from navigation-footprint accessibility");
        Call(dig,"ReturnGuidance",.2f);int held=dig.ReturnWaypointIndex;
        Check((bool)Get(dig,"usingPersonalRoute")&&!(bool)Get(dig,"waypointLocallyClear")&&dig.ImmediateNavigationObjective==gapOrigin,"Ray-visible narrow waypoint was incorrectly certified or abandoned");
        Call(dig,"CoolDownFailedReturnObjective");Call(dig,"ReturnGuidance",.2f);
        Check((bool)Get(dig,"routeObjectiveWaiting")&&dig.ReturnWaypointIndex==held,"Failed objective immediately reselected/skipped instead of bounded cooldown");
        Set(dig,"failedReturnWaypointUntil",-1f);Call(dig,"ReturnGuidance",.2f);Check(!(bool)Get(dig,"routeObjectiveWaiting")&&dig.ReturnWaypointIndex==held,"Waypoint did not retry after cooldown or cursor jumped backwards");
        Debug.Log("RETURN ROUTE CHECK PASS: within-range ray-visible passage still requires navigation-footprint clearance; failed waypoint is held through bounded cooldown and retried without cursor reset");
        dig.DigMode=false;UnityEngine.Object.Destroy(root);yield return null;
        var wide = UndergroundTrafficEncounter(false);
        while (wide.MoveNext()) yield return wide.Current;
        var narrow = UndergroundTrafficEncounter(true);
        while (narrow.MoveNext()) yield return narrow.Current;
        var group = CooperativeTraffic();
        while (group.MoveNext()) yield return group.Current;
        var surface = SurfaceExplorers();
        while (surface.MoveNext()) yield return surface.Current;
    }

    static UndergroundTerrain TrafficTerrain(string name, Vector2 entrancePosition, Vector2Int chamberSize)
    {
        var root = new GameObject(name);
        var world = root.AddComponent<WorldLayer>();
        world.Configure(-3, name, Color.black, true);
        var entrance = Child(root.transform, "Entrance", entrancePosition);
        var soil = Child(root.transform, "Soil", Vector2.zero).AddComponent<UndergroundTerrain>();
        Set(soil, "entrance", entrance.transform);
        Set(soil, "width", 48);
        Set(soil, "height", 24);
        Set(soil, "cellSize", .5f);
        Set(soil, "gridOrigin", new Vector2(-12, -6));
        Set(soil, "initialChamberSize", chamberSize);
        soil.Initialize();
        return soil;
    }

    static AntMovement TrafficActor(Transform root, string name, Vector2 point, Vector2 heading)
    {
        var obj = Child(root, name, point);
        obj.layer = 3;
        var circle = obj.AddComponent<CircleCollider2D>();
        circle.radius = .15f;
        circle.isTrigger = true;
        var actor = obj.AddComponent<AntMovement>();
        actor.enabled = false;
        Set(actor, "currentDirection", heading);
        return actor;
    }

    static Vector2 Position(AntMovement actor) => actor.GetComponent<Rigidbody2D>().position;

    static void CheckTrafficClearance(AntMovement[] actors, PhysicsScene2D physics)
    {
        var filter = new ContactFilter2D();
        filter.SetLayerMask(1 << 6);
        var solids = new Collider2D[8];
        for (int i = 0; i < actors.Length; i++)
        {
            Vector2 point = Position(actors[i]);
            if (physics.OverlapCircle(point, .149f, filter, solids) != 0)
                throw new Exception($"Traffic clipped soil at {actors[i].name} {point:F4}. {actors[i].TrafficStatus}");
            for (int j = 0; j < i; j++)
                Check(Vector2.Distance(point, Position(actors[j])) >= .299f, "Traffic clipped another ant");
        }
    }

    static IEnumerator UndergroundTrafficEncounter(bool narrow)
    {
        var soil = TrafficTerrain(narrow ? "Single-file encounter" : "Wide encounter", Vector2.left * 2.8f, new Vector2Int(28, 8));
        var root = soil.Layer.transform;
        float halfWidth = narrow ? .21f : .75f;
        foreach (int side in new[] { -1, 1 })
        {
            var wall = Child(root, "Passage wall", Vector2.up * side * (halfWidth + .05f));
            wall.layer = 6;
            wall.AddComponent<BoxCollider2D>().size = new Vector2(6, .1f);
        }
        var carrier = TrafficActor(root, "Carrier", Vector2.right, Vector2.left);
        var returner = TrafficActor(root, "Returner", Vector2.left, Vector2.right);
        var hauling = carrier.gameObject.AddComponent<AntExcavation>();
        var returning = returner.gameObject.AddComponent<AntExcavation>();
        var actors = new[] { carrier, returner };
        foreach (var dig in new[] { hauling, returning })
        {
            Set(dig, "rememberedTerrain", soil);
            Set(dig, "modeActive", true);
            dig.DigMode = true;
        }
        Vector2 site = Vector2.right * 2.8f;
        Set(hauling, "rememberedWorkingPosition", site);
        Set(hauling, "carryingDirt", true);
        Set(hauling, "entranceReentryArmed", true);
        Set(hauling, "workStage", AntExcavation.ExcavationWorkStage.CarryingDirt);
        Set(hauling, "travelProgressAnchor", Position(carrier));
        Call(hauling, "StartCarriedRoute", site);
        Call(returning, "StartCarriedRoute", site);
        Call(returning, "AddPersonalRoutePoint", Position(returner));
        SeedReturn(returning, returner, Position(returner), site);
        Physics2D.SyncTransforms();
        foreach (var actor in actors) actor.enabled = true;

        bool sawPass = false, sustained = false, crossed = false, paused = false;
        bool retreated = false, yielded = false, ended = false;
        float deadline = Time.fixedTime + (narrow ? 8f : 5f);
        while (Time.fixedTime < deadline)
        {
            yield return null;
            CheckTrafficClearance(actors, soil.Layer.Physics);
            foreach (var actor in actors)
            {
                bool passing = (bool)Get(actor, "trafficPassing");
                float elapsed = (float)Get(actor, "trafficElapsed");
                sawPass |= passing;
                if (passing)
                    Check(!(bool)actor.GetType().GetProperty("ExcavationTurningToObjective", F).GetValue(actor),
                        "Route alignment interrupted active traffic steering");
                sustained |= passing && elapsed > .1f && Mathf.Abs(Position(actor).y) > .025f;
                yielded |= passing && (bool)Get(actor, "trafficYielding");
                var actual = (Vector2)Get(actor, "trafficActual");
                retreated |= passing && Vector2.Dot(actual, actor == carrier ? Vector2.left : Vector2.right) < -.5f;
                string reason = (string)Get(actor, "trafficEndReason");
                ended |= reason != "None";
                Check(!passing || elapsed <= 2.04f, "Traffic elapsed past its commitment bound");
            }
            paused |= hauling.TrafficProgressSuspended || returning.TrafficProgressSuspended;
            crossed |= Position(carrier).x < Position(returner).x;
            if (!narrow && hauling.CompletedEntranceBlinks > 0 && returning.SuccessfulDigSiteReturns > 0) break;
            if (narrow && sawPass && ended && (retreated || yielded)) break;
        }
        Check(sawPass && paused, "Underground encounter did not enter traffic authority and bounded progress grace");
        if (narrow)
            Check(!crossed && ended && (retreated || yielded), "Single-file fixture did not observe a bounded yield or retreat");
        else
        {
            Check(sustained && crossed && hauling.CompletedEntranceBlinks == 1 && returning.SuccessfulDigSiteReturns == 1,
                $"Wide encounter failed to pass and resume both tasks. {hauling.DirtCycleStatus} | {returning.DirtCycleStatus}");
            Check((int)Get(hauling, "totalRecoveries") == 0 && (int)Get(returning, "totalRecoveries") == 0,
                "A pass in a wide passage triggered excavation recovery");
        }
        Check(hauling.RememberedExcavationPosition == site && returning.RememberedExcavationPosition == site &&
            returning.RouteOriginRepresented, "Traffic changed excavation site or the returning personal route");
        Debug.Log($"RETURN ROUTE CHECK PASS: underground {(narrow ? "single-file fallback" : "opposing carrier/returner passed and resumed tasks")}; yielded={yielded}, retreated={retreated}, ended={ended}");
        UnityEngine.Object.Destroy(root.gameObject);
        yield return null;
    }

    static IEnumerator CooperativeTraffic()
    {
        UnityEngine.Random.InitState(9317);
        var soil = TrafficTerrain("Four excavators", Vector2.zero, new Vector2Int(8, 8));
        var actors = new AntMovement[4];
        var workers = new AntExcavation[4];
        for (int i = 0; i < actors.Length; i++)
        {
            actors[i] = TrafficActor(soil.Layer.transform, $"Worker {i + 1}", new Vector2(1.7f, -.75f + .5f * i), Vector2.right);
            workers[i] = actors[i].gameObject.AddComponent<AntExcavation>();
            Set(workers[i], "excavationDuration", .5f);
        }
        workers[0].DigMode = true;
        actors[0].enabled = true;
        float deadline = Time.fixedTime + 4f;
        while (!workers[0].ExcavationEffortId.HasValue && Time.fixedTime < deadline) yield return null;
        var effort = workers[0].ExcavationEffortId;
        Check(effort.HasValue, "Four-ant fixture could not establish an excavation effort");
        for (int i = 1; i < actors.Length; i++) { workers[i].DigMode = true; actors[i].enabled = true; }
        float[] waiting = new float[4], lastElapsed = new float[4];
        string[] lastEnd = new string[4];
        int passes = 0, timeouts = 0, joined = 0;
        float start = Time.fixedTime, sampled = start;
        while (Time.fixedTime < start + 20f)
        {
            yield return null;
            if (sampled == Time.fixedTime) continue;
            CheckTrafficClearance(actors, soil.Layer.Physics);
            int shared = 0;
            for (int i = 0; i < actors.Length; i++)
            {
                var actor = actors[i];
                if (workers[i].ExcavationEffortId == effort) shared++;
                if ((bool)Get(actor, "antMovementBlocked") &&
                    ((bool)Get(actor, "trafficOwnedStep") || Get(actor, "trafficFollowingPeer") != null))
                    waiting[i] += Time.fixedTime - sampled;
                string end = (string)Get(actor, "trafficEndReason");
                float elapsed = (float)Get(actor, "trafficElapsed");
                bool ended = lastEnd[i] != end || (lastElapsed[i] > 0f && elapsed == 0f);
                if (ended && end.StartsWith("Passing peer cleared")) passes++;
                if (ended && end.StartsWith("Passing timed out")) timeouts++;
                lastEnd[i] = end;
                lastElapsed[i] = elapsed;
            }
            joined = Mathf.Max(joined, shared);
            sampled = Time.fixedTime;
        }
        int dug = 0, delivered = 0, recovery = 0;
        float blocked = 0f;
        for (int i = 0; i < workers.Length; i++)
        {
            Check(workers[i].SuccessfulDirtDeposits <= workers[i].SuccessfulExcavations, "Cooperative traffic duplicated a dirt load");
            dug += workers[i].SuccessfulExcavations;
            delivered += workers[i].SuccessfulDirtDeposits;
            recovery += (int)Get(workers[i], "totalRecoveries");
            blocked += waiting[i];
        }
        Check(joined == 4 && dug > 0 && delivered > 0, "Four-ant fixture did not exercise shared excavation and delivery");
        Debug.Log($"RETURN ROUTE CHECK PASS: four-ant observation over 20 s; peak shared effort={joined}, excavations={dug}, deliveries={delivered}, traffic-blocked ant-seconds≈{blocked:F2}, peer-clear events≈{passes}, timeouts≈{timeouts}, navigation recoveries={recovery}");
        UnityEngine.Object.Destroy(soil.Layer.gameObject);
        yield return null;
    }

    static IEnumerator SurfaceExplorers()
    {
        var root = new GameObject("Surface traffic");
        var world = root.AddComponent<WorldLayer>();
        world.Configure(0, "Surface traffic", Color.black, false);
        Child(root.transform, "Grid", new Vector2(-20, -20)).AddComponent<PheromoneGrid>();
        var east = TrafficActor(root.transform, "East explorer", Vector2.left, Vector2.right);
        var west = TrafficActor(root.transform, "West explorer", Vector2.right, Vector2.left);
        var actors = new[] { east, west };
        foreach (var actor in actors)
        {
            actor.zigZagAngle = 0f;
            actor.enabled = true;
        }
        yield return null; // Start initializes exploration direction.
        Set(east, "generalDirection", Vector2.right);
        Set(west, "generalDirection", Vector2.left);
        Set(east, "currentDirection", Vector2.right);
        Set(west, "currentDirection", Vector2.left);
        bool sawDeflection = false;
        float deadline = Time.fixedTime + 2f;
        while (Time.fixedTime < deadline && Position(east).x < Position(west).x)
        {
            yield return null;
            CheckTrafficClearance(actors, world.Physics);
            if (!(bool)Get(east, "trafficPassing")) continue;
            Vector2 navigation = (Vector2)Get(east, "trafficIntention");
            Vector2 actual = (Vector2)Get(east, "trafficActual");
            Check(Vector2.Dot(navigation, Vector2.right) > .999f, "Surface exploration used the prior deflection as its navigation intention");
            sawDeflection |= actual.y < -.05f;
        }
        Check(sawDeflection && Position(east).x >= Position(west).x, "Surface explorers did not pass with stable navigation intentions");
        Debug.Log("RETURN ROUTE CHECK PASS: surface explorers passed in real FixedUpdate with stable task bearings");
        UnityEngine.Object.Destroy(root);
        yield return null;
    }
}
