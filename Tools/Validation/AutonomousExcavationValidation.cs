using System;
using System.Collections;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class AutonomousExcavationValidation
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static IEnumerator routine;
    static AntExcavation watchedBlinkAnt;
    static AntMovement blinkConcurrentActor;static Vector2 blinkConcurrentPosition;
    static float blinkStartedAt;static Vector2 blinkPosition,blinkMemory;static Scene blinkScene;static int observedBlinks;static string blinkFailure;
    static void ObserveBlink(bool started)
    {
        var ant=watchedBlinkAnt;var actor=ant.GetComponent<AntMovement>();var body=actor.GetComponent<Rigidbody2D>();var sprite=actor.GetComponent<SpriteRenderer>();
        if(started)
        {
            if(observedBlinks==0&&blinkConcurrentActor!=null)blinkConcurrentPosition=blinkConcurrentActor.GetComponent<Rigidbody2D>().position;
            blinkStartedAt=Time.time;blinkPosition=body.position;blinkMemory=ant.RememberedExcavationPosition;blinkScene=ant.gameObject.scene;
            if(sprite==null||sprite.enabled||ant.CarryingDirt||!ant.EntranceBlinkActive)blinkFailure="Blink did not hide visuals / clear one load";
            if(observedBlinks==0){var manager=UnityEngine.Object.FindAnyObjectByType<WorldLayerManager>();int selected=manager.SelectedLayer.LevelId;manager.SelectLevel(-1);manager.SelectLevel(0);manager.SelectLevel(selected);if(sprite.enabled)blinkFailure="World switching exposed blinking ant";}
        }
        else
        {
            observedBlinks++;
            if(observedBlinks==1&&blinkConcurrentActor!=null&&Vector2.Distance(blinkConcurrentPosition,blinkConcurrentActor.GetComponent<Rigidbody2D>().position)<.001f)blinkFailure="Other world simulation did not move during blink";
            if(Time.time-blinkStartedAt<.299f||body.position!=blinkPosition||ant.RememberedExcavationPosition!=blinkMemory||ant.gameObject.scene!=blinkScene)blinkFailure="Blink duration, position, memory or world changed";
            if(sprite==null||!sprite.enabled||ant.EntranceBlinkActive)blinkFailure="Renderer not restored";
            Vector2 heading=(Vector2)typeof(AntMovement).GetField("currentDirection",F).GetValue(actor);
            if(ant.LastBlinkInwardHeading.sqrMagnitude<.1f||Vector2.Dot(heading,ant.LastBlinkInwardHeading)<.999f||Vector2.Dot(actor.transform.up,heading)<.999f)blinkFailure=$"Logical/visual inward headings not synchronized: heading={heading} visualUp={actor.transform.up} inward={ant.LastBlinkInwardHeading}";
            if((bool)Call(actor,"ExcavationRouteHeadingClear",-ant.LastBlinkArrivalHeading)&&Vector2.Dot(-ant.LastBlinkArrivalHeading,ant.LastBlinkInwardHeading)<.999f)blinkFailure="Clear reversed arrival heading was not preferred";
        }
    }
    static AutonomousExcavationValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("DigValidation",true);EditorApplication.EnterPlaymode();}
    public static void RunTrafficBenchmark()
    {
        SessionState.SetBool("DigTrafficBenchmark", true);
        EditorApplication.EnterPlaymode();
    }
    public static void RunTrafficBenchmarkWithStalls()
    {
        SessionState.SetBool("DigTrafficBenchmarkStalls", true);
        RunTrafficBenchmark();
    }
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    static object Call(object o,string n,params object[] a)=>o.GetType().GetMethod(n,F).Invoke(o,a);
    static void Check(bool b,string m){if(!b)throw new Exception(m);}
    static void Tick()
    {
        if(!Application.isPlaying)return;
        if(routine==null&&SessionState.GetBool("DigValidation",false)){SessionState.SetBool("DigValidation",false);routine=Tests();}
        if (routine == null && SessionState.GetBool("DigTrafficBenchmark", false))
        {
            SessionState.SetBool("DigTrafficBenchmark", false);
            bool logStalls = SessionState.GetBool("DigTrafficBenchmarkStalls", false);
            SessionState.SetBool("DigTrafficBenchmarkStalls", false);
            routine = TrafficBenchmark(logStalls);
        }
        if(routine==null)return;
        try{if(!routine.MoveNext()){routine=null;EditorApplication.Exit(0);}}
        catch(Exception e){routine=null;Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static GameObject Child(WorldLayer w,string n,Vector2 p)
    {var o=new GameObject(n);o.transform.SetParent(w.transform,false);o.transform.localPosition=p;return o;}
    static WorldLayer World(int id)
    {var o=new GameObject("DigTest world "+id);o.transform.position=Vector3.forward*(-id*2048);var w=o.AddComponent<WorldLayer>();w.Configure(id,"Test",Color.black,id<0);return w;}
    static AntExcavation Ant(WorldLayer w,Vector2 p,Vector2 direction)
    {
        var o=Child(w,"DigTest ant",p);o.layer=3;var c=o.AddComponent<CircleCollider2D>();c.radius=.15f;
        var a=o.AddComponent<AntMovement>();a.enabled=false;Set(a,"currentDirection",direction);
        var d=o.AddComponent<AntExcavation>();d.DigMode=true;Physics2D.SyncTransforms();return d;
    }
    static void ValidateFiveWorkers()
    {
        var world = World(-3);
        var terrainObject = Child(world, "Five-worker terrain", Vector2.zero);
        terrainObject.SetActive(false);
        var terrain = terrainObject.AddComponent<UndergroundTerrain>();
        Set(terrain, "cellSize", .5f);
        Set(terrain, "initialChamberSize", new Vector2Int(8,8));
        Set(terrain, "width", 20);
        Set(terrain, "height", 20);
        Set(terrain, "gridOrigin", new Vector2(-5,-5));
        terrainObject.SetActive(true);
        terrain.Initialize();

        var workers = new AntExcavation[5];
        int[] rowOffsets = { 0, -1, 1, -2, 2 };
        var selectedCells = new HashSet<Vector2Int>();
        int firstRow = int.MaxValue, lastRow = int.MinValue;
        for (int i = 0; i < workers.Length; i++)
        {
            AntExcavation ant = workers[i] = Ant(world, new Vector2(1.81f, .25f + rowOffsets[i]*.5f), Vector2.right);
            Set(ant, "excavationDuration", .05f);
            Set(ant, "logExcavationStalls", true);
        }
        // Select with all bodies present before allowing any worker to finish a cell.
        foreach (var ant in workers)
        {
            Check(ant.TryHandleFixedStep(.02f) && ant.HasDiggingTarget &&
                ant.ExcavationEffortId == workers[0].ExcavationEffortId &&
                ant.ExcavationEffortDirection.Equals(workers[0].ExcavationEffortDirection) &&
                selectedCells.Add(ant.TargetCell), "Five-worker fixture did not share one direction with exclusive targets");
            firstRow = Mathf.Min(firstRow, ant.TargetCell.y);
            lastRow = Mathf.Max(lastRow, ant.TargetCell.y);
        }
        Check(workers[0].ExcavationEffortParticipants == 5, "Five-worker participant count mismatch");
        foreach (var ant in workers)
        {
            ant.TryHandleFixedStep(.1f);
            Check(ant.SuccessfulExcavations == 1 && ant.CarryingDirt && ant.TotalDetectedExcavationStalls == 0,
                "Five-worker fixture did not complete one owned load per worker");
        }
        Debug.Log($"EXCAVATION CHECK PASS: five participants independently completed {selectedCells.Count} cells; observed lateral span between cell centers={(lastRow-firstRow)*terrain.CellSize:F2} world units");
        UnityEngine.Object.DestroyImmediate(world.gameObject);
    }
    static UndergroundTerrain FrontTerrain(WorldLayer world, Vector2Int chamber)
    {
        var obj = Child(world, "Lateral front terrain", Vector2.zero);
        obj.SetActive(false);
        var terrain = obj.AddComponent<UndergroundTerrain>();
        Set(terrain, "cellSize", .5f);
        Set(terrain, "initialChamberSize", chamber);
        Set(terrain, "entrance", Child(world, "Front fixture entrance", new Vector2(.25f, .25f)).transform);
        Set(terrain, "width", 20);
        Set(terrain, "height", 20);
        Set(terrain, "gridOrigin", new Vector2(-5, -5));
        obj.SetActive(true);
        terrain.Initialize();
        return terrain;
    }

    static void JoinReturningWorker(AntExcavation ant, AntExcavation worker, UndergroundTerrain terrain)
    {
        Vector2 position = worker.GetComponent<Rigidbody2D>().position;
        var effort = typeof(AntExcavation).GetField("effort", F).GetValue(worker);
        Call(ant, "SetExcavationEffort", effort, true, "Validation shared front");
        Set(ant, "localFrontier", position);
        Set(ant, "rememberedTerrain", terrain);
        Set(ant, "rememberedWorkingPosition", position);
        Set(ant, "rememberedSoilCell", worker.TargetCell);
        Set(ant, "hasDigSite", true);
        Call(ant, "ChangeWorkStage", AntExcavation.ExcavationWorkStage.ReturningToDigSite, "Validation returning from delivery");
    }

    static void ValidateLateralFront(bool narrow, bool irregular, int workers)
    {
        var world = World(narrow ? -6 : irregular ? -5 : -4);
        var terrain = FrontTerrain(world, narrow ? new Vector2Int(6, 1) : new Vector2Int(6, 8));
        if (irregular)
        {
            var notch = terrain.WorldToCell(new Vector2(1.75f, -.25f));
            Check(terrain.TryExcavate(notch), "Could not create irregular front notch");
        }
        var leader = Ant(world, new Vector2(1.31f, .25f), Vector2.right);
        Set(leader, "excavationDuration", 120f);
        Check(leader.TryHandleFixedStep(.02f) && leader.IsDigging &&
            leader.ExcavationEffortDirection.x > .9f, "Front fixture did not start forward excavation");
        var leaderCell = leader.TargetCell;
        if (narrow)
        {
            // Isolate the one productive face while preserving the real narrow soil walls.
            var owner = Child(world, "Reserved non-front soil", Vector2.zero);
            for (int y = 0; y < terrain.Data.Height; y++)
            for (int x = 0; x < terrain.Data.Width; x++)
                if (new Vector2Int(x, y) != leaderCell) terrain.Data.TryReserve(x, y, owner);
        }
        var returning = Ant(world, new Vector2(.74f, .25f), Vector2.right);
        Set(returning, "excavationDuration", 120f);
        var actors = new List<AntExcavation> { leader, returning };
        JoinReturningWorker(returning, leader, terrain);
        var before = returning.GetComponent<Rigidbody2D>().position;
        var remembered = returning.RememberedExcavationPosition;
        Check(Vector2.Distance(before, remembered) > .35f, "Return fixture started within ordinary arrival tolerance");
        var returnMotor = returning.GetComponent<AntMovement>();
        if (narrow) SeedReturnPass(returning, leader.GetComponent<AntMovement>());
        Check(returning.TryHandleFixedStep(.02f) && returning.WorkStage == AntExcavation.ExcavationWorkStage.SeekingSoil,
            "Occupied remembered site did not hand off to local search: " + returning.ExcavationDiagnosticStatus);
        Check(returning.RememberedExcavationPosition == remembered &&
            returning.GetComponent<Rigidbody2D>().position == before, "Front handoff changed memory or jumped the ant");
        if (narrow)
        {
            Check(returning.SuccessfulDigSiteReturns == 1 && !TrafficSteers(returnMotor), "Obsolete pass outlived the occupied-front handoff");
            Debug.Log("EXCAVATION CHECK PASS: occupied front hands off immediately during an ordinary pass");
        }
        for (int i = 2; i < workers; i++)
        {
            var ant = Ant(world, new Vector2(1.31f, i == 2 ? -1.25f : 1.65f), Vector2.right);
            JoinReturningWorker(ant, leader, terrain);
            // These ants are already at adjacent parts of the same front.
            Call(ant, "ChangeWorkStage", AntExcavation.ExcavationWorkStage.SeekingSoil, "Validation at adjacent front");
            Set(ant, "excavationDuration", 120f);
            actors.Add(ant);
        }
        var claimed = new HashSet<Vector2Int>();
        int simultaneous = 0;
        for (int step = 0; step < 260; step++)
        {
            foreach (var ant in actors)
            {
                ant.TryHandleFixedStep(.02f);
                Physics2D.SyncTransforms();
            }
            claimed.Clear();
            int diggingNow = 0;
            for (int i = 0; i < actors.Count; i++)
            {
                var ant = actors[i];
                Check(ant.ExcavationEffortId == leader.ExcavationEffortId &&
                    ant.ExcavationEffortDirection == leader.ExcavationEffortDirection, "Front search changed effort or direction");
                Vector2 position = ant.GetComponent<Rigidbody2D>().position;
                if (ant.IsDigging) diggingNow++;
                if (ant.HasDiggingTarget)
                    Check(claimed.Add(ant.TargetCell), "Two workers shared a soil reservation");
                for (int j = 0; j < i; j++)
                    Check(Vector2.Distance(position, actors[j].GetComponent<Rigidbody2D>().position) >= .319f, "Lateral search overlapped another ant");
            }
            simultaneous = Mathf.Max(simultaneous, diggingNow);
            if (!narrow && simultaneous == workers) break;
        }
        if (narrow)
        {
            Set(returning, "logExcavationStalls", true);
            var waitingPosition = returning.GetComponent<Rigidbody2D>().position;
            for (int step = 0; step < 125; step++)
            {
                returning.TryHandleFixedStep(.02f);
                Physics2D.SyncTransforms();
            }
            Check(!returning.HasDiggingTarget && returning.DiggingStatus.Contains("waiting for working space") &&
                Vector2.Distance(waitingPosition, returning.GetComponent<Rigidbody2D>().position) < .001f,
                "Narrow front did not settle into waiting: " + returning.ExcavationDiagnosticStatus);
            Check(returning.TotalDetectedExcavationStalls == 0, "Ordinary narrow-front waiting triggered a stall warning");
            leader.DigMode = false;
            leader.gameObject.SetActive(false);
            Physics2D.SyncTransforms();
            for (int step = 0; step < 100 && !returning.HasDiggingTarget; step++)
            {
                returning.TryHandleFixedStep(.02f);
                Physics2D.SyncTransforms();
            }
            Check(returning.DigMode && returning.HasDiggingTarget && returning.TargetCell == leaderCell,
                "Waiting worker did not resume when the occupied front cleared");
        }
        else
            Check(simultaneous == workers && returning.TargetCell != leaderCell &&
                returning.RememberedExcavationPosition == remembered,
                $"Front did not distribute workers (simultaneous={simultaneous}): " + returning.ExcavationDiagnosticStatus);
        Debug.Log($"EXCAVATION CHECK PASS: occupied front workers={workers} narrow={narrow} irregular={irregular} simultaneous={simultaneous}");
        UnityEngine.Object.DestroyImmediate(world.gameObject);
    }

    static void ValidateIncrementalFrontSearch()
    {
        var world = World(-7);
        var terrain = FrontTerrain(world, new Vector2Int(6, 6));
        var worker = Ant(world, new Vector2(1.31f, .25f), Vector2.right);
        Set(worker, "excavationDuration", 120f);
        Check(worker.TryHandleFixedStep(.02f) && worker.IsDigging, "Incremental fixture lacked active worker");
        Vector2Int alternative = terrain.WorldToCell(new Vector2(1.75f, .75f));
        var owner = Child(world, "Unavailable test faces", Vector2.zero);
        for (int y = 0; y < terrain.Data.Height; y++)
        for (int x = 0; x < terrain.Data.Width; x++)
        {
            var cell = new Vector2Int(x, y);
            if (cell != worker.TargetCell && cell != alternative) terrain.Data.TryReserve(x, y, owner);
        }

        var returning = Ant(world, new Vector2(.98f, .25f), Vector2.right);
        JoinReturningWorker(returning, worker, terrain);
        Set(returning, "excavationDuration", 120f);
        var body = returning.GetComponent<Rigidbody2D>();
        Vector2 start = body.position;
        returning.TryHandleFixedStep(.02f);
        returning.TryHandleFixedStep(.02f);
        Check(!returning.HasDiggingTarget && (bool)typeof(AntExcavation).GetField("hasFrontWaypoint", F).GetValue(returning),
            "Blocked direct approach did not produce a lateral probe: " + returning.ExcavationDiagnosticStatus);
        for (int step = 1; step < 151 && !returning.IsDigging; step++)
        {
            returning.TryHandleFixedStep(.02f);
            Physics2D.SyncTransforms();
            worker.TryHandleFixedStep(.02f);
            Physics2D.SyncTransforms();
            Check(Vector2.Distance(body.position, worker.GetComponent<Rigidbody2D>().position) >= .319f,
                "Incremental front search crossed the worker footprint");
        }
        Check(returning.IsDigging && returning.TargetCell == alternative && worker.IsDigging &&
            body.position.y > start.y + .25f && returning.ExcavationEffortDirection == worker.ExcavationEffortDirection,
            "Incremental lateral movement did not discover the alternative: " + returning.ExcavationDiagnosticStatus);
        Debug.Log("EXCAVATION CHECK PASS: stepping laterally reveals an exposed face initially blocked by the worker");
        UnityEngine.Object.DestroyImmediate(world.gameObject);
    }

    static void ValidateFrontSearchClearance()
    {
        var world = World(-9);
        FrontTerrain(world, new Vector2Int(6, 6));
        var seeker = Ant(world, new Vector2(.65f, .25f), Vector2.right);
        Set(seeker, "modeActive", true);
        Set(seeker, "frontSearchActive", true);
        var blocker = Ant(world, new Vector2(1.04f, .25f), Vector2.right);
        blocker.DigMode = false;
        var movement = seeker.GetComponent<AntMovement>();
        var body = seeker.GetComponent<Rigidbody2D>();
        var blockerBody = blocker.GetComponent<Rigidbody2D>();

        object[] fullProbe = { body.position + Vector2.right * .2f, false, false };
        object[] tinyProbe = { body.position + Vector2.right * .03f, false, false };
        Check(!(bool)Call(movement, "ExcavationSearchStepClear", fullProbe) && (bool)fullProbe[2] &&
            (bool)Call(movement, "ExcavationSearchStepClear", tinyProbe),
            "Fixture must allow a tiny step while a peer blocks the full forward probe");
        object[] forwardProbe = { body.position, Vector2.right, .2f, Vector2.zero, false };
        Check(!(bool)Call(seeker, "ProbeForwardStep", forwardProbe) && !(bool)forwardProbe[4],
            "Peer-limited tiny step was classified as forward search clearance");

        blockerBody.position = body.position + Vector2.right * .29f;
        Physics2D.SyncTransforms();
        Check(!(bool)Call(movement, "ExcavationWorkPositionReachable", body.position),
            "Overlapping stationary stance was accepted");
        object[] separatingProbe = { body.position - Vector2.right * .05f, false, false };
        object[] approachingProbe = { body.position + Vector2.right * .03f, false, false };
        Check((bool)Call(movement, "ExcavationSearchStepClear", separatingProbe) &&
            !(bool)Call(movement, "ExcavationSearchStepClear", approachingProbe),
            "Search probes failed to distinguish separating movement from deeper overlap");

        // Put the blocker behind so an overlap escape cannot be mistaken for
        // ordinary forward motion or a newly initiated passing encounter.
        blockerBody.position = body.position - Vector2.right * .29f;
        Physics2D.SyncTransforms();
        Vector2 before = body.position;
        Call(movement, "StepExcavationSearchTraffic", Vector2.right, .02f, 0f, false);
        Check(body.position.x > before.x, "Waiting searcher could not execute safe separation");
        blocker.gameObject.SetActive(false);
        Physics2D.SyncTransforms();
        before = body.position;
        Call(movement, "StepExcavationSearchTraffic", Vector2.right, .02f, 0f, false);
        Check(body.position == before, "Waiting without a traffic obligation advanced the searcher");
        body.position = new Vector2(1.27f, .25f);
        Physics2D.SyncTransforms();
        object[] soilEdgeProbe = { body.position, Vector2.right, .2f, Vector2.zero, false };
        Check((bool)Call(seeker, "ProbeForwardStep", soilEdgeProbe) && !(bool)soilEdgeProbe[4] &&
            Vector2.Distance((Vector2)soilEdgeProbe[3], body.position + Vector2.right * .03f) < .001f,
            "Irregular soil-edge approach did not retain the tiny adjustment");

        Debug.Log("EXCAVATION CHECK PASS: peer-limited probe, soil-edge adjustment, separation and stationary waiting");
        UnityEngine.Object.DestroyImmediate(world.gameObject);
    }

    static void ValidateChangingFrontOccupancy()
    {
        var world = World(-8);
        FrontTerrain(world, new Vector2Int(6, 6));
        var seeker = Ant(world, new Vector2(.4f, .25f), Vector2.right);
        var seekerBody = seeker.GetComponent<Rigidbody2D>();
        seeker.TryHandleFixedStep(.02f);
        Check(!seeker.HasDiggingTarget && seekerBody.position.x > .4f, "Searcher did not start into the opening");

        var blocker = Ant(world, new Vector2(.95f, .8f), Vector2.left);
        blocker.DigMode = false;
        blocker.GetComponent<AntMovement>().speed = 0f;
        var blockerBody = blocker.GetComponent<Rigidbody2D>();
        blockerBody.position = seekerBody.position + Vector2.right * .34f;
        Physics2D.SyncTransforms();
        for (int step = 0; step < 25; step++)
        {
            seeker.TryHandleFixedStep(.02f);
            Physics2D.SyncTransforms();
            Check(Vector2.Distance(seekerBody.position, blockerBody.position) >= .319f,
                "Searcher moved through the ant that entered its opening");
        }

        blocker.gameObject.SetActive(false);
        Physics2D.SyncTransforms();
        for (int step = 0; step < 200 && !seeker.HasDiggingTarget; step++)
        {
            seeker.TryHandleFixedStep(.02f);
            Physics2D.SyncTransforms();
        }
        Check(seeker.HasDiggingTarget && seeker.IsDigging && seekerBody.position.x > 1f,
            "Searcher failed to recover and reserve a face after local occupancy changed");
        Debug.Log("EXCAVATION CHECK PASS: opening occupied after approach started; safe movement and renewed soil discovery");
        UnityEngine.Object.DestroyImmediate(world.gameObject);
    }

    static IEnumerator TrafficBenchmark(bool logStalls)
    {
        const string scenePath = "Assets/Scenes/SampleScene.unity";
        const float duration = 40f;
        var followingField = typeof(AntMovement).GetField("trafficFollowingPeer", F);
        var blockedField = typeof(AntMovement).GetField("antMovementBlocked", F);
        var blockerField = typeof(AntMovement).GetField("trafficBlocker", F);
        var searchingProperty = typeof(AntExcavation).GetProperty("SearchingExcavationFront", F);
        var recoveriesField = typeof(AntExcavation).GetField("totalRecoveries", F);
        var offsets = new[]
        {
            new Vector2(0f, .25f), new Vector2(0f, -.30f),
            new Vector2(.50f, .25f), new Vector2(.50f, -.30f),
            new Vector2(-.50f, .25f), new Vector2(-.50f, -.30f),
            new Vector2(0f, .80f), new Vector2(0f, -.85f)
        };
        foreach (int population in new[] { 1, 2, 4, 8 })
        {
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            var scene = SceneManager.GetSceneByPath(scenePath);
            var workers = UnityEngine.Object.FindObjectsByType<AntExcavation>();
            AntExcavation template = Array.Find(workers, ant =>
                ant.GetComponentInParent<WorldLayer>().LevelId == -1);
            Check(template != null, "Benchmark scene has no underground worker template");
            foreach (var worker in workers)
                if (worker != template && worker.GetComponentInParent<WorldLayer>().LevelId == -1)
                    worker.gameObject.SetActive(false);
            template.DigMode = false;
            template.gameObject.SetActive(false);
            var group = new AntExcavation[population];
            var motors = new AntMovement[population];
            var delivered = new int[population];
            var carriedAt = new float[population];
            var carrying = new bool[population];
            var previousPosition = new Vector2[population];
            var stoppedSeconds = new float[population];
            var lastDirection = new int[population];
            int passes = 0, retreats = 0, timeouts = 0, stallWarnings = 0;
            int directionChanges = 0, prolongedStalls = 0, peakDigging = 0;
            float searchingSeconds = 0f, waitingSeconds = 0f, returningSeconds = 0f, nearReturnSeconds = 0f;
            int returnWarnings = 0, frontWarnings = 0, nearReturnPasses = 0;
            var workerIds = new string[population];
            var radii = new float[population];
            float minimumFootprintGap = float.PositiveInfinity;
            Application.LogCallback countEvents = (message, stack, type) =>
            {
                if (type == LogType.Warning && message.StartsWith("[ExcavationStall]"))
                {
                    stallWarnings++;
                    if (message.Contains("Work stage: ReturningToDigSite")) returnWarnings++;
                    else frontWarnings++;
                }
                if (!message.StartsWith("[Traffic ant=")) return;
                if (message.Contains("Passing started"))
                {
                    for (int i = 0; i < population; i++)
                    {
                        if (!message.StartsWith(workerIds[i]) ||
                            group[i].WorkStage != AntExcavation.ExcavationWorkStage.ReturningToDigSite) continue;
                        Vector2 position = motors[i].GetComponent<Rigidbody2D>().position;
                        if ((bool)Call(group[i], "WithinOccupiedFrontRange", Vector2.Distance(position, group[i].RememberedExcavationPosition)))
                            nearReturnPasses++;
                        break;
                    }
                }
                if (message.Contains("Passing peer cleared")) passes++;
                if (message.Contains("Retreat peer passed")) retreats++;
                if (message.Contains("timed out")) timeouts++;
            };
            UnityEngine.Random.InitState(42017);
            for (int i = 0; i < population; i++)
            {
                group[i] = UnityEngine.Object.Instantiate(template, template.transform.parent);
                var actor = group[i];
                actor.transform.position = new Vector3(offsets[i].x, offsets[i].y, template.transform.position.z);
                motors[i] = actor.GetComponent<AntMovement>();
                Set(motors[i], "logTrafficEvents", true);
                Set(actor, "logExcavationStalls", logStalls);
                Set(motors[i], "currentDirection", Vector2.right);
                actor.DigMode = true;
                actor.gameObject.SetActive(true);
                previousPosition[i] = actor.GetComponent<Rigidbody2D>().position;
                workerIds[i] = $"[Traffic ant={motors[i].GetEntityId()}]";
                radii[i] = (float)Call(motors[i], "AntFootprintRadius");
            }
            Physics2D.SyncTransforms();
            Application.logMessageReceived += countEvents;
            float start = Time.fixedTime, previous = start;
            float following = 0f, antBlocked = 0f, totalCarrySeconds = 0f;
            int deliverySamples = 0;
            Time.timeScale = 4f;
            while (Time.fixedTime - start < duration)
            {
                yield return null;
                float tick = Time.fixedTime;
                float elapsed = tick - previous;
                if (elapsed <= 0f) continue;
                previous = tick;
                int digging = 0;
                for (int i = 0; i < population; i++)
                {
                    var worker = group[i];
                    if (worker.IsDigging) digging++;
                    Vector2 position = motors[i].GetComponent<Rigidbody2D>().position;
                    if (worker.WorkStage == AntExcavation.ExcavationWorkStage.ReturningToDigSite)
                    {
                        returningSeconds += elapsed;
                        if ((bool)Call(worker, "WithinOccupiedFrontRange", Vector2.Distance(position, worker.RememberedExcavationPosition)))
                            nearReturnSeconds += elapsed;
                    }
                    for (int peer = 0; peer < i; peer++)
                        minimumFootprintGap = Mathf.Min(minimumFootprintGap,
                            Vector2.Distance(position, previousPosition[peer]) - radii[i] - radii[peer]);
                    if ((bool)searchingProperty.GetValue(worker))
                    {
                        searchingSeconds += elapsed;
                        string status = worker.DiggingStatus;
                        if (status.Contains("waiting for working space")) waitingSeconds += elapsed;
                        int direction = status.Contains("Approaching excavation front") ? 1 :
                            status.IndexOf("searching left", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            status.IndexOf("searching right", StringComparison.OrdinalIgnoreCase) >= 0 ? 2 : 0;
                        if (direction != 0)
                        {
                            if (lastDirection[i] != 0 && lastDirection[i] != direction) directionChanges++;
                            lastDirection[i] = direction;
                        }
                        float stopped = (position - previousPosition[i]).sqrMagnitude < .000001f
                            ? stoppedSeconds[i] + elapsed : 0f;
                        if (stopped >= .5f && stoppedSeconds[i] < .5f) prolongedStalls++;
                        stoppedSeconds[i] = stopped;
                    }
                    else
                    {
                        lastDirection[i] = 0;
                        stoppedSeconds[i] = 0f;
                    }
                    previousPosition[i] = position;
                    if (followingField.GetValue(motors[i]) != null) following += elapsed;
                    if ((bool)blockedField.GetValue(motors[i]) && blockerField.GetValue(motors[i]) != null) antBlocked += elapsed;
                    if (worker.CarryingDirt && !carrying[i]) carriedAt[i] = tick;
                    if (worker.SuccessfulDirtDeposits > delivered[i])
                    {
                        if (carrying[i])
                        {
                            deliverySamples++;
                            totalCarrySeconds += tick - carriedAt[i];
                        }
                        delivered[i] = worker.SuccessfulDirtDeposits;
                    }
                    carrying[i] = worker.CarryingDirt;
                }
                peakDigging = Mathf.Max(peakDigging, digging);
            }
            Time.timeScale = 1f;
            Application.logMessageReceived -= countEvents;
            int cells = 0, deposits = 0, recoveries = 0, returns = 0;
            foreach (var worker in group)
            {
                cells += worker.SuccessfulExcavations;
                deposits += worker.SuccessfulDirtDeposits;
                returns += worker.SuccessfulDigSiteReturns;
                recoveries += (int)recoveriesField.GetValue(worker);
                Check(worker.SuccessfulExcavations - worker.SuccessfulDirtDeposits is 0 or 1, "Benchmark cargo accounting failed");
            }
            Check((logStalls && population > 1) || stallWarnings == 0, "Unexpected stall warning in the benchmark");
            float minutes = (previous - start) / 60f;
            Debug.Log($"EXCAVATION CHECK PASS: traffic benchmark ants={population} duration={previous - start:F2}s stall-diagnostics={logStalls} stall-warnings={stallWarnings} " +
                $"cells/min={cells / minutes:F1} deliveries/min={deposits / minutes:F1} " +
                $"carry-to-deposit={(deliverySamples > 0 ? (totalCarrySeconds / deliverySamples).ToString("F2") : "n/a")}s " +
                $"following-ant-seconds={following:F2} blocked-ant-seconds={antBlocked:F2} " +
                $"searching-ant-seconds={searchingSeconds:F2} waiting-ant-seconds={waitingSeconds:F2} " +
                $"forward-lateral-transitions={directionChanges} search-stalls-over-0.5s={prolongedStalls} peak-digging={peakDigging} " +
                $"pass-clearances={passes} retreat-clearances={retreats} timeouts={timeouts} route-recoveries={recoveries} " +
                $"cells={cells} deliveries={deposits} returns={returns} returning-ant-seconds={returningSeconds:F2} " +
                $"near-return-ant-seconds={nearReturnSeconds:F2} near-return-pass-starts={nearReturnPasses} " +
                $"return-warnings={returnWarnings} front-warnings={frontWarnings} " +
                $"minimum-navigation-gap={(population > 1 ? minimumFootprintGap.ToString("F4") : "n/a")}");
            var unload = SceneManager.UnloadSceneAsync(scene);
            while (unload != null && !unload.isDone) yield return null;
        }
    }

    static void SeedReturnPass(AntExcavation returning, AntMovement peer)
    {
        var motor = returning.GetComponent<AntMovement>();
        Set(returning, "modeActive", true);
        Set(motor, "trafficPassing", true);
        Set(motor, "trafficPeer", peer);
        Set(motor, "trafficStart", returning.GetComponent<Rigidbody2D>().position);
        Set(motor, "trafficReference", Vector2.right);
        Set(motor, "trafficManeuverHeading", Vector2.right);
    }

    static bool TrafficSteers(AntMovement motor) =>
        (bool)typeof(AntMovement).GetProperty("ExcavationTrafficSteering", F).GetValue(motor);

    static void ValidateReturnTrafficHandover()
    {
        int worldId = -20;
        foreach (string commitment in new[] { "yield", "clearance", "retreat", "chain", "far", "terrain" })
        {
            var world = World(worldId--);
            var terrain = FrontTerrain(world, new Vector2Int(6, 6));
            Vector2 arrival = new Vector2(1.21f, .25f);
            Vector2 remembered = commitment == "far" ? new Vector2(-1.25f, .25f) :
                commitment == "terrain" ? new Vector2(1.53f, .25f) : new Vector2(1.31f, .25f);
            if (commitment == "terrain") arrival.x = 1.24f;
            var worker = Ant(world, arrival, Vector2.right);
            var motor = worker.GetComponent<AntMovement>();
            var peer = Ant(world, new Vector2(.65f, .25f), Vector2.right).GetComponent<AntMovement>();
            Set(peer, "carriedFoodAmount", 1f);
            Set(worker, "rememberedTerrain", terrain);
            Set(worker, "rememberedWorkingPosition", remembered);
            Set(worker, "hasDigSite", true);
            Call(worker, "ChangeWorkStage", AntExcavation.ExcavationWorkStage.ReturningToDigSite, "Traffic arrival fixture");
            SeedReturnPass(worker, peer);
            bool yielding = commitment == "yield";
            bool retreat = commitment == "retreat" || commitment == "chain";
            Set(motor, "trafficYielding", yielding);
            if (retreat)
            {
                Call(motor, "BeginRetreat");
                if (commitment == "chain")
                {
                    var rootAnt = Ant(world, new Vector2(.18f, .25f), Vector2.right);
                    var root = rootAnt.GetComponent<AntMovement>();
                    SeedReturnPass(rootAnt, peer);
                    Call(root, "BeginRetreat");
                    Set(motor, "trafficPeer", root);
                    Set(motor, "retreatRoot", root);
                    Set(motor, "retreatRequester", root);
                    Set(motor, "retreatDepth", 1);
                    Set(motor, "retreatRootGeneration", typeof(AntMovement).GetField("retreatGeneration", F).GetValue(root));
                }
                Physics2D.SyncTransforms();
                Check((bool)Call(motor, "RetreatEncounterValid"), "Invalid seeded retreat fixture: " + commitment);
            }
            int generation = (int)typeof(AntMovement).GetField("retreatGeneration", F).GetValue(motor);
            Call(motor, "FixedUpdate");
            bool validArrival = commitment != "far" && commitment != "terrain";
            Check(worker.WorkStage == (validArrival ? AntExcavation.ExcavationWorkStage.SeekingSoil :
                AntExcavation.ExcavationWorkStage.ReturningToDigSite), "Incorrect arrival decision: " + commitment);
            Check(worker.SuccessfulDigSiteReturns == (validArrival ? 1 : 0), "Incorrect return count: " + commitment);
            if (validArrival)
            {
                Check(worker.GetComponent<Rigidbody2D>().position == arrival && TrafficSteers(motor) &&
                    (int)typeof(AntMovement).GetField("retreatGeneration", F).GetValue(motor) == generation &&
                    worker.RememberedExcavationPosition == remembered && worker.ImmediateNavigationObjective == Vector2.zero,
                    "Handover moved, discarded traffic, or retained a stale objective: " + commitment);
                Call(motor, "FixedUpdate");
                Check(!worker.HasDiggingTarget && worker.SuccessfulDigSiteReturns == 1,
                    "Front search reserved soil during a clearance commitment or counted the return twice: " + commitment);
            }
            UnityEngine.Object.DestroyImmediate(world.gameObject);
        }
        Debug.Log("EXCAVATION CHECK PASS: ordinary arrival preserves yielding, loaded-peer clearance, retreat and retreat chains; distant or terrain-blocked arrival rejected");
    }

    static void ValidateReturnStallDiagnostic()
    {
        var world = World(-15);
        var terrain = FrontTerrain(world, new Vector2Int(6, 6));
        var ant = Ant(world, new Vector2(1.24f, .25f), Vector2.right);
        ant.GetComponent<AntMovement>().speed = 0f;
        Set(ant, "rememberedTerrain", terrain);
        Set(ant, "rememberedWorkingPosition", new Vector2(1.53f, .25f));
        Set(ant, "hasDigSite", true);
        Set(ant, "logExcavationStalls", true);
        Call(ant, "ChangeWorkStage", AntExcavation.ExcavationWorkStage.ReturningToDigSite, "Return stall fixture");
        var reports = new List<string>();
        Application.LogCallback capture = (message, trace, type) =>
        {
            if (type == LogType.Warning && message.StartsWith("[ExcavationStall]")) reports.Add(message);
        };
        Application.logMessageReceived += capture;
        try
        {
            for (int i = 0; i < 120; i++) ant.TryHandleFixedStep(.02f);
            Check(reports.Count == 1 && reports[0].Contains("Return navigation stalled") &&
                reports[0].Contains("Terrain interaction clear: False") &&
                reports[0].Contains("Handover available: False") && ant.SuccessfulDigSiteReturns == 0,
                "Terrain-blocked return did not produce one actionable diagnostic");
            Debug.Log("EXCAVATION CHECK PASS: stalled return reports terrain clearance, handover availability and return history");
        }
        finally
        {
            Application.logMessageReceived -= capture;
            UnityEngine.Object.DestroyImmediate(world.gameObject);
        }
    }

    static void ValidateStallDiagnostics()
    {
        var world = World(-12);
        var terrain = FrontTerrain(world, new Vector2Int(6, 6));
        var position = new Vector2(1.42f, .25f); // Center is open, but the footprint crosses the 1.5 wall.
        var ant = Ant(world, position, Vector2.right);
        var body = ant.GetComponent<Rigidbody2D>();
        var motor = ant.GetComponent<AntMovement>();
        var warnings = new List<string>();
        Application.LogCallback capture = (message, trace, type) =>
        {
            if (type == LogType.Warning && message.StartsWith("[ExcavationStall]")) warnings.Add(message);
        };
        Application.logMessageReceived += capture;
        try
        {
            for (int i = 0; i < 150; i++) ant.TryHandleFixedStep(.02f);
            Check(warnings.Count == 0 && typeof(AntExcavation).GetField("stall", F).GetValue(ant) == null,
                "Disabled stall diagnostics collected history or logged");
            Vector2 disabledPosition = body.position;
            Set(ant, "logExcavationStalls", true);
            for (int i = 0; i < 750; i++) ant.TryHandleFixedStep(.02f);
            Check(body.position == disabledPosition && !ant.HasDiggingTarget,
                "Diagnostics changed invalid-stance movement or reservation decisions");
            Check(warnings.Count == 1 && warnings[0].Contains("Terrain stance rejection") &&
                warnings[0].Contains("CurrentFootprintBlocked") && warnings[0].Contains("Successful: 0") &&
                warnings[0].Contains("RECENT HISTORY"), "Invalid stance diagnosis or repeat suppression failed");

            // Inject observations to isolate reservation and rotation evidence from actual digging behavior.
            Vector2Int cell = terrain.WorldToCell(new Vector2(1.75f, .25f));
            Call(ant, "BeginStallStep", .02f);
            Call(ant, "RecordReservation", cell, false);
            Call(ant, "ObserveStallStep", false);
            Check(warnings.Count == 2 && warnings[1].Contains("Successful: 0 | Failed: 1"),
                "New evidence after cooldown did not distinguish a failed reservation attempt");
            Check(ant.TotalDetectedExcavationStalls == 1, "Same episode was counted twice");

            Call(ant, "EndStallObservation");
            Set(ant, "target", cell);
            for (int i = 0; i < 120; i++)
            {
                Call(ant, "BeginStallStep", .02f);
                if (i % 20 == 0)
                {
                    Call(ant, "RecordReservation", cell, true);
                    Call(ant, "RecordStallRelease", "Validation commitment loss");
                }
                Set(motor, "currentDirection", i % 2 == 0 ? Vector2.right : new Vector2(.98f, .2f).normalized);
                Call(ant, "ObserveStallStep", false);
            }
            Check(warnings.Count == 3 && warnings[2].Contains("Reservation instability") &&
                !warnings[2].Contains("Same cell reacquired: 0") && warnings[2].Contains("Validation commitment loss") &&
                warnings[2].Contains("Positional oscillation: False | Rotational oscillation: True"),
                "Reservation loss or rotational evidence was not distinguished");

            Call(ant, "EndStallObservation");
            Set(motor, "currentDirection", Vector2.right);
            for (int i = 0; i < 120; i++)
            {
                Call(ant, "BeginStallStep", .02f);
                Call(ant, "RecordWorkingStance", ExcavationRejectionReason.CurrentFootprintBlocked);
                body.position = position + Vector2.right * (i % 2 == 0 ? .01f : 0f);
                Call(ant, "ObserveStallStep", false);
            }
            Check(warnings.Count == 4 &&
                warnings[3].Contains("Positional oscillation: True | Rotational oscillation: False"),
                "Position oscillation was not distinguished from heading oscillation");
            Debug.Log("EXCAVATION CHECK PASS: stall opt-in, invalid stance, repeat suppression, reservation churn and separate oscillation metrics");
        }
        finally
        {
            Application.logMessageReceived -= capture;
            UnityEngine.Object.DestroyImmediate(world.gameObject);
        }
    }

    static IEnumerator Tests()
    {
        ValidateStallDiagnostics();
        ValidateReturnTrafficHandover();
        ValidateReturnStallDiagnostic();
        ValidateFiveWorkers();
        ValidateLateralFront(false, false, 2);
        ValidateLateralFront(false, true, 4);
        ValidateLateralFront(true, false, 2);
        ValidateIncrementalFrontSearch();
        ValidateChangingFrontOccupancy();
        ValidateFrontSearchClearance();
        var data=new SoilTerrainData(10,10);data.CreateEntranceChamber(5,5,2,2);int completed=0;data.CellChanged+=(x,y)=>completed++;
        Check(!data.AddExcavationWork(0,0,1)&&!data.AddExcavationWork(4,4,1)&&!data.AddExcavationWork(-1,4,1),"Invalid/protected/unexposed work accepted");
        Check(data.AddExcavationWork(6,5,.4f)&&data.AddExcavationWork(6,5,.4f),"Shared work rejected");data.TryGetCell(6,5,out var cell);Check(Mathf.Abs(cell.ExcavationProgress-.8f)<.001f&&completed==0,"Progress did not accumulate");
        Check(data.AddExcavationWork(6,5,.4f)&&!data.AddExcavationWork(6,5,1)&&completed==1&&data.IsExcavated(6,5),"Duplicate completion");
        Debug.Log("EXCAVATION CHECK PASS: shared cell progress, clamping, one completion, protected/bounds/exposure safeguards");
        var world=World(-1);var obj=Child(world,"DigTest terrain",Vector2.zero);obj.SetActive(false);var terrain=obj.AddComponent<UndergroundTerrain>();Set(terrain,"cellSize",.5f);Set(terrain,"initialChamberSize",new Vector2Int(6,6));Set(terrain,"width",20);Set(terrain,"height",20);Set(terrain,"gridOrigin",new Vector2(-5,-5));obj.SetActive(true);terrain.Initialize();
        var routeGrid=Child(world,"Route grid",new Vector2(-5,-5)).AddComponent<PheromoneGrid>();
        Vector2 routeProbe=new Vector2(.25f,.25f);routeGrid.AddExcavationRoute(routeProbe,Vector2.right,terrain);routeGrid.AddExcavationRoute(routeProbe,Vector2.right,terrain);
        Check(Mathf.Abs(routeGrid.GetExcavationRoute(routeProbe,out var flow)-.3f)<.001f&&Vector2.Dot(flow,Vector2.right)>.99f&&routeGrid.GetFoodTrailStrength(routeProbe)==0f,"Route reinforcement/direction/channel independence failed");
        int activeRoutes=routeGrid.ActiveExcavationRouteCells;routeGrid.AddExcavationRoute(new Vector2(3,.25f),Vector2.right,terrain);Check(routeGrid.ActiveExcavationRouteCells==activeRoutes,"Route deposited in solid soil");
        routeGrid.AddExcavationRoute(new Vector2(1.4f,.25f),Vector2.right,terrain);Check(routeGrid.GetExcavationRoute(new Vector2(1.6f,.25f),out flow)==0f,"Coarse pheromone cell exposed signal inside solid soil");
        var otherWorld=World(0);var surfaceRouteGrid=Child(otherWorld,"Surface route grid",new Vector2(-5,-5)).AddComponent<PheromoneGrid>();surfaceRouteGrid.AddExcavationRoute(routeProbe,Vector2.right,terrain);Check(surfaceRouteGrid.ActiveExcavationRouteCells==0,"Underground route leaked across worlds");UnityEngine.Object.DestroyImmediate(otherWorld.gameObject);
        routeGrid.AddFoodTrailPheromone(routeProbe,.25f);Call(routeGrid,"EvaporateExcavationRoutes",10f);Check(Mathf.Abs(routeGrid.GetExcavationRoute(routeProbe,out flow)-.275f)<.001f&&Mathf.Abs(routeGrid.GetFoodTrailStrength(routeProbe)-.25f)<.001f,"Route decay changed food channel or elapsed-time scale");
        routeGrid.excavationRouteDepositStrength=10f;routeGrid.AddExcavationRoute(routeProbe,Vector2.right,terrain);Check(routeGrid.GetExcavationRoute(routeProbe,out flow)==1f,"Route strength not bounded");Call(routeGrid,"EvaporateExcavationRoutes",1000f);Check(routeGrid.ActiveExcavationRouteCells==0&&routeGrid.GetExcavationRoute(routeProbe,out flow)==0f,"Old route did not disappear");routeGrid.excavationRouteDepositStrength=.15f;
        Debug.Log("EXCAVATION CHECK PASS: independent directional route channel, bounded reinforcement, open-soil/world isolation and frame-rate-independent evaporation");
        var cueAnt=Ant(world,new Vector2(0,.25f),Vector2.right);Set(cueAnt,"terrain",terrain);Set(cueAnt,"rememberedTerrain",terrain);Set(cueAnt,"modeActive",true);Set(cueAnt,"hasDigSite",true);
        var privateSite=new Vector2(1,.25f);Set(cueAnt,"rememberedWorkingPosition",privateSite);Set(cueAnt,"cycleGoal",privateSite);Set(cueAnt,"workStage",AntExcavation.ExcavationWorkStage.ReturningToDigSite);Call(cueAnt,"BeginRouteReturn");
        routeGrid.AddExcavationRoute(routeProbe,Vector2.left,terrain);
        Vector2 cue=(Vector2)Call(cueAnt,"ReturnGuidance",.2f);Check(!cueAnt.PheromoneGuidanceActive&&Vector2.Dot(cue,Vector2.right)>.99f,"Opposing shared route overrode personal destination");
        routeGrid.AddExcavationRoute(routeProbe,Vector2.right,terrain);routeGrid.AddExcavationRoute(routeProbe,Vector2.right,terrain);
        cue=(Vector2)Call(cueAnt,"ReturnGuidance",.2f);Check(cueAnt.PheromoneGuidanceActive&&Vector2.Dot(cue,Vector2.right)>.99f,"Compatible directional route not used");
        Set(cueAnt,"excavationRouteFollowingInfluence",0f);Call(cueAnt,"ReturnGuidance",.01f);Check(!cueAnt.PheromoneGuidanceActive,"Cached pheromone steering ignored zero influence");Set(cueAnt,"excavationRouteFollowingInfluence",.65f);
        Call(routeGrid,"EvaporateExcavationRoutes",1000f);cue=(Vector2)Call(cueAnt,"ReturnGuidance",.2f);Check(!cueAnt.PheromoneGuidanceActive&&Vector2.Dot(cue,Vector2.right)>.99f&&cueAnt.RememberedExcavationPosition==privateSite,"Faded route failed memory fallback");
        Call(cueAnt,"BeginCycleRecovery","Validation: unproductive guidance");
        Check(!cueAnt.PheromoneGuidanceActive&&(float)typeof(AntExcavation).GetField("routeSuppressedUntil",F).GetValue(cueAnt)>Time.time,"Unproductive route guidance not suppressed");
        Set(cueAnt,"recoveryAttempts",0);
        for(int i=0;i<4;i++)Call(cueAnt,"NotifyCycleBorderFailure","Route validation blockage");
        Check(cueAnt.FailedReturnAttempts==1&&cueAnt.RememberedExcavationPosition==privateSite,"Failed return cleared destination or counters");UnityEngine.Object.DestroyImmediate(cueAnt.gameObject);
        Debug.Log("EXCAVATION CHECK PASS: personal direction filters shared routes, compatible guidance, fade fallback, loop suppression and failed-return memory preservation");
        var geometry=Ant(world,Vector2.zero,Vector2.right);var geometryActor=geometry.GetComponent<AntMovement>();var geometryCircle=geometry.GetComponent<CircleCollider2D>();
        geometryCircle.radius=.5f;geometryCircle.offset=new Vector2(.1f,-.2f);geometry.transform.localScale=new Vector3(-.2f,.4f,1);
        float expected=.2f+new Vector2(-.02f,-.08f).magnitude+.005f;
        Check(Mathf.Abs((float)Call(geometryActor,"AntExcavationFootprintRadius")-expected)<.0001f,"Nonuniform scale/offset footprint incorrect");
        Set(geometry,"excavationSafetyMargin",-.2f);Check((float)Call(geometryActor,"AntExcavationFootprintRadius")>=expected-.0051f,"Negative margin shrank physical bound");
        geometryCircle.enabled=false;Check(Mathf.Abs((float)Call(geometryActor,"AntExcavationFootprintRadius")-(float)Call(geometryActor,"AntFootprintRadius"))<.0001f,"Disabled collider fallback incorrect");
        geometryCircle.enabled=true;geometryCircle.offset=Vector2.zero;geometryCircle.radius=.5f;geometry.transform.localScale=Vector3.one*.2f;Set(geometry,"excavationSafetyMargin",.005f);
        Check(Mathf.Abs((float)Call(geometryActor,"AntExcavationFootprintRadius")-.105f)<.0001f&&Mathf.Abs((float)Call(geometryActor,"AntFootprintRadius")-.15f)<.0001f,"Excavation/navigation radii not separated");
        Check(geometryCircle.radius==.5f&&geometry.transform.localScale==Vector3.one*.2f,"Geometry was modified by radius calculation");
        UnityEngine.Object.DestroyImmediate(geometry.gameObject);
        Debug.Log("EXCAVATION CHECK PASS: collider scale/offset, nonnegative margin, conservative fallback, .105 excavation versus unchanged .150 navigation");
        var dig=Ant(world,new Vector2(1.31f,.25f),Vector2.right);var body=dig.GetComponent<Rigidbody2D>();Vector2 before=body.position;int revision=terrain.CollisionRevision;
        Check(dig.TryHandleFixedStep(.02f)&&dig.IsDigging&&dig.TargetCell==new Vector2Int(13,10),"Adjacent ant did not start digging");
        dig.TryHandleFixedStep(.5f);terrain.Data.TryGetCell(13,10,out cell);Check(Mathf.Abs(cell.ExcavationProgress-(.52f/3f))<.001f&&terrain.CollisionRevision==revision,"Work not gradual or regenerated geometry early");
        Check(terrain.Tilemap.GetColor(new Vector3Int(13,10,0))!=Color.white,"No progress tint");
        for(int i=0;i<5&&dig.IsDigging;i++)Call(dig.GetComponent<AntMovement>(),"FixedUpdate");
        Check(body.position==before,"Normal movement interrupted stationary work");
        for(int i=0;i<100&&dig.IsDigging;i++)dig.TryHandleFixedStep(.1f);
        Physics2D.SyncTransforms();Check(!dig.IsDigging&&terrain.IsExcavated(new Vector2Int(13,10))&&terrain.CollisionRevision==revision+1,"Completion failed");
        Check(terrain.Tilemap.GetTile(new Vector3Int(13,10,0))==null,"Tile remained");
        Check(dig.CarryingDirt&&dig.SuccessfulExcavations==1&&dig.RememberedExcavationPosition==before,"Own completion did not create one load / latest work memory");
        var independent=Ant(world,Vector2.zero,Vector2.up);Check((PheromoneGrid)Call(independent,"RouteGrid")==routeGrid&&independent.RememberedExcavationPosition!=dig.RememberedExcavationPosition,"Shared grid copied another ant excavation memory");UnityEngine.Object.DestroyImmediate(independent.gameObject);
        var actor=dig.GetComponent<AntMovement>();var stateField=typeof(AntMovement).GetField("currentState",F);stateField.SetValue(actor,Enum.Parse(stateField.FieldType,"FollowingScent"));
        Call(actor,"CommitAntAwareMovement",Vector2.right,.5f);Check(body.position.x>1.7f,"New cell not traversable");
        Debug.Log("EXCAVATION CHECK PASS: real underground ant pauses navigation, works gradually, tints tile, completes once, opens traversable physics");
        UnityEngine.Object.DestroyImmediate(dig.gameObject);
        // Two ants within sensing range approach the same work area from nearby open ground.
        var shared=new Vector2Int(13,10); // Already open; select its solid northern neighbor.
        var target=new Vector2Int(13,11);terrain.TryExcavate(new Vector2Int(14,11));Physics2D.SyncTransforms();
        var a=Ant(world,new Vector2(1.75f,.31f),Vector2.up);var b=Ant(world,new Vector2(1.1f,.25f),Vector2.left);
        Check(a.TryHandleFixedStep(.02f)&&a.IsDigging&&a.TargetCell==target,"First collaborative digger failed");
        Check(b.TryHandleFixedStep(.02f)&&(!b.HasDiggingTarget||b.TargetCell!=target),"Second ant claimed reserved cell");
        Check(terrain.Data.ReservationOwner(target.x,target.y)==a,"Reservation ownership missing");
        Check(a.ExcavationEffortId.HasValue && a.ExcavationEffortId == b.ExcavationEffortId &&
            a.ExcavationEffortDirection.Equals(b.ExcavationEffortDirection) && a.ExcavationEffortParticipants == 2,
            "Nearby worker did not join the exact shared direction");
        Check(!b.HasDiggingTarget, "Second worker reserved soil before reaching it");
        var aActor = a.GetComponent<AntMovement>();
        Check(!(bool)Call(aActor, "ExcavationStanceReachable", (Vector2)b.GetComponent<Rigidbody2D>().position) &&
            (ExcavationRejectionReason)typeof(AntMovement).GetProperty("ExcavationStanceRejection", F).GetValue(aActor)
                == ExcavationRejectionReason.OtherAntBlocking, "Occupied stance was classified as terrain blockage");
        var distant = Ant(world, new Vector2(-1.31f,.25f), Vector2.up);
        Set(distant, "alwaysJoinExistingEffort", false);
        Check(distant.TryHandleFixedStep(.02f) && distant.HasDiggingTarget &&
            distant.ExcavationEffortId.HasValue && distant.ExcavationEffortId != a.ExcavationEffortId &&
            Vector2.Dot(distant.ExcavationEffortDirection, Vector2.left) > .99f,
            "Out-of-range worker did not create an independent effort from its face");
        // Project both efforts into the same open grid cell to exercise overlap and cleanup.
        var markerCells = (IDictionary)typeof(UndergroundTerrain).GetField("excavationMarkers", F).GetValue(terrain);
        var distantEffort = typeof(AntExcavation).GetField("effort", F).GetValue(distant);
        Call(terrain, "MarkExcavation", distantEffort, a.ExcavationEffortOrigin);
        var overlappingCell = terrain.WorldToCell(a.ExcavationEffortOrigin);
        Check(((IList)markerCells[overlappingCell]).Count == 2, "Overlapping trail overwrote an effort");
        var bEffort = b.ExcavationEffortId;
        Call(b, "SenseExcavationEffort");
        Check(b.ExcavationEffortId == bEffort && b.ExcavationEffortDirection.Equals(a.ExcavationEffortDirection),
            "Participating worker switched effort after sensing an overlap");
        var observer = Ant(world, Vector2.zero, Vector2.up);
        observer.DigMode = false;
        Check(!observer.TryHandleFixedStep(.02f) && !observer.ExcavationEffortId.HasValue, "Trail activated Dig Mode");
        UnityEngine.Object.DestroyImmediate(observer.gameObject);
        distant.DigMode = false;
        Check(((IList)markerCells[overlappingCell]).Count == 1 && a.ExcavationEffortParticipants == 2,
            "Ending one overlapping effort affected the other");
        UnityEngine.Object.DestroyImmediate(distant.gameObject);
        Debug.Log("EXCAVATION CHECK PASS: local join, identical direction, no distant claim by second worker, independent distant effort, overlap and inactive trail cleanup");
        a.TryHandleFixedStep(.5f);terrain.Data.TryGetCell(target.x,target.y,out cell);
        Check(Mathf.Abs(cell.ExcavationProgress-(.52f/3f))<.001f,"Three-second work duration incorrect");
        a.DigMode=false;Check(terrain.Data.ReservationOwner(target.x,target.y)==null,"Mode cancellation leaked reservation");
        b.DigMode=false;Check(terrain.Data.TryReserve(target.x,target.y,b),"Released cell unavailable");
        b.enabled=false;Check(terrain.Data.ReservationOwner(target.x,target.y)==null,"Disabled owner leaked reservation");
        b.enabled=true;Check(terrain.Data.TryReserve(target.x,target.y,a),"Reservation not reusable");
        terrain.TryExcavate(target);Check(terrain.Data.ReservationOwner(target.x,target.y)==null&&!a.CarryingDirt&&!b.CarryingDirt,"Manual removal retained claim or awarded load");
        Debug.Log("EXCAVATION CHECK PASS: exclusive reservations, cancellation/disabled-owner release, partial progress and manual completion cleanup");
        UnityEngine.Object.DestroyImmediate(a.gameObject);UnityEngine.Object.DestroyImmediate(b.gameObject);
        terrain.TryExcavate(new Vector2Int(14,12));Physics2D.SyncTransforms();
        var finisher=Ant(world,new Vector2(1.75f,.81f),Vector2.up);var helper=Ant(world,new Vector2(2.19f,1.25f),Vector2.left);
        Check(finisher.TryHandleFixedStep(.02f)&&helper.TryHandleFixedStep(.02f)&&(!helper.HasDiggingTarget||finisher.TargetCell!=helper.TargetCell),"Workers claimed same target");
        var completedCell=finisher.TargetCell;Set(finisher,"excavationDuration",.05f);finisher.TryHandleFixedStep(.1f);
        Check(finisher.CarryingDirt&&finisher.SuccessfulExcavations==1&&!helper.CarryingDirt&&terrain.Data.ReservationOwner(completedCell.x,completedCell.y)==null,"Completion ownership/load cleanup failed");
        UnityEngine.Object.DestroyImmediate(finisher.gameObject);UnityEngine.Object.DestroyImmediate(helper.gameObject);
        Debug.Log("EXCAVATION CHECK PASS: exclusively owned completion awards exactly one dirt load and releases reservation");
        var directional=Ant(world,new Vector2(-1.31f,.25f),Vector2.left);
        Check(directional.TryHandleFixedStep(.02f)&&directional.HasDiggingTarget,"Directional effort did not select forward target");
        var original=directional.ExcavationEffortOrigin;
        var preferred=directional.ExcavationEffortDirection;
        Check(Vector2.Dot(preferred, Vector2.left) > .99f, "Initial effort did not use the committed face");
        Check(directional.ExcavationEffortOrigin == original, "Initial commitment changed stance");
        directional.DigMode = false;
        Check(!directional.ExcavationEffortId.HasValue, "Mode disable retained effort");
        UnityEngine.Object.DestroyImmediate(directional.gameObject);
        var parked=Ant(world,new Vector2(-1.31f,.25f),Vector2.left);parked.DigMode=false;
        for(int i=0;i<50;i++)Check(!parked.TryHandleFixedStep(.1f)&&!parked.IsDigging,"Disabled mode started action");
        parked.DigMode=true;Check(parked.TryHandleFixedStep(.02f)&&parked.IsDigging,"Enabling mode did not start");parked.TryHandleFixedStep(.2f);
        Check(parked.IsDigging&&parked.HasDiggingTarget,"Ordinary digging/facing incorrectly timed out");
        parked.DigMode=false;Check(!parked.IsDigging&&parked.TargetTerrain==null&&!parked.TryHandleFixedStep(.1f),"Disabling mode retained target/action");
        parked.DigMode=true;Set(parked.GetComponent<AntMovement>(),"carriedFoodAmount",1f);Check(!parked.TryHandleFixedStep(.1f),"Loaded ant dug");
        var surface=World(0);var top=Ant(surface,new Vector2(-1.31f,.25f),Vector2.left);Check(!top.TryHandleFixedStep(.1f)&&!top.IsDigging,"Surface ant entered Dig Mode");
        foreach (string trigger in new[] { "CheckHomeArrival", "AbandonSearch", "maximum exploration distance" })
        {
            var motor = top.GetComponent<AntMovement>();
            if (trigger == "CheckHomeArrival") Call(motor, trigger, Vector2.zero);
            else if (trigger == "AbandonSearch") Call(motor, trigger);
            else
            {
                var testGrid = Child(surface, "Diagnostic grid", new Vector2(-10,-10)).AddComponent<PheromoneGrid>();
                Set(motor, "pheromoneGrid", testGrid);
                Call(motor, "IsExplorationStepAllowed", Vector2.zero, new Vector2(50,50));
            }
            Check(top.ExcavationDiagnosticStatus.Contains("Last navigation trigger: ") &&
                top.ExcavationDiagnosticStatus.Contains(trigger), "Navigation-trigger diagnostic missing: " + trigger);
        }
        Debug.Log("EXCAVATION CHECK PASS: home and exploration triggers retained in Inspector diagnostics");
        var far = Ant(world, Vector2.zero, Vector2.right);
        var farBody = far.GetComponent<Rigidbody2D>();
        Check(far.TryHandleFixedStep(.02f) && !far.HasDiggingTarget && farBody.position.x > 0f,
            "Worker did not approach through open space before reserving");
        for (int i = 0; i < 200 && !far.HasDiggingTarget; i++)
        {
            far.TryHandleFixedStep(.02f);
            Physics2D.SyncTransforms();
        }
        Check(far.HasDiggingTarget && far.IsDigging && farBody.position.x > 1f,
            "Worker did not discover soil when it reached the front");
        var farCell = far.TargetCell;
        far.DigMode = false;
        Check(terrain.Data.ReservationOwner(farCell.x, farCell.y) == null, "Mode disable leaked the immediate reservation");
        var corner = Ant(world, new Vector2(-1.4f, -1.4f), Vector2.left);
        Check(corner.TryHandleFixedStep(.1f) && !corner.HasDiggingTarget, "Blocked footprint allowed excavation");
        Debug.Log("EXCAVATION CHECK PASS: open-space approach reserves only on arrival, mode cancellation and blocked footprint");
        UnityEngine.Object.DestroyImmediate(world.gameObject);UnityEngine.Object.DestroyImmediate(surface.gameObject);yield return null;
        var loading=EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/SampleScene.unity",new LoadSceneParameters(LoadSceneMode.Additive));while(!loading.isDone)yield return null;yield return null;
        AntExcavation authored=null;
        var undergroundWorkers = UnityEngine.Object.FindObjectsByType<AntExcavation>();
        foreach (var candidate in undergroundWorkers)
            if (candidate.GetComponentInParent<WorldLayer>().LevelId == -1)
            { authored = candidate; break; }
        Check(authored!=null,"Saved ant missing excavation component");authored.DigMode=false;
        // This fixture measures a lone worker even when the scene has test ants.
        foreach (var queen in authored.GetComponentInParent<WorldLayer>().GetComponentsInChildren<QueenAnt>())
            queen.gameObject.SetActive(false);
        foreach (var candidate in undergroundWorkers)
            if (candidate != authored)
                candidate.gameObject.SetActive(false);
        // Stop a pending Explore departure before placing the excavation probe.
        var probeMovement = authored.GetComponent<AntMovement>();
        probeMovement.enabled = false;
        probeMovement.enabled = true;
        var modeField=typeof(AntExcavation).GetField("digMode",F);Check(modeField!=null&&Attribute.IsDefined(modeField,typeof(SerializeField)),"digMode not exposed to Inspector");
        var fine=authored.GetComponentInParent<WorldLayer>().GetComponentInChildren<UndergroundTerrain>();
        Check(fine.Data.Width==384&&fine.Data.Height==384&&Mathf.Abs(fine.CellSize-.125f)<.0001f,"Fine resolution not configured");
        int openCount=0;for(int y=0;y<384;y++)for(int x=0;x<384;x++)if(fine.Data.IsExcavated(x,y))openCount++;
        Check(openCount==576&&fine.WorldToCell(new Vector2(-24,-24))==Vector2Int.zero&&fine.WorldToCell(new Vector2(23.999f,23.999f))==new Vector2Int(383,383),"World extent, origin or chamber changed");
        Check(fine.IsExcavated(fine.WorldToCell(new Vector2(-1.499f,-1.499f)))&&fine.IsExcavated(fine.WorldToCell(new Vector2(1.499f,1.499f)))&&fine.IsSolid(fine.WorldToCell(new Vector2(1.501f,.125f))),"Chamber physical bounds changed");
        Check(Mathf.Abs(fine.Tilemap.GetSprite(Vector3Int.zero).bounds.size.x-.125f)<.0001f,"Generated sprite scaled twice");
        var roundTrip=new Vector2Int(111,97);Check(fine.WorldToCell(fine.CellToWorldCenter(roundTrip))==roundTrip,"Fine coordinate round trip failed");
        var filter=new ContactFilter2D();filter.SetLayerMask(1<<6);filter.useTriggers=false;var hits=new Collider2D[8];
        // A .125-unit cell cannot admit the unchanged .30-unit ant footprint.
        var tunnel=fine.WorldToCell(new Vector2(1.5f,1.0625f));
        for(int x=tunnel.x;x<tunnel.x+10;x++)fine.TryExcavate(new Vector2Int(x,tunnel.y));Physics2D.SyncTransforms();
        var physics=fine.Layer.Physics;var probe=new Vector2Int(tunnel.x+5,tunnel.y);
        Check(physics.OverlapCircle(fine.CellToWorldCenter(probe),.15f,filter,hits)>0,"Single-cell passage incorrectly fits unchanged ant");
        for(int y=tunnel.y;y<tunnel.y+4;y++)for(int x=tunnel.x;x<tunnel.x+10;x++)fine.TryExcavate(new Vector2Int(x,y));Physics2D.SyncTransforms();
        Vector2 corridor=(Vector2)fine.CellToWorldCenter(probe)+Vector2.up*(fine.CellSize*1.5f);
        Check(physics.OverlapCircle(corridor,.15f,filter,hits)==0,"Four-cell passage not physically open");
        Check(physics.OverlapCircle(new Vector2(3.5f,2),.1f,filter,hits)>0,"Remaining soil failed to block");
        Debug.Log("EXCAVATION CHECK PASS: 384-square fine grid, unchanged 48-unit bounds/origin and 3-unit chamber, sprite scale, coordinates and unchanged footprint passage safety");
        var actualAnt=authored.GetComponent<AntMovement>();var actualBody=actualAnt.GetComponent<Rigidbody2D>();actualBody.position=new Vector2(1.31f,.25f);Set(actualAnt,"currentDirection",Vector2.right);Set(authored,"excavationDuration",1f);Physics2D.SyncTransforms();
        var physical=actualAnt.GetComponent<CircleCollider2D>();float physicalLocal=physical.radius;Vector3 originalScale=actualAnt.transform.localScale;
        Check(Mathf.Abs((float)Call(actualAnt,"AntExcavationFootprintRadius")-.105f)<.0001f&&Mathf.Abs((float)Call(actualAnt,"AntFootprintRadius")-.15f)<.0001f,"Saved ant radius separation incorrect");
        actualBody.position=new Vector2(1.38f,.0625f);Physics2D.SyncTransforms();
        Check(fine.Layer.Physics.OverlapCircle(actualBody.position,.15f,filter,hits)>0&&fine.Layer.Physics.OverlapCircle(actualBody.position,.105f,filter,hits)==0,"Conservative overlap experiment fixture invalid");
        Set(authored,"terrain",fine);
        object[] faceArgs={fine.WorldToCell(new Vector2(1.5625f,.0625f)),fine.WorldToCell(new Vector2(1.4375f,.0625f)),actualBody.position,null};
        Check((bool)Call(authored,"TryExposedFace",faceArgs),"Physically clear fine-boundary face still rejected");
        Check(!(bool)Call(actualAnt,"ExcavationStanceReachable",new Vector2(2,.0625f)),"Excavation sweep crossed intervening soil");
        actualBody.position=new Vector2(1.45f,.0625f);Physics2D.SyncTransforms();Check(!(bool)Call(actualAnt,"ExcavationStanceReachable",new Vector2(1.3f,.0625f)),"Actual physical overlap was accepted");
        Check(physical.radius==physicalLocal&&actualAnt.transform.localScale==originalScale,"Saved ant collider/size changed");
        var stanceBlock=Child(fine.Layer,"Tiny stance obstruction",new Vector2(1.367f,.0625f));stanceBlock.layer=6;stanceBlock.AddComponent<BoxCollider2D>().size=Vector2.one*.004f;
        actualBody.position=new Vector2(1.24f,.23f);Physics2D.SyncTransforms();
        Check(!(bool)Call(actualAnt,"ExcavationStanceReachable",new Vector2(1.367f,.0625f)),"Midpoint obstruction fixture invalid");
        Check((ExcavationRejectionReason)typeof(AntMovement).GetProperty("ExcavationStanceRejection",F).GetValue(actualAnt)==ExcavationRejectionReason.WorkingPositionBlocked,"Endpoint overlap not distinguished from approach");
        Check(!(bool)Call(actualAnt,"ExcavationInteractionClear",new Vector2(1.9f,.0625f),new Vector2(1.5f,.0625f)),"Interaction through soil accepted");
        UnityEngine.Object.DestroyImmediate(stanceBlock);Physics2D.SyncTransforms();
        // A clear stance on the other side of an obstacle still has a blocked straight approach.
        var approachBlock=Child(fine.Layer,"Approach obstruction",new Vector2(1.14f,.0625f));approachBlock.layer=6;approachBlock.AddComponent<BoxCollider2D>().size=new Vector2(.02f,.4f);
        actualBody.position=new Vector2(.93f,.0625f);Physics2D.SyncTransforms();
        Check(!(bool)Call(actualAnt,"ExcavationStanceReachable",new Vector2(1.367f,.0625f))&&(ExcavationRejectionReason)typeof(AntMovement).GetProperty("ExcavationStanceRejection",F).GetValue(actualAnt)==ExcavationRejectionReason.ApproachSweepBlocked,"Clear endpoint / blocked approach not distinguished");
        UnityEngine.Object.DestroyImmediate(approachBlock);Physics2D.SyncTransforms();
        actualBody.position=new Vector2(1.31f,.25f);Physics2D.SyncTransforms();
        Debug.Log("EXCAVATION CHECK PASS: saved .105 radius accepts physically clear .150-overlap case while rejecting actual soil overlap and wall-crossing sweeps");
        float savedSpeed = actualAnt.speed;
        var blinkManager=UnityEngine.Object.FindAnyObjectByType<WorldLayerManager>();var surfaceWorld=blinkManager.Layers[0];
        var concurrentObject=Child(surfaceWorld,"Blink background simulation probe",new Vector2(50,50));concurrentObject.layer=3;concurrentObject.AddComponent<CircleCollider2D>().radius=.1f;
        blinkConcurrentActor=concurrentObject.AddComponent<AntMovement>();var concurrentState=typeof(AntMovement).GetField("currentState",F);concurrentState.SetValue(blinkConcurrentActor,Enum.Parse(concurrentState.FieldType,"ReturningToNest"));
        watchedBlinkAnt=authored;authored.EntranceBlinkChanged+=ObserveBlink;var hiddenChild=new GameObject("Originally hidden visual");hiddenChild.transform.SetParent(actualAnt.transform,false);hiddenChild.AddComponent<SpriteRenderer>().enabled=false;
        Set(authored, "logExcavationStalls", true);
        authored.DigMode=true;float deadline=Time.realtimeSinceStartup+5;while(!authored.IsDigging&&Time.realtimeSinceStartup<deadline)yield return null;Check(authored.IsDigging,"Saved ant did not start in real FixedUpdate");
        Vector2 position=actualBody.position;var soil=authored.TargetTerrain;var chosen=authored.TargetCell;deadline=Time.realtimeSinceStartup+5;
        while(soil.IsSolid(chosen)&&Time.realtimeSinceStartup<deadline){Check(Vector2.Distance(actualBody.position,position)<.001f,"Real FixedUpdate moved working ant");yield return null;}
        Check(soil.IsExcavated(chosen)&&authored.DigMode,"Completion disabled Dig Mode");
        var transportStick=Child(fine.Layer,"Dirt transport test stick",new Vector2(.95f,.15f));transportStick.layer=6;transportStick.AddComponent<BoxCollider2D>().size=new Vector2(.12f,1.2f);Physics2D.SyncTransforms();
        deadline=Time.realtimeSinceStartup+20;while((!authored.IsDigging||authored.TargetCell==chosen)&&Time.realtimeSinceStartup<deadline)yield return null;
        Check(authored.IsDigging&&authored.TargetCell!=chosen&&authored.DigMode,"Dig Mode did not continue after dirt delivery/return: "+authored.DirtCycleStatus);
        Check(authored.SuccessfulExcavations==1&&authored.SuccessfulDirtDeposits==1&&authored.SuccessfulDigSiteReturns==1&&!authored.CarryingDirt,"First haul/deposit/return counters incorrect");
        Check(Vector2.Distance(authored.RememberedExcavationPosition,position)<.001f,"Remembered dig site reverted to spawn");
        var haulEffort = authored.ExcavationEffortId;
        var haulDirection = authored.ExcavationEffortDirection;
        int firstDeposit=authored.SuccessfulDirtDeposits;Vector2 lastPhysical=actualBody.position;float lastPhysicalTime=Time.time;
        deadline=Time.realtimeSinceStartup+25;
        while(authored.SuccessfulDigSiteReturns<2&&Time.realtimeSinceStartup<deadline)
        {
            Check(authored.SuccessfulExcavations-authored.SuccessfulDirtDeposits>=0&&authored.SuccessfulExcavations-authored.SuccessfulDirtDeposits<=1,"Duplicate loads or repeated deposits");
            Check(Vector2.Distance(lastPhysical,actualBody.position)<=actualAnt.speed*Mathf.Max(0f,Time.time-lastPhysicalTime)+.1f,"Dirt cycle teleported");
            Check(fine.Layer.Physics.OverlapCircle(actualBody.position,.099f,filter,hits)==0,"Dirt cycle clipped physical collider through soil");
            lastPhysical=actualBody.position;lastPhysicalTime=Time.time;yield return null;
        }
        Check(authored.SuccessfulDigSiteReturns>=2&&authored.SuccessfulDirtDeposits==firstDeposit+1&&authored.SuccessfulExcavations==2,"Second complete cycle failed: "+authored.DirtCycleStatus);
        Debug.Log("EXCAVATION CHECK PASS: two real obstacle-detour excavation/load/entrance deposit/latest-area return cycles, no teleport/soil clipping/duplicate loads or deposits");
        deadline=Time.realtimeSinceStartup+5;while(!authored.IsDigging&&Time.realtimeSinceStartup<deadline)yield return null;
        Check(blinkFailure==null&&observedBlinks==2&&authored.CompletedEntranceBlinks==2&&authored.SuccessfulDirtDeposits==2,"Blink verification failed: "+blinkFailure);
        Check(!hiddenChild.GetComponent<SpriteRenderer>().enabled,"Blink enabled an originally hidden renderer");
        var authoredGrid=(PheromoneGrid)Call(authored,"RouteGrid");Check(authoredGrid!=null&&authoredGrid.ActiveExcavationRouteCells>0,"Real hauling did not deposit excavation route");
        Check(authored.ExcavationMemoryRevision==authored.SuccessfulExcavations,"Blink or navigation unexpectedly changed remembered site");
        Debug.Log("EXCAVATION CHECK PASS: two timed invisible entrance blinks, exact deposits, restored renderers/heading, background-world simulation, view switching and real route-guided returns");
        UnityEngine.Object.DestroyImmediate(concurrentObject);blinkConcurrentActor=null;
        int noPheromoneReturns=authored.SuccessfulDigSiteReturns+10;bool pheromoneRestored=false;Set(authored,"excavationRouteFollowingInfluence",0f);
        int requiredReturns=authored.SuccessfulDigSiteReturns+20;float oldTimeScale=Time.timeScale;Time.timeScale=4f;
        int previousExcavations=authored.SuccessfulExcavations;Vector2 previousSite=authored.RememberedExcavationPosition;
        lastPhysical=actualBody.position;lastPhysicalTime=Time.time;deadline=Time.realtimeSinceStartup+100f;
        while(authored.SuccessfulDigSiteReturns<requiredReturns&&Time.realtimeSinceStartup<deadline)
        {
            if(!pheromoneRestored&&authored.SuccessfulDigSiteReturns>=noPheromoneReturns){Set(authored,"excavationRouteFollowingInfluence",.65f);pheromoneRestored=true;Debug.Log("EXCAVATION CHECK PASS: ten consecutive real return journeys use personal route memory with pheromone influence zero");}
            Check(authored.SuccessfulExcavations-authored.SuccessfulDirtDeposits>=0&&authored.SuccessfulExcavations-authored.SuccessfulDirtDeposits<=1,"Repeated journeys duplicated loads/deposits");
            Check(authored.ExcavationMemoryRevision==authored.SuccessfulExcavations,"Repeated return changed memory outside successful excavation");
            Check(haulEffort.HasValue && authored.ExcavationEffortId == haulEffort &&
                authored.ExcavationEffortDirection.Equals(haulDirection), "Hauling or returning changed excavation intention");
            if(authored.SuccessfulExcavations==previousExcavations)Check(authored.RememberedExcavationPosition==previousSite,"Return/recovery unexpectedly overwrote excavation destination");
            Check(Vector2.Distance(lastPhysical,actualBody.position)<=actualAnt.speed*Mathf.Max(0f,Time.time-lastPhysicalTime)+.1f,"Repeated journeys teleported");
            Check(fine.Layer.Physics.OverlapCircle(actualBody.position,.099f,filter,hits)==0,"Repeated journeys clipped physical soil footprint");
            previousExcavations=authored.SuccessfulExcavations;previousSite=authored.RememberedExcavationPosition;lastPhysical=actualBody.position;lastPhysicalTime=Time.time;
            yield return null;
        }
        Time.timeScale=oldTimeScale;
        // Short rim trips can fall entirely within personal waypoint tolerance.
        Check(authored.PheromoneGuidanceSamplesUsed>0,"Real hauling did not use excavation route");
        Check(actualAnt.Ascents==0 && actualAnt.CurrentWorld==fine.Layer,"Dirt disposal triggered world travel");
        Check(authored.SuccessfulDigSiteReturns>=requiredReturns&&blinkFailure==null,"Twenty repeated route/blink journeys failed: "+authored.DirtCycleStatus+" "+blinkFailure);
        Check((int)typeof(AntExcavation).GetField("routePointCount",F).GetValue(authored)<=64,"Personal route history grew without bound");
        Check(authored.TotalDetectedExcavationStalls == 0, "Lone worker generated a stall warning during ordinary hauling");
        Debug.Log("EXCAVATION CHECK PASS: twenty additional accelerated fixed-step hauling/blink/return journeys preserve memory, load accounting, renderer state and physical safety without ant obstruction");
        int third=authored.SuccessfulExcavations;deadline=Time.realtimeSinceStartup+5;
        while(authored.SuccessfulExcavations==third&&Time.realtimeSinceStartup<deadline)yield return null;
        Check(authored.CarryingDirt,"Recovery fixture did not obtain a real dirt load");
        int beforeRecoveryDeposits=authored.SuccessfulDirtDeposits;actualAnt.speed=0f;
        Call(actualAnt,"MoveExcavationCycleGoal",Vector2.zero);
        Call(actualAnt,"FailBorder","Validation: transport detour failure");
        for(int i=0;i<3;i++)Call(authored,"NotifyCycleBorderFailure","Validation: continued blockage");
        Check(authored.CarryingDirt&&authored.WorkStage==AntExcavation.ExcavationWorkStage.CarryingDirt&&(float)typeof(AntExcavation).GetField("navigationWaitUntil",F).GetValue(authored)>Time.time,"Bounded transport recovery did not enter safe wait preserving goal/load");
        Check(authored.SuccessfulDirtDeposits==beforeRecoveryDeposits,"Blocked transport deposited away from entrance");
        actualAnt.speed=savedSpeed;
        Debug.Log("EXCAVATION CHECK PASS: transport border failure preserves load/goal and bounded local recovery enters safe wait without phantom deposits");
        // Cancel a third blink: fixture placement is setup only, not runtime movement.
        actualBody.position=(Vector2)fine.Entrance.position+Vector2.left*.94f;Physics2D.SyncTransforms();int depositsBeforeCancel=authored.SuccessfulDirtDeposits;int blinksBeforeCancel=authored.CompletedEntranceBlinks;
        Set(authored,"navigationWaitUntil",0f);authored.TryHandleFixedStep(.02f);
        Check(authored.EntranceBlinkActive&&authored.SuccessfulDirtDeposits==depositsBeforeCancel+1,"Cancellation fixture did not enter one-load blink");
        authored.DigMode=false;
        Check(!authored.EntranceBlinkActive&&actualAnt.GetComponent<SpriteRenderer>().enabled&&!hiddenChild.GetComponent<SpriteRenderer>().enabled&&authored.CompletedEntranceBlinks==blinksBeforeCancel&&!authored.CarryingDirt,"Cancelled blink left hidden visuals or duplicated a load");
        authored.DigMode=false;Check(authored.WorkStage==AntExcavation.ExcavationWorkStage.ReturningToDigSite&&authored.RememberedExcavationPosition==blinkMemory,"Mode pause discarded return intent or excavation memory");
        int depositsAfterCancel=authored.SuccessfulDirtDeposits;Call(authored,"BeginEntranceBlink");Check(!authored.EntranceBlinkActive&&authored.SuccessfulDirtDeposits==depositsAfterCancel,"Entrance re-entry blinked/deposited without a new load");
        authored.EntranceBlinkChanged-=ObserveBlink;watchedBlinkAnt=null;
        Debug.Log("EXCAVATION CHECK PASS: blink cancellation restores original visibility and preserves deposited-load accounting");
        // Simulate the serialized checkbox changing, rather than only exercising the property setter.
        Set(authored,"digMode",false);deadline=Time.realtimeSinceStartup+2;
        while((authored.IsDigging||(bool)typeof(AntExcavation).GetProperty("ControlsMovement",F).GetValue(authored))&&Time.realtimeSinceStartup<deadline)yield return null;
        Check(!authored.IsDigging&&authored.TargetTerrain==null,"Inspector toggle did not cancel active work");
        position=actualBody.position;deadline=Time.realtimeSinceStartup+3;
        while(Vector2.Distance(actualBody.position,position)<.01f&&Time.realtimeSinceStartup<deadline)yield return null;
        Check(Vector2.Distance(actualBody.position,position)>.01f,"Normal navigation did not resume");
        var manager=UnityEngine.Object.FindAnyObjectByType<WorldLayerManager>();manager.SelectLevel(-1);yield return null;Canvas.ForceUpdateCanvases();
        var tool=soil.GetComponent<ManualExcavationTool>();var manualCell=soil.WorldToCell(new Vector2(3.75f,.25f));var screen=Camera.main.WorldToScreenPoint(soil.CellToWorldCenter(manualCell));int oldRevision=soil.CollisionRevision;var neighbor=manualCell+Vector2Int.right;
        Check(tool.TryExcavateScreen(screen)&&soil.IsExcavated(manualCell)&&soil.CollisionRevision==oldRevision+1&&soil.IsSolid(neighbor),"Existing manual click tool failed");
        Debug.Log("EXCAVATION CHECK PASS: saved checkbox toggles, real FixedUpdate work continues across tiles, Inspector disable resumes movement, manual click/collision update preserved");
    }
}
