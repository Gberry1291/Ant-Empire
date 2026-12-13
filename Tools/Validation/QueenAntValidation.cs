using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static partial class QueenAntValidation
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static IEnumerator checks;

    static QueenAntValidation() => EditorApplication.update += Tick;

    public static void Run()
    {
        SessionState.SetBool(nameof(QueenAntValidation), true);
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        if (!Application.isPlaying) return;
        if (checks == null && SessionState.GetBool(nameof(QueenAntValidation), false))
        {
            SessionState.SetBool(nameof(QueenAntValidation), false);
            checks = Validate();
        }
        if (checks == null) return;
        try
        {
            if (!checks.MoveNext()) EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Set(object target, string field, object value) =>
        target.GetType().GetField(field, Private).SetValue(target, value);

    private static object Call(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, Private).Invoke(target, args);

    private static UndergroundTerrain Terrain(int id, int chamberWidth, int chamberHeight)
    {
        var world = new GameObject("Queen validation world").AddComponent<WorldLayer>();
        world.Configure(id, "Queen validation", Color.black, true);
        var terrainObject = new GameObject("Local soil");
        terrainObject.SetActive(false);
        terrainObject.transform.SetParent(world.transform, false);
        var terrain = terrainObject.AddComponent<UndergroundTerrain>();
        Set(terrain, "cellSize", .5f);
        Set(terrain, "initialChamberSize", new Vector2Int(chamberWidth, chamberHeight));
        Set(terrain, "width", 32);
        Set(terrain, "height", 32);
        Set(terrain, "gridOrigin", new Vector2(-8f, -8f));
        terrainObject.SetActive(true);
        terrain.Initialize();
        return terrain;
    }

    private static QueenAnt Place(GameObject prefab, Transform parent, Vector2 position)
    {
        var queen = UnityEngine.Object.Instantiate(prefab, parent).GetComponent<QueenAnt>();
        queen.transform.localPosition = new Vector3(position.x, position.y, 0f);
        Call(queen, "RefreshAssessment");
        Physics2D.SyncTransforms();
        return queen;
    }

    private static AntMovement Worker(Transform parent, Vector2 position)
    {
        var obj = new GameObject("Queen validation worker");
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = position;
        obj.layer = 3;
        var collider = obj.AddComponent<CircleCollider2D>();
        collider.radius = .15f;
        collider.isTrigger = true;
        var worker = obj.AddComponent<AntMovement>();
        worker.enabled = false;
        Set(worker, "currentDirection", Vector2.right);
        Physics2D.SyncTransforms();
        return worker;
    }

    private static IEnumerator Validate()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/QueenAnt.prefab");
        Check(prefab != null && prefab.GetComponentInChildren<SpriteRenderer>()?.sprite != null, "Queen sprite or prefab failed to import");
        var founding = Terrain(-50, 6, 6);
        var queen = Place(prefab, founding.Layer.transform, Vector2.zero);
        var circle = queen.GetComponent<CircleCollider2D>();
        Check(circle.enabled && !circle.isTrigger && circle.attachedRigidbody == null &&
            queen.gameObject.layer == LayerMask.NameToLayer("SolidObstacle") &&
            Mathf.Abs(circle.bounds.extents.x - .3f) < .001f &&
            queen.GetComponent<AntMovement>() == null && queen.GetComponent<AntExcavation>() == null &&
            queen.GetComponentInChildren<WorldPortalEndpoint>() == null,
            "Queen has the wrong stationary footprint or worker components");
        var near = Worker(founding.Layer.transform, new Vector2(1.31f, .25f));
        var far = Worker(founding.Layer.transform, new Vector2(4.25f, 0f));
        var surface = new GameObject("Queen validation surface").AddComponent<WorldLayer>();
        var surfaceAnt = Worker(surface.transform, Vector2.zero);
        var misplacedQueen = Place(prefab, surface.transform, Vector2.zero);
        Check(!misplacedQueen.GetComponent<CircleCollider2D>().enabled &&
            near.TrySenseQueen(out var scent) && scent.Queen == queen && scent.Request.HasValue &&
            scent.PresenceStrength > 0f && scent.ExcavationDemand > 0f &&
            !far.TrySenseQueen(out _) && !surfaceAnt.TrySenseQueen(out _),
            "Queen scent leaked, omitted the local signal, or accepted a surface placement");
        UnityEngine.Object.DestroyImmediate(far.gameObject);

        float initial = queen.SpaceSatisfaction;
        float accessible = queen.AccessibleArea;
        Check(initial > 0f && initial < 1f && queen.Request.HasValue, "Founding chamber generated no spatial demand");
        ExcavationRequest request = queen.Request.Value;
        Check(founding.IsSolid(request.SoilCell) && founding.IsExcavated(founding.WorldToCell(request.Approach)) &&
            !founding.Data.IsProtected(request.SoilCell.x, request.SoilCell.y), "Request did not point to accessible exposed soil");
        Call(queen, "RefreshAssessment");
        Check(queen.Request?.SoilCell == request.SoilCell, "Unchanged terrain shifted the request");
        founding.TryExcavate(founding.WorldToCell(new Vector2(2.25f, .25f)));
        Call(queen, "RefreshAssessment");
        Check(queen.ExcavatedArea > queen.AccessibleArea && queen.AccessibleArea == accessible,
            "A sealed cavity was counted as usable space");
        Debug.Log("QUEEN CHECK PASS: prefab, static body, local scent, founding chamber, sealed cavity and stable request");

        var dig = near.gameObject.AddComponent<AntExcavation>();
        Check(!dig.DigMode && !dig.HasDiggingTarget, "Scent enabled Dig Mode or reserved soil");
        Set(queen, "scentRadius", .1f);
        dig.DigMode = true;
        dig.TryHandleFixedStep(.02f);
        Check(!dig.QueenChamber && dig.ExcavationEffortId.HasValue, "Distant worker did not start a tunnel");
        Set(queen, "scentRadius", 4f);
        var other = Worker(founding.Layer.transform, new Vector2(-1.2f, .25f)).gameObject.AddComponent<AntExcavation>();
        other.DigMode = true;
        other.TryHandleFixedStep(.02f);
        Check(other.QueenChamber && other.AssociatedQueen == queen && !other.ExcavationEffortId.HasValue &&
            !other.HasDiggingTarget && dig.ExcavationEffortParticipants == 1, "Chamber worker joined tunnel or skipped approach");
        UnityEngine.Object.DestroyImmediate(other.gameObject);
        UnityEngine.Object.DestroyImmediate(near.gameObject);
        Debug.Log("QUEEN CHECK PASS: manual activation, scent range and independent chamber/tunnel membership");

        founding.TryExcavate(request.SoilCell);
        Call(queen, "RefreshAssessment");
        Check(queen.Request?.SoilCell != request.SoilCell, "Opened target was retained");
        Check(queen.SpaceSatisfaction > initial && queen.ExcavationDemand < 1f - initial,
            "Opening usable space did not improve satisfaction and reduce demand");
        Debug.Log("QUEEN CHECK PASS: space reassessment and stale request invalidation");

        var tunnel = Terrain(-51, 16, 2);
        var tunnelQueen = Place(prefab, tunnel.Layer.transform, Vector2.zero);
        var irregular = Terrain(-52, 6, 6);
        for (int y = -2; y < 2; y++)
        for (int x = 3; x < 6; x++)
            irregular.TryExcavate(irregular.WorldToCell(new Vector2(x * .5f + .25f, y * .5f + .25f)));
        var irregularQueen = Place(prefab, irregular.Layer.transform, Vector2.zero);
        var open = Terrain(-53, 16, 16);
        var openQueen = Place(prefab, open.Layer.transform, Vector2.zero);
        var passingWorker = Worker(open.Layer.transform, new Vector2(-1.8f, 0f));
        Set(passingWorker.gameObject.AddComponent<AntExcavation>(), "modeActive", true);
        Check(tunnelQueen.SpaceSatisfaction < initial && tunnelQueen.DirectionalSpaceAvailability < queen.DirectionalSpaceAvailability,
            "Narrow tunnel was considered as suitable as a founding chamber");
        Check(irregularQueen.SpaceSatisfaction > initial && irregularQueen.DirectionalSpaceAvailability < 1f,
            "Connected irregular expansion did not affect spatial assessment");
        Check(openQueen.SpaceSatisfaction == 1f && !openQueen.Request.HasValue &&
            passingWorker.TrySenseQueen(out var content) && content.Queen == openQueen &&
            content.PresenceStrength > 0f && content.ExcavationDemand == 0f,
            "Open chamber failed to clear demand while retaining presence");

        var body = passingWorker.GetComponent<Rigidbody2D>();
        Vector2 goal = new Vector2(1.8f, 0f);
        bool detected = false;
        for (int i = 0; i < 750 && Vector2.Distance(body.position, goal) > .25f; i++)
        {
            Call(passingWorker, "MoveExcavationCycleGoal", goal);
            Physics2D.SyncTransforms();
            detected |= (bool)Call(passingWorker, "get_ExcavationFollowingBorder");
            Check(Vector2.Distance(body.position, openQueen.transform.position) >= .449f &&
                openQueen.transform.localPosition == Vector3.zero &&
                !(bool)Call(passingWorker, "get_ExcavationTrafficSteering"),
                "Worker clipped queen footprint, moved the queen, or assigned her a traffic maneuver");
        }
        Check(detected && Vector2.Distance(body.position, goal) <= .25f, "Worker failed to detour around the queen");

        Set(tunnelQueen, "physicalDiameter", .7f);
        Call(tunnelQueen, "RefreshAssessment");
        var waitingWorker = Worker(tunnel.Layer.transform, new Vector2(-1.2f, 0f));
        Set(waitingWorker.gameObject.AddComponent<AntExcavation>(), "modeActive", true);
        var waitingBody = waitingWorker.GetComponent<Rigidbody2D>();
        for (int i = 0; i < 180; i++)
        {
            Call(waitingWorker, "MoveExcavationCycleGoal", goal);
            Physics2D.SyncTransforms();
            Check(waitingBody.position.x < 0f && Vector2.Distance(waitingBody.position, Vector2.zero) >= .499f &&
                tunnelQueen.transform.localPosition == Vector3.zero,
                "Worker crossed an undersized passage or displaced the queen");
        }
        Debug.Log("QUEEN CHECK PASS: tunnel, irregular and open chambers, presence without demand, worker detour and nonpenetration");
        CheckExploration(prefab);
        CheckUnavailableFront(prefab);
        foreach (int seedBase in new[] { 901, 1351 })
        foreach (int count in new[] { 1, 2, 4 })
        {
            var observation = ObserveChamber(prefab, count, seedBase + count);
            while (observation.MoveNext()) yield return observation.Current;
        }
    }
}
