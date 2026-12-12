using System.Collections;
using UnityEngine;

public static partial class QueenAntValidation
{
    private static void CheckUnavailableFront(GameObject prefab)
    {
        var soil = Terrain(-58, 24, 2);
        var queen = Place(prefab, soil.Layer.transform, Vector2.zero);
        // All relevant walls are busy. Farther walls and the passage end stay free.
        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
            if (Vector2.Distance(soil.CellToWorldCenter(new Vector2Int(x,y)), Vector2.zero) <= queen.AssessmentRadius)
                soil.Data.TryReserve(x, y, queen);
        var motor = Worker(soil.Layer.transform, new Vector2(1.4f, 0f));
        var d = motor.gameObject.AddComponent<AntExcavation>();
        d.DigMode = true;
        d.TryHandleFixedStep(.02f);
        Check(d.QueenChamber && !d.AtQueenReference && d.OutwardDirection == Vector2.zero, "Premature exploration");
        d.DigMode = false;
        d.DigMode = true;
        Vector2 last = Vector2.zero;
        int searches = 0;
        for (int tick = 0; tick < 1000; tick++)
        {
            d.TryHandleFixedStep(.02f);
            Physics2D.SyncTransforms();
            if (d.OutwardDirection != Vector2.zero && last != d.OutwardDirection)
            {
                Check(d.AtQueenReference, "Exploration restarted away from queen");
                last = d.OutwardDirection;
                searches++;
            }
            Check(!d.HasDiggingTarget && !d.ExcavationEffortId.HasValue && d.SuccessfulExcavations == 0,
                "Worker extended unrelated passage");
        }
        Check(searches >= 2, $"No retry after blocked exploration: {d.ChamberStatus}");
        Set(queen, "desiredAccessibleSpace", .05f);
        Set(queen, "desiredDirectionalAvailability", .05f);
        Call(queen, "RefreshAssessment");
        d.TryHandleFixedStep(.02f);
        Check(d.ChamberComplete, "Search continued after demand cleared");
        Set(queen, "desiredAccessibleSpace", 1f);
        Call(queen, "RefreshAssessment");
        d.TryHandleFixedStep(.02f);
        Check(d.ChamberComplete && queen.ExcavationDemand > 0f, "Demand fluctuation restarted work");
        Object.DestroyImmediate(soil.Layer.gameObject);
        Debug.Log($"QUEEN CHECK PASS: busy passage, {searches} searches, no remote digging, completion remains latched");
    }

