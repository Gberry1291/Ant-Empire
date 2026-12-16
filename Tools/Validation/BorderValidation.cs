using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class BorderValidation
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static BorderValidation() { EditorApplication.update += Tick; }
    static void Tick()
    {
        if (!Application.isPlaying || !SessionState.GetBool("BorderValidation", false)) return;
        SessionState.SetBool("BorderValidation", false);
        Checks();
    }
    public static void Run() { SessionState.SetBool("BorderValidation", true); EditorApplication.EnterPlaymode(); }
    static void Set(AntMovement ant, string key, object value) => typeof(AntMovement).GetField(key, Flags).SetValue(ant, value);
    static object Get(AntMovement ant, string key) => typeof(AntMovement).GetField(key, Flags).GetValue(ant);
    static object Call(AntMovement ant, string key, params object[] args) => typeof(AntMovement).GetMethod(key, Flags).Invoke(ant, args);
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void OnMode(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("BorderValidation", false)) return;
        EditorApplication.delayCall += Checks;
    }
    static AntMovement Ant(string mode = "FollowingScent")
    {
        var go = new GameObject("Test ant"); go.layer = 3;
        var ant = go.AddComponent<AntMovement>(); ant.enabled = false;
        // Awake is invoked by AddComponent in Play Mode; Start is intentionally skipped.
        Set(ant, "currentState", Enum.Parse(typeof(AntMovement).GetField("currentState", Flags).FieldType, mode));
        Set(ant, "generalDirection", Vector2.right); Set(ant, "currentDirection", Vector2.right);
        Set(ant, "maxDirectionErrorDegrees", 0f); Set(ant, "maxDistanceErrorFraction", 0f);
        return ant;
    }
    static GameObject Box(Vector2 center, Vector2 size)
    {
        var go = new GameObject("Solid stick"); go.layer = 6; go.transform.position = center;
        go.AddComponent<BoxCollider2D>().size = size; return go;
    }
    static FoodScent Food(Vector2 point)
    {
        var go = new GameObject("Scent"); go.transform.position = point;
        var scent = go.AddComponent<FoodScent>(); scent.scentRadius = 100; return scent;
    }
    static void Clear()
    {
        foreach (var go in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
            if (go.name == "Test ant" || go.name == "Solid stick" || go.name == "Scent" || go.name == "Test grid") UnityEngine.Object.DestroyImmediate(go);
        Physics2D.SyncTransforms();
    }
    static void Follow(AntMovement ant)
    {
        Call(ant, "FollowScent"); Physics2D.SyncTransforms();
    }
    static void Circles()
    {
        bool passed = true;
        foreach (float radius in new[]{.12f,.7f,1.3f})
        foreach (int angle in new[]{0,90,215})
        {
            UnityEngine.Random.InitState(42+angle);
            var ant=Ant();
            var body=ant.GetComponent<Rigidbody2D>();
            Vector2 axis=Quaternion.Euler(0,0,angle)*Vector2.right;
            ant.transform.rotation=Quaternion.Euler(0,0,angle);
            var solid=new GameObject("Solid stick");
            solid.layer=6;
            solid.transform.position=axis*2.5f;
            solid.AddComponent<CircleCollider2D>().radius=radius;
            var source=Food(axis*5);
            Set(ant,"trackedFoodScent",source);
            Physics2D.SyncTransforms();
            float sweep=0, travel=0, minimum=1;
            bool reached=false;
            int steps=0;
            for(int i=0;i<Mathf.CeilToInt(15/Time.deltaTime);i++)
            {
                Vector2 before=body.position;
                Follow(ant);
                Vector2 offset=body.position-axis*2.5f;
                Require(offset.magnitude>=radius+.145f,"Circle penetration");
                if((bool)Get(ant,"isFollowingBorder"))
                {
                    steps++;
                    travel+=Vector2.Distance(before,body.position);
                    sweep+=Vector2.SignedAngle(before-axis*2.5f,offset);
                    minimum=Mathf.Min(minimum,source.GetScentStrength(body.position));
                }
                if(Get(ant,"currentState").ToString()!="FollowingScent") break;
                if(Vector2.Distance(body.position,axis*5)<.35f) { reached=true; break; }
            }
            Debug.Log($"CIRCLE r={radius} angle={angle} reached={reached} seconds={steps*Time.deltaTime:F2} travel={travel:F2} turns={sweep/360:F2} minimum={minimum:F3} entries={Get(ant,"navigationEntrySequence")} failures={Get(ant,"failedBorderAttempts")} result={Get(ant,"lastDetourResult")} state={Get(ant,"currentState")}");
            passed &= reached && minimum>.25f && Mathf.Abs(sweep)<360 && (int)Get(ant,"navigationEntrySequence")==1 &&
                (string)Get(ant,"lastDetourResult")=="Clear food scent gradient";
            Clear();
        }
        Require(passed,"Strong scent circle regression");
        foreach (float radius in new[]{.12f,1.3f})
        {
            UnityEngine.Random.InitState(43);
            var ant=Ant();
            var solid=new GameObject("Solid stick");
            solid.layer=6;
            solid.transform.position=Vector2.right*2.5f;
            solid.AddComponent<CircleCollider2D>().radius=radius;
            Set(ant,"trackedFoodScent",Food(solid.transform.position));
            Physics2D.SyncTransforms();
            float turn=0;
            var body=ant.GetComponent<Rigidbody2D>();
            for(int i=0;i<Mathf.CeilToInt(15/Time.deltaTime);i++)
            {
                Vector2 before=body.position;
                Follow(ant);
                turn+=Vector2.SignedAngle(before-Vector2.right*2.5f,body.position-Vector2.right*2.5f);
                if((int)Get(ant,"failedBorderAttempts")>0) break;
            }
            Debug.Log($"ENCLOSED r={radius} turns={turn/360:F2} result={Get(ant,"lastDetourResult")}");
            Require((string)Get(ant,"lastDetourResult")=="Likely unsuccessful loop" && Mathf.Abs(turn)<540,"Missed first circuit");
            Clear();
        }
    }
    static void Checks()
    {
        try
        {
            Require(Time.deltaTime > 0, "Play Mode delta time is zero");
            Circles();
            UnityEngine.Random.InitState(43);
            var weak=Ant(); weak.speed=3; weak.scentCheckTime=.1f;
            var signal=Food(Vector2.right*5);signal.scentRadius=5.1f;
            Set(weak,"trackedFoodScent",signal);
            var barrier=Box(Vector2.right*2,new Vector2(.2f,9.5f));
            Physics2D.SyncTransforms();
            bool lost=false;
            var weakBody=weak.GetComponent<Rigidbody2D>();
            for(int i=0;i<1000;i++)
            {
                Follow(weak);
                lost |= signal.GetScentStrength(weakBody.position)==0;
                Require(barrier.GetComponent<Collider2D>().DistanceToPoint(weakBody.position)>=.145f,"Weak route penetration");
                if(lost && !(bool)Get(weak,"isFollowingBorder")) break;
            }
            Require(lost && (string)Get(weak,"lastDetourResult")=="Food scent recovered",
                "Large barrier recovery failed: "+weak.NavigationStatus);
            Debug.Log("BORDER CHECK PASS: large barrier with scent loss and weak recovery");Clear();
            var ant = Ant(); var body = ant.GetComponent<Rigidbody2D>();
            Follow(ant); Require(body.position.x > 0, "Unobstructed movement failed");
            Require(!(bool)Get(ant,"isFollowingBorder"), "Unobstructed ant entered border mode"); Clear();
            Debug.Log("BORDER CHECK PASS: unobstructed movement");

            foreach (bool circle in new[] { false, true })
            {
                ant = Ant(); body = ant.GetComponent<Rigidbody2D>();
                var wall = circle ? new GameObject("Solid stick") : Box(new Vector2(2,0), new Vector2(.2f,6));
                if (circle) { wall.layer=6; wall.transform.position=new Vector2(2,0); wall.AddComponent<CircleCollider2D>().radius=1; }
                var scent = Food(new Vector2(5,0)); Set(ant,"trackedFoodScent",scent); Physics2D.SyncTransforms();
                bool followed=false, exited=false; float greatestY=0;
                for (int i=0;i<5000;i++)
                {
                    Follow(ant);
                    bool following=(bool)Get(ant,"isFollowingBorder"); followed |= following;
                    if (followed && !following) exited=true;
                    greatestY=Mathf.Max(greatestY,Mathf.Abs(body.position.y));
                    Require(wall.GetComponent<Collider2D>().DistanceToPoint(body.position) >= .145f, "Physical footprint penetrated obstacle");
                    if (body.position.x > 3.3f) break;
                }
                Require(followed && exited && body.position.x > 3.3f, "Failed to round obstacle and exit: "+circle+" pos="+body.position+" status="+ant.NavigationStatus);
                Require((Vector2)Get(ant,"generalDirection") != Vector2.zero,"Food goal erased");
                Debug.Log("BORDER CHECK PASS: "+(circle?"rounded obstacle":"stick end")+" excursion="+greatestY); Clear();
            }
            // Long productive following must not time out, and a too-narrow gap
            // must be navigated around rather than squeezed through.
            foreach (bool narrowGap in new[] { false, true })
            {
                ant=Ant(); body=ant.GetComponent<Rigidbody2D>();
                var wallA=Box(new Vector2(2,narrowGap?1.55f:0),new Vector2(.2f,narrowGap?3f:30f));
                var wallB=narrowGap?Box(new Vector2(2,-1.55f),new Vector2(.2f,3)):null;
                Set(ant,"trackedFoodScent",Food(new Vector2(5,0))); Physics2D.SyncTransforms();
                float excursion=0;
                for(int i=0;i<20000;i++)
                {
                    Follow(ant); excursion=Mathf.Max(excursion,Mathf.Abs(body.position.y));
                    Require(wallA.GetComponent<Collider2D>().DistanceToPoint(body.position)>=.145f,"Wall penetration");
                    if(wallB!=null) Require(wallB.GetComponent<Collider2D>().DistanceToPoint(body.position)>=.145f,"Narrow-gap penetration");
                    if(body.position.x>3.3f) break;
                }
                Require(body.position.x>3.3f && excursion>(narrowGap?3f:15f),"Failed extended wall/narrow gap: "+ant.NavigationStatus);
                Debug.Log($"WALL gap={narrowGap} entries={Get(ant,"navigationEntrySequence")} failures={Get(ant,"failedBorderAttempts")} excursion={excursion}");
                Require((int)Get(ant,"navigationEntrySequence")==1 && (int)Get(ant,"failedBorderAttempts")==0,
                    "Premature wall exit and reentry");
                Debug.Log("BORDER CHECK PASS: "+(narrowGap?"too-narrow gap":"extended wall")+" excursion="+excursion); Clear();
            }
            ant=Ant(); body=ant.GetComponent<Rigidbody2D>();
            var rock=new GameObject("Solid stick");rock.layer=6;
            var outline=rock.AddComponent<PolygonCollider2D>();
            outline.points=new[]{new Vector2(1.5f,-.6f),new Vector2(1.9f,1.1f),new Vector2(2.7f,.7f),
                new Vector2(2.35f,.1f),new Vector2(2.9f,-.8f),new Vector2(2,-1)};
            Set(ant,"trackedFoodScent",Food(new Vector2(5,0)));Physics2D.SyncTransforms();
            for(int i=0;i<1000 && body.position.x<4.7f;i++)
            {
                Follow(ant);
                Require(outline.DistanceToPoint(body.position)>=.145f,"Polygon penetration");
            }
            Require(body.position.x>=4.7f && (string)Get(ant,"lastDetourResult")=="Clear food scent gradient",
                "Irregular obstacle detour failed");
            Debug.Log("BORDER CHECK PASS: irregular polygon"); Clear();
            // A local change of collider must preserve the current circuit record.
            ant=Ant(); body=ant.GetComponent<Rigidbody2D>();
            var first=Box(new Vector2(2,-1),new Vector2(.2f,4));
            var second=Box(new Vector2(2.4f,2),new Vector2(.2f,3));
            Set(ant,"trackedFoodScent",Food(new Vector2(5,0))); Physics2D.SyncTransforms();
            float previousDistance=0; bool changedCollider=false; Collider2D previous=null;
            for(int i=0;i<10000;i++)
            {
                bool wasFollowing=(bool)Get(ant,"isFollowingBorder");
                Follow(ant);
                var collider=(Collider2D)Get(ant,"currentBorderObstacle");
                float distance=(float)Get(ant,"borderDistance");
                if(wasFollowing && (bool)Get(ant,"isFollowingBorder") && previous!=null && collider!=previous)
                {changedCollider=true;Require(distance>=previousDistance,"Collider switch reset detour distance");}
                previous=collider;previousDistance=distance;
                if(body.position.x>3.3f) break;
            }
            Require(body.position.x>3.3f,"Failed nearby sticks: "+ant.NavigationStatus);
            Debug.Log("BORDER CHECK PASS: nearby sticks; switched collider="+changedCollider); Clear();
            // Force a second locally encountered surface during the same detour.
            ant=Ant(); body=ant.GetComponent<Rigidbody2D>();
            Box(new Vector2(2,0),new Vector2(.2f,8));
            Set(ant,"trackedFoodScent",Food(new Vector2(5,0))); Physics2D.SyncTransforms();
            for(int i=0;i<1000;i++)
            { Follow(ant); if((bool)Get(ant,"isFollowingBorder") && !(bool)Get(ant,"borderAnchorPending")) break; }
            Require((bool)Get(ant,"isFollowingBorder"),"No active detour for switch check");
            float oldDistance=(float)Get(ant,"borderDistance");
            Vector2 oldStart=(Vector2)Get(ant,"borderStartPosition");
            Vector2 ahead=(Vector2)Get(ant,"borderHeading");
            var added=Box(body.position+ahead*.4f,new Vector2(.3f,.3f)); Physics2D.SyncTransforms();
            bool adopted=false;
            for(int i=0;i<20;i++)
            {
                Follow(ant);
                if((Collider2D)Get(ant,"currentBorderObstacle")==added.GetComponent<Collider2D>())
                {
                    adopted=true;
                    Require((float)Get(ant,"borderDistance")>=oldDistance && Vector2.Distance((Vector2)Get(ant,"borderStartPosition"),oldStart)<.001f,"Second obstacle reset attempt");
                    break;
                }
            }
            Require(adopted,"Second local collider was not adopted");
            Debug.Log("BORDER CHECK PASS: collider handoff preserves anchor and distance"); Clear();
            // Six ants have independent navigation fields and no physical pushing.
            var ants=new AntMovement[6];
            Box(new Vector2(2,0),new Vector2(.2f,6));
            var commonScent=Food(new Vector2(5,0));
            for(int n=0;n<6;n++) { ants[n]=Ant(); Set(ants[n],"trackedFoodScent",commonScent); }
            Physics2D.SyncTransforms();
            for(int i=0;i<5000;i++) for(int n=0;n<6;n++)
                if(ants[n].GetComponent<Rigidbody2D>().position.x<3.3f) Follow(ants[n]);
            for(int n=0;n<6;n++) Require(ants[n].GetComponent<Rigidbody2D>().position.x>3.3f,"One of six ants failed its independent detour");
            Debug.Log("BORDER CHECK PASS: six independent ants"); Clear();
            // Full FixedUpdate integration: actual detour displacement updates PI.
            foreach(bool carrying in new[]{false,true})
            {
                ant=Ant("ReturningToNest"); body=ant.GetComponent<Rigidbody2D>();
                Set(ant,"homeVector",new Vector2(5,0)); Set(ant,"nestPosition",new Vector2(5,0));
                Set(ant,"carriedFoodAmount",carrying?1f:0f);
                var gridObject=new GameObject("Test grid"); gridObject.transform.position=new Vector2(-10,-10);
                var grid=gridObject.AddComponent<PheromoneGrid>(); Set(ant,"pheromoneGrid",grid);
                Box(new Vector2(2,0),new Vector2(.2f,4)); Physics2D.SyncTransforms();
                for(int i=0;i<10000 && body.position.x<3.3f;i++)
                {
                    Call(ant,"FixedUpdate"); Physics2D.SyncTransforms();
                    Require(Vector2.Distance((Vector2)Get(ant,"homeVector"),new Vector2(5,0)-body.position)<.002f,"PI diverged from actual displacement");
                }
                Require(body.position.x>3.3f,"Homing failed obstacle detour");
                Require((float)Get(ant,"carriedFoodAmount")== (carrying?1f:0f),"Detour altered load");
                var cells=(GridCell[,])typeof(PheromoneGrid).GetField("cells",Flags).GetValue(grid);
                float deposited=0f; foreach(var cell in cells) deposited+=cell.exploration;
                Require(carrying?deposited==0f:deposited>0f,"Incorrect exploration deposition during homing");
                Debug.Log("BORDER CHECK PASS: "+(carrying?"loaded":"empty")+" homing, actual PI and pheromone rule"); Clear();
            }
            ant=Ant(); body=ant.GetComponent<Rigidbody2D>();
            var enclosure=Box(new Vector2(3,0),new Vector2(2,4));
            Set(ant,"trackedFoodScent",Food(new Vector2(3,0))); Physics2D.SyncTransforms();
            bool loop=false;
            for(int i=0;i<10000;i++)
            {
                Follow(ant);
                if (((string)Get(ant,"lastDetourResult")).Contains("loop")) {loop=true;break;}
            }
            Require(loop,"Enclosure did not detect circuit: "+body.position+" "+ant.NavigationStatus);
            Debug.Log("BORDER CHECK PASS: enclosed scent loop detection");
            Set(ant,"carriedFoodAmount",1f);
            Set(ant,"currentState",Enum.Parse(typeof(AntMovement).GetField("currentState",Flags).FieldType,"ReturningToNest"));
            Call(ant,"FailBorder","Test failure");
            Require((float)Get(ant,"carriedFoodAmount")==1f && Get(ant,"currentState").ToString()=="ReturningToNest","Failure discarded food/home goal");
            Debug.Log("BORDER CHECK PASS: food delivery priority");
            Set(ant,"carriedFoodAmount",0f); Set(ant,"isFollowingBorder",true);
            Call(ant,"EnterNest"); Require(!(bool)Get(ant,"isFollowingBorder"),"Nest arrival retained old detour");
            Debug.Log("BORDER CHECK PASS: nest arrival clears navigation override");
            Clear();
            var events = new System.Collections.Generic.List<string>();
            Application.LogCallback record = (message, trace, type) => { if(message.StartsWith("[Navigation ")) events.Add(message); };
            Application.logMessageReceived += record;
            try
            {
                ant=Ant(); body=ant.GetComponent<Rigidbody2D>();
                Set(ant,"debugNavigationEvents",true);
                Box(new Vector2(2,0),new Vector2(.2f,6));
                Set(ant,"trackedFoodScent",Food(new Vector2(5,0))); Physics2D.SyncTransforms();
                for(int i=0;i<5000;i++)
                {
                    Follow(ant);
                    if((string)Get(ant,"lastDetourResult")=="Clear food scent gradient" && !(bool)Get(ant,"isFollowingBorder")) break;
                }
                Require(events.Exists(e=>e.Contains("event=BorderEntered") && e.Contains("mode=FollowingBorder")),"Missing border-entry event");
                Require(events.Exists(e=>e.Contains("event=BorderExited") && e.Contains("mode=Direct") && e.Contains("Clear food scent gradient")),"Missing exit reason/mode");
                Require(events.Exists(e=>e.Contains("event=BorderDirectionChanged") && e.Contains("borderDirectionChanged=True")),"Missing corner direction event");
                float exitedDistance=(float)Get(ant,"navigationDistanceSinceEntry");
                Vector2 directGoal=(Vector2)ant.transform.TransformDirection((Vector2)Get(ant,"generalDirection"));
                Call(ant,"MoveWithObstacles",directGoal);
                Require((float)Get(ant,"navigationDistanceSinceEntry")>exitedDistance,"Direct travel missing from diagnostic distance");
                Call(ant,"UpdateScentDirection",-1f);
                Require(events.Exists(e=>e.Contains("event=FoodScentReversal") && e.Contains("foodScentReversal=True") && e.Contains("mode=Direct") && e.Contains("Clear food scent gradient")),"Missing post-exit food reversal event");
                Vector2 reversedGoal=(Vector2)ant.transform.TransformDirection((Vector2)Get(ant,"generalDirection"));
                Box(body.position+reversedGoal*.5f,new Vector2(.2f,.2f)); Physics2D.SyncTransforms();
                Call(ant,"MoveWithObstacles",reversedGoal);
                Require((int)Get(ant,"navigationEntrySequence")==2 && events.Exists(e=>e.Contains("entry=2") && e.Contains("event=BorderEntered")),"Reentry not correlated to new entry ID");
                // An observer call cannot alter navigation or reset its distances.
                var heading=(Vector2)Get(ant,"borderHeading");
                float travel=(float)Get(ant,"borderDistance");
                Call(ant,"ObserveNavigationDirectionEvent");
                Require((Vector2)Get(ant,"borderHeading")==heading && (float)Get(ant,"borderDistance")==travel,"Diagnostics altered navigation");
                Set(ant,"navigationEventLogLimit",(int)Get(ant,"navigationEventsLogged"));
                int count=events.Count;
                Call(ant,"EndBorder","Diagnostic cap check");
                Call(ant,"UpdateScentDirection",-1f);
                Require(events.Count==count,"Diagnostic cap did not stop logging");
                Debug.Log("BORDER CHECK PASS: navigation events, post-exit travel, reversal, reentry and log cap");
            }
            finally { Application.logMessageReceived -= record; }
            Clear(); SessionState.SetBool("BorderValidation",false); EditorApplication.Exit(0);
        }
        catch(Exception e) { Debug.LogException(e); SessionState.SetBool("BorderValidation",false); EditorApplication.Exit(1); }
    }
    static float DistanceToPoint(this Collider2D collider,Vector2 point) => Vector2.Distance(collider.ClosestPoint(point),point);
}
