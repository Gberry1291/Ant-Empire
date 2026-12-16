using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class PortalValidation
{
    static IEnumerator checks;
    static float deadline;
    static WorldLayer top, bottom;
    static WorldPortalEndpoint up, down;
    static readonly BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static PortalValidation() => EditorApplication.update += Tick;
    public static void Run()
    {
        SessionState.SetBool(nameof(PortalValidation), true);
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!Application.isPlaying) return;
        if (SessionState.GetBool(nameof(PortalValidation), false))
        {
            SessionState.SetBool(nameof(PortalValidation), false);
            deadline = Time.realtimeSinceStartup + 240;
            checks = Tests();
        }
        if (checks == null) return;
        try
        {
            Require(Time.realtimeSinceStartup < deadline, "Timeout");
            if (!checks.MoveNext()) { checks = null; EditorApplication.Exit(0); }
        }
        catch (Exception e) { checks = null; Debug.LogException(e); EditorApplication.Exit(1); }
    }

    static void Require(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    static void Set(object target, string name, object value) =>
        target.GetType().GetField(name, flags).SetValue(target, value);

    static GameObject Child(WorldLayer layer, string name, Vector2 p)
    {
        var o = new GameObject(name);
        o.transform.SetParent(layer.transform, false);
        o.transform.localPosition = p;
        return o;
    }

    static WorldLayer World(int id)
    {
        var root = new GameObject("Layer " + id);
        root.transform.position = Vector3.back * id * 2048;
        var world = root.AddComponent<WorldLayer>();
        world.Configure(id, root.name, Color.black, id < 0);
        Child(world,"Grid",new Vector2(-60,-60)).AddComponent<PheromoneGrid>();
        return world;
    }

    static AntMovement Worker(WorldLayer world, Vector2 p)
    {
        var o = Child(world, "Worker", p);
        o.layer = 3;
        var c = o.AddComponent<CircleCollider2D>();
        c.isTrigger = true;
        c.radius = .1f;
        var a = o.AddComponent<AntMovement>();
        o.AddComponent<AntExcavation>();
        return a;
    }

    static Vector2 Pos(AntMovement ant) => ant.GetComponent<Rigidbody2D>().position;

    static float FreeTravel(AntMovement ant, Vector2 direction)
    {
        Physics2D.SyncTransforms();
        return (float)typeof(AntMovement).GetMethod("SenseObstacle", flags)
            .Invoke(ant, new object[] { direction, 3f, null });
    }

    static void CheckRegistration(AntMovement ant, WorldLayer expected, WorldLayer previous)
    {
        var filter = new ContactFilter2D { useTriggers = true };
        var hits = new Collider2D[32];
        foreach (var layer in new[] {expected,previous})
        {
            int count = layer.Physics.OverlapCircle(Pos(ant),3,filter,hits);
            int found = 0;
            for (int i=0; i<count; ++i)
                if (hits[i] == ant.GetComponent<CircleCollider2D>()) found++;
            Require(found == (layer == expected ? 1 : 0), "Missing or stale body registration");
        }
    }

    static IEnumerator Tests()
    {
        UnityEngine.Random.InitState(492);
        top = World(0);
        bottom = World(-1);
        up = Child(bottom,"Up",Vector2.zero).AddComponent<WorldPortalEndpoint>();
        down = Child(top,"Down",Vector2.zero).AddComponent<WorldPortalEndpoint>();
        up.Configure("test",down,true);
        down.Configure("test",up,false);
        down.gameObject.AddComponent<NestScent>();
        var soil = Child(bottom,"Terrain",Vector2.zero).AddComponent<UndergroundTerrain>();
        Set(soil,"entrance",up.transform);
        soil.Initialize();
        var observer = Worker(top, Vector2.right*1.6f);
        observer.speed = 0;
        Require(FreeTravel(observer,Vector2.left) < .8f, "Ordinary worker can cross the hole");
        var block = Child(top,"Obstruction",Vector2.zero);
        block.layer = 6;
        block.AddComponent<CircleCollider2D>().radius = 1.5f;
        var a = Worker(bottom,Vector2.right*.95f);
        float until = Time.time + .6f;
        while (Time.time < until) yield return null;
        Require(up.Blocked > 0 && !a.InTransit && a.CurrentWorld == bottom,"Blocked arrival " + a.PortalStatus);
        block.SetActive(false);
        while (!a.InTransit) yield return null;
        Vector2 arrival = a.ReservedArrival.Value;
        observer.GetComponent<Rigidbody2D>().position = arrival.normalized * 1.6f;
        float available = FreeTravel(observer, -arrival.normalized);
        Require(available < .4f && !observer.InTransit,
            $"Resident sweep missed reservation at {arrival}, travel {available}");
        Object.Destroy(observer.gameObject);
        block.SetActive(true);
        until = Time.time + .5f;
        while (Time.time < until) yield return null;
        Require(a.CurrentWorld == bottom && down.Reservations == 0 && a.Ascents == 0, "Unsafe revalidation");
        block.SetActive(false);
        while (!a.InTransit) yield return null;
        a.enabled = false;
        Require(down.Reservations == 0,"Disabled ant leaked reservation");
        a.enabled = true;
        while (!a.InTransit) yield return null;
        down.enabled = false;
        Require(!a.InTransit && down.Reservations == 0,"Disabled endpoint leaked reservation");
        down.enabled = true;
        while (!a.InTransit) yield return null;
        Object.Destroy(a.gameObject);
        while (a != null) yield return null;
        Require(down.Reservations == 0,"Destroyed ant leaked reservation");
        Debug.Log("PORTAL CHECK PASS: obstruction, revalidation, cancellation, disable and destruction");

        a = Worker(bottom,Vector2.right*.95f);
        var b = Worker(top,Vector2.right*.95f);
        Set(b,"carriedFoodAmount",1f);
        while (!a.InTransit || !b.InTransit) yield return null;
        Require(up.Reservations == 1 && down.Reservations == 1 && b.CarriedFoodAmount == 1,"Opposing reservations");
        while (a.InTransit || b.InTransit) yield return null;
        Require(a.CurrentWorld == top && b.CurrentWorld == bottom && b.CarriedFoodAmount == 1,"Opposing arrivals");
        CheckRegistration(a,top,bottom);
        CheckRegistration(b,bottom,top);
        Require(top.Physics != bottom.Physics && WorldContext.Physics(a) == top.Physics &&
            WorldContext.Physics(b) == bottom.Physics,"Wrong scene");
        while (b.Deliveries == 0) yield return null;
        Require(Pos(b).magnitude >= 1.31f,"Early deposit");
        Object.Destroy(a.gameObject);
        Object.Destroy(b.gameObject);
        yield return null;
        Debug.Log("PORTAL CHECK PASS: concurrent opposite trips, load retained through emergence and clear deposit");

        var food = Child(top,"Sugar",new Vector2(2,0));
        var source = food.AddComponent<FoodSource>();
        Set(source,"infiniteSupply",true);
        food.AddComponent<FoodScent>().scentRadius = 8;
        var cube = food.AddComponent<BoxCollider2D>();
        cube.isTrigger = true;
        cube.size = Vector2.one*.8f;
        Time.timeScale = 5;
        Time.captureDeltaTime = .02f;
        foreach (int n in new[]{1,2,4,8})
        {
            var workers = new AntMovement[n];
            var loaded = new bool[n];
            var harvests = new int[n];
            for (int i=0; i<n; i++)
                workers[i] = Worker(bottom,Quaternion.Euler(0,0,360f*i/n)*Vector2.right*1.19f);
            int blocked = up.Blocked + down.Blocked;
            float lastDelivery = Time.time;
            bool reportedGap = false;
            int lastCount = 0;
            int orientations = 0;
            var turning = new bool[n];
            until = Time.time + 60;
            while (Time.time < until)
            {
                yield return null;
                int goingUp = 0, goingDown = 0, completed = 0;
                for (int i=0; i<n; i++)
                {
                    var w = workers[i];
                    bool orienting = w.ImmediateObjective == "OrientingForReturn";
                    if (orienting)
                    {
                        Require(w.CurrentWorld == top && w.CarriedFoodAmount == 1 && !w.InTransit,"Invalid orientation");
                        if (!turning[i]) orientations++;
                    }
                    turning[i] = orienting;
                    completed += w.Deliveries;
                    if (!loaded[i] && w.CarriedFoodAmount > 0)
                    {
                        Require(w.CurrentWorld == top && w.CarriedFoodAmount == 1, "Invalid harvest");
                        harvests[i]++;
                    }
                    loaded[i] = w.CarriedFoodAmount > 0;
                    Require(harvests[i] == w.Deliveries + (loaded[i] ? 1 : 0), "Lost or duplicated load");
                    if (w.InTransit && w.CurrentWorld == top) goingDown++;
                    if (w.InTransit && w.CurrentWorld == bottom) goingUp++;
                    Require(Pos(w).magnitude >= .848f, "Interior overlap " + Pos(w));
                    Require(w.Descents - w.Deliveries == (w.CurrentWorld == bottom && w.CarriedFoodAmount > 0 ? 1 : 0), "Inventory mismatch");
                    Require(w.gameObject.scene == w.CurrentWorld.gameObject.scene &&
                        typeof(AntMovement).GetField("pheromoneGrid",flags).GetValue(w) == (object)w.CurrentWorld.GetComponentInChildren<PheromoneGrid>(), "World binding");
                    for (int j=0; j<i; j++)
                    {
                        if (w.InTransit && workers[j].InTransit && w.DestinationLevel == workers[j].DestinationLevel)
                            Require(Vector2.Distance(w.ReservedArrival.Value,workers[j].ReservedArrival.Value) >= .32f,
                                "Overlapping reservations");
                        Require(w.CurrentWorld != workers[j].CurrentWorld || Vector2.Distance(Pos(w),Pos(workers[j])) >= .299f, "Worker overlap");
                    }
                }
                if (lastCount != completed) { lastDelivery = Time.time; lastCount = completed; reportedGap = false; }
                if (!reportedGap && Time.time - lastDelivery > 8)
                {
                    reportedGap = true;
                    foreach (var worker in workers)
                        Debug.Log("PORTAL gap " + Pos(worker) + " " + worker.PortalStatus + "\n" + worker.TrafficStatus);
                }
                Require(Time.time - lastDelivery < 15, "Colony stopped delivering n=" + n);
                Require(up.Reservations == goingDown && down.Reservations == goingUp,"Reservation mismatch");
            }
            int asc=0, desc=0, deliveries=0, stalls=0;
            float wait=0;
            foreach (var w in workers)
            {
                asc+=w.Ascents; desc+=w.Descents; deliveries+=w.Deliveries; stalls+=w.PortalStalls; wait+=w.TotalPortalWait;
                Debug.Log("PORTAL worker " + Pos(w) + " " + w.PortalStatus);
                Object.Destroy(w.gameObject);
            }
            Debug.Log($"PORTAL CHECK n={n} seconds=60 asc={asc} desc={desc} deliveries={deliveries} meanWait={wait/Math.Max(1,asc+desc):F3} blocked={up.Blocked+down.Blocked-blocked} stalls={stalls}");
            Require(deliveries >= 2*n, "Insufficient cycles");
            Require(orientations > 0, "No post-harvest turn observed");
            Debug.Log($"PORTAL CHECK n={n} observed turns={orientations}");
            yield return null;
        }
        Debug.Log("PORTAL CHECK PASS: continuous foraging");

        // Approach from the opposite rim. Keep the food outside visual range
        // until the worker has cleared the entrance.
        food.transform.position = Vector2.up * 3.5f;
        foreach (bool overlap in new[]{true,false})
        {
            // Remove previous colonies' established routes to isolate first discovery.
            var grid = top.GetComponentInChildren<PheromoneGrid>();
            typeof(PheromoneGrid).GetMethod("EvaporateFoodTrails",flags).Invoke(grid,new object[]{1000f});
            food.GetComponent<FoodScent>().scentRadius = overlap ? 8f : 2f;
            var worker = Worker(bottom, (overlap ? Vector2.down : Vector2.up) * 1.19f);
            Set(worker,"debugNavigationEvents",true);
            bool gradient = false, abandoned = false, followed = false;
            until = Time.time + 90;
            while (worker.Deliveries < 2 && Time.time < until)
            {
                yield return null;
                Require(Pos(worker).magnitude >= .848f, "Entrance overlap");
                if (worker.CurrentWorld != top || worker.InTransit || worker.CarriedFoodAmount > 0) continue;
                string state = typeof(AntMovement).GetField("currentState",flags).GetValue(worker).ToString();
                string reason = (string)typeof(AntMovement).GetField("navigationLastExitReason",flags).GetValue(worker);
                gradient |= state == "FollowingScent" && reason == "Clear food scent gradient";
                if (worker.Deliveries == 0)
                {
                    followed |= state == "FollowingScent";
                    abandoned |= followed && state == "Exploring";
                }
            }
            Debug.Log($"PORTAL CHECK overlap={overlap} gradient={gradient} abandonedFirst={abandoned} asc={worker.Ascents} desc={worker.Descents} deliveries={worker.Deliveries} stalls={worker.PortalStalls}");
            Require(worker.Deliveries >= 2 && (!overlap || gradient && !abandoned), "Opposite rim foraging failed");
            Object.Destroy(worker.gameObject);
            yield return null;
        }
    }
}