    private static IEnumerator ObserveChamber(GameObject prefab, int count, int seed)
    {
        Random.InitState(seed);
        var soil = Terrain(-60 - count, 6, 6);
        var root = soil.Layer.transform;
        var entrance = new GameObject("Delivery").transform;
        entrance.SetParent(root, false);
        entrance.localPosition = new Vector2(-1.1f, -.25f);
        Set(soil, "entrance", entrance);
        // An existing passage runs well outside the assessment area.
        for (int x = 3; x < 13; x++)
        for (int y = -1; y <= 0; y++)
            soil.TryExcavate(soil.WorldToCell(new Vector2(x * .5f + .25f, y * .5f + .25f)));
        var queen = Place(prefab, root, Vector2.zero);
        float initial = queen.SpaceSatisfaction, area = queen.AccessibleArea;
        float availability = queen.DirectionalSpaceAvailability;
        var workers = new AntExcavation[count];
        var bodies = new Rigidbody2D[count];
        var headings = new Vector2[count];
        int[] changes = new int[count], quadrants = new int[4], beforeStop = new int[count];
        Vector2[] starts = { new(1.24f, .25f), new(-.25f, 1.2f), new(.25f, -1.2f), new(-1.2f, .6f) };
        for (int i = 0; i < count; i++)
        {
            var motor = Worker(root, starts[i]);
            var dig = workers[i] = motor.gameObject.AddComponent<AntExcavation>();
            bodies[i] = motor.GetComponent<Rigidbody2D>();
            Set(dig, "excavationDuration", .6f);
            Set(dig, "logExcavationStalls", true);
            dig.DigMode = true;
            motor.enabled = true;
        }
        float waiting = 0f;
        float previousScale = Time.timeScale;
        Time.timeScale = 4f;
        float start = Time.fixedTime, previous = start;
        bool stopping = false;
        int deliveries = 0, cells = 0, returns = 0, stalls = 0;
        while (Time.fixedTime < start + 110f)
        {
            yield return null;
            if (Time.fixedTime == previous) continue;
            if (count == 1 && workers[0].CarryingDirt) Set(queen, "scentRadius", 0f);
            float dt = Time.fixedTime - previous;
            previous = Time.fixedTime;
            bool complete = true, committed = false;
            deliveries = cells = returns = stalls = 0;
            for (int i = 0; i < count; i++)
            {
                var d = workers[i];
                Check(d.AssociatedQueen == queen && !d.ExcavationEffortId.HasValue,
                    $"Worker {i} lost chamber behavior: {d.DiggingStatus}");
                Check(queen.transform.localPosition == Vector3.zero && d.QueenDistance >= .449f, "Queen overlap or displacement");
                for (int j = 0; j < i; j++)
                    Check(Vector2.Distance(bodies[i].position, bodies[j].position) >= .299f, "Workers overlapped");
                if (d.HasDiggingTarget)
                {
                    committed = true;
                    var cell = d.TargetCell;
                    Check(soil.Data.ReservationOwner(cell.x, cell.y) == d, "Lost reservation");
                    Check(Vector2.Distance(soil.CellToWorldCenter(cell), queen.transform.position) <= queen.AssessmentRadius, "Dug outside assessment");
                }
                if (d.OutwardDirection != Vector2.zero && d.OutwardDirection != headings[i])
                {
                    changes[i]++;
                    headings[i] = d.OutwardDirection;
                }
                if (d.ChamberStatus.Contains("waiting") || d.ChamberStatus.Contains("Waiting") ||
                    d.ChamberStatus == "Resolving traffic") waiting += dt;
                cells += d.SuccessfulExcavations;
                deliveries += d.SuccessfulDirtDeposits;
                returns += d.SuccessfulDigSiteReturns;
                stalls += d.TotalDetectedExcavationStalls;
                complete &= d.ChamberComplete;
                if (stopping) Check(d.SuccessfulExcavations + (d.HasDiggingTarget ? 1 : 0) <= beforeStop[i], "New work after satisfaction");
            }
            if (complete) break;
            if (!stopping && previous - start >= 75f && committed)
            {
                for (int i = 0; i < count; i++)
                    beforeStop[i] = workers[i].SuccessfulExcavations + (workers[i].HasDiggingTarget ? 1 : 0);
                Debug.Log($"CHAMBER before satisfaction seed={seed} area={area}->{queen.AccessibleArea} availability={availability}->{queen.DirectionalSpaceAvailability} satisfaction={initial}->{queen.SpaceSatisfaction}");
                Set(queen, "desiredAccessibleSpace", .05f);
                Set(queen, "desiredDirectionalAvailability", .05f);
                Call(queen, "RefreshAssessment");
                stopping = true;
            }
        }
        Time.timeScale = previousScale;
        int opened = 0;
        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
        {
            Check(soil.Data.ReservationOwner(x,y) == null, "Stale reservation");
            if (x >= 13 && x < 19 && y >= 13 && y < 19 || x >= 19 && x < 29 && y >= 15 && y < 17) continue;
            var cell = new Vector2Int(x,y);
            if (!soil.IsExcavated(cell)) continue;
            var p = soil.CellToWorldCenter(cell);
            Check(Vector2.Distance(p, queen.transform.position) <= queen.AssessmentRadius, "Out-of-range excavation");
            quadrants[(p.x > 0 ? 1 : 0) + (p.y > 0 ? 2 : 0)]++;
            opened++;
        }
        Debug.Log($"CHAMBER count={count} seed={seed} seconds={previous-start:F1} cells={cells} deliveries={deliveries} returns={returns} area={area}->{queen.AccessibleArea} availability={availability}->{queen.DirectionalSpaceAvailability} satisfaction={initial}->{queen.SpaceSatisfaction} SW/SE/NW/NE={string.Join("/", quadrants)} wait={waiting:F1} stalls={stalls} headings={string.Join("/",changes)} forcedStop={stopping}");
        foreach (var d in workers)
        {
            Debug.Log($"CHAMBER worker {d.ChamberPhase} {d.ChamberStatus} deliveries={d.SuccessfulDirtDeposits} position={d.transform.position}");
            Check(d.ChamberComplete && !d.CarryingDirt && d.SuccessfulDirtDeposits > 0, "Incomplete delivery or worker stranded");
        }
        Check(opened == cells && cells == deliveries && returns >= 2 && changes[0] > 1 &&
            queen.AccessibleArea > area, "Chamber cycle or accessible space failed");
        Debug.Log($"QUEEN CHECK PASS: {count} chamber workers, local reservations, clearance, repeat delivery and completion");
        Object.Destroy(root.gameObject);
        yield return null;
    }
}
