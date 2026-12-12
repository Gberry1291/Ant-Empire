# Queen chamber excavation

## Try it in Unity

1. Open SampleScene, enter Play Mode and select the basement. Keep a stationary queen in an open, accessible part of the chamber with a clear path to the nest entrance. Check that her excavation demand is positive.
2. Select an underground worker in scent range. Enable **Dig Mode** on **Ant Excavation**. Repeat with two and four workers. Ants remain under manual control for activation.
3. Inspect **Excavation behavior**, **Associated queen**, **Queen demand**, **Chamber phase**, **Distance from queen**, **Within reference proximity**, **Outward direction**, **Reserved soil** and **Chamber status**. Enable Gizmos in the Scene view and select one worker to see its yellow reference range and cyan outward ray.
4. Watch a worker deposit dirt. Its phase should change to **Returning to queen**. A fresh outward direction appears once it reaches her vicinity.
5. Lower the queen's desired accessible space and desired directional availability to their minimum values while a worker is digging. Once demand reaches zero, allow time for the last committed work and entrance blinks. The workers remain in **Demand satisfied** until you toggle Dig Mode off and on.
6. To test tunnels, disable the queen or move a worker out of scent range before enabling Dig Mode. Inspect its effort ID and direction. The **Always Join Existing Effort** checkbox applies only to tunnels.

### Worker settings

| Inspector field | Default | Effect |
|---|---:|---|
| Queen Reference Proximity | 0.45 world units | Extra arrival allowance beyond the two footprint radii |
| Chamber Exploration Seconds | 5 | Investigation time before regrouping. Traffic steering pauses this timer |
| Show Chamber Gizmos | Off | Draw the reference range and outward heading for the selected worker |
| Always Join Existing Effort | On | Join the oldest active tunnel effort in the terrain and wait for a local trail if necessary |

## Behavior

A worker samples queen scent on entry to Dig Mode. Positive demand selects chamber behavior even if a tunnel effort exists. It retains the queen through delivery, including beyond scent range. The queen's existing request remains available for diagnostics. Chamber workers read no target cell, approach or preferred direction from it.

Workers approach from their current bearing and check footprint clearance toward the near side of the queen. Each worker rotates its own outward bearing by a random angle between -78 and +78 degrees. Normal front search can adjust laterally. Only locally reachable faces with cell centers inside the assessment radius are eligible. The radius does not constrain travel. Workers regroup after an unsuccessful search or when they travel beyond the useful area. There is no guarantee that all headings will be sampled or that the resulting space will be symmetrical.

The same physical work, reservations, cargo, entrance blink, traffic and recovery routines serve both behaviors. Chamber workers retain their recorded route and can use entrance-side bends until a direct approach opens or the route leads away from the queen. They skip the old dig-site endpoint and directional excavation pheromones. Tunnel workers still return to remembered work.

Zero demand latches completion. A committed worker can finish its cell and deliver the load. An uncommitted worker waits while still servicing traffic. Restoring demand alone does not restart work. Workers may keep retrying while positive demand persists without accessible local soil.

## Validation and implementation files

Run the repository's Tools/Validation/Run-BorderValidation.ps1 with -QueenAnt for the queen, passage and seeded chamber fixtures. Use -AutonomousExcavation, -ExcavationReturn, -AntAvoidance, -AdvancedNavigationPhase 6, -ExcavationTrafficBenchmark and -ExcavationTrafficBenchmarkWithStalls in separate invocations for the regression groups. Each run uses an isolated project under Temp.

| Files | Responsibility |
|---|---|
| Assets/Scripts/AntExcavation.Chamber.cs and its .meta file (new) | Association, approach, exploration, completion, status and Gizmos |
| Assets/Scripts/AntExcavation.cs, AntExcavation.Effort.cs, AntExcavation.FrontSearch.cs, AntExcavation.WorkingPositions.cs | Manual selection, tunnel coordination and local work |
| Assets/Scripts/AntExcavation.Cycle.cs, AntExcavation.Blink.cs | Shared delivery, arrival and handover |
| Assets/Scripts/AntExcavation.Route.cs, AntExcavation.RouteMemory.cs, AntExcavation.RouteProgress.cs, AntExcavation.ReturnDiagnostics.cs | Destination, route use, progress and stall reporting |
| Assets/Scripts/QueenAnt.cs, QueenAnt.Space.cs | Expose the same clamped assessment radius used by the queen |
| Assets/Scripts/UndergroundTerrain.ExcavationTrails.cs | Tunnel effort membership and cleanup |
| Assets/Editor/AntMovementEditor.cs | Worker Inspector |
| Tools/Validation/QueenChamberValidation.cs (new), QueenAntValidation.cs, AutonomousExcavationValidation.cs, Run-BorderValidation.ps1 | Simulations, regression fixtures and isolated project setup |
| Docs/QueenChamberExcavation.md (new) | Setup, behavior and observation notes |

## Play Mode observations

Unity 6000.6.4f1 ran a 3 by 3 world-unit founding chamber with 0.5-unit cells, a side passage, a stationary queen, an offset entrance and 0.6 seconds of work per cell. The fixtures used accelerated simulation. Initial accessible area was 10.5 square units, directional availability 80.6% and satisfaction 62.5%.

| Workers / seed | Simulated seconds | Cells / deposits / returns | Final accessible area | Directional availability | Satisfaction before intervention | Cells SW / SE / NW / NE | Approximate waiting in worker-seconds |
|---|---:|---:|---:|---:|---:|---|---:|
| 1 / 902 | 77.9 | 17 / 17 / 16 | 14.75 | 86.1% | 86.3% | 13 / 0 / 3 / 1 | 0.0 |
| 2 / 903 | 77.3 | 22 / 22 / 21 | 16.00 | 88.9% | 93.8% | 9 / 1 / 11 / 1 | 23.1 |
| 4 / 905 | 33.2 | 26 / 26 / 23 | 17.00 | 88.9% | 100% naturally | 17 / 1 / 7 / 1 | 25.8 |

For the first two runs the fixture reduced the requirements during committed work after 75 simulated seconds. Both groups finished the last load and waited at 100% satisfaction. The single worker also lost scent during delivery and retained its association. The four-worker run satisfied demand without intervention. Return counts exclude deliveries after which demand was already satisfied.

The fixtures found no out-of-range excavation, stale reservations, abandoned loads, queen displacement or sampled worker overlap. A separate passage test reserved all relevant soil, observed four searches and confirmed that no worker extended the passage. A tunnel worker retained its effort while a nearby chamber worker followed queen demand.

Waiting is a sampled total across workers in waiting or traffic resolution states. It includes moving traffic maneuvers. The quadrant counts describe opened cells after simulation and play no part in choosing them. The west side received most of the work in this layout. These are examples from individual runs. Frame timing and traffic can change the outcome even when seeds are reused. An earlier four-worker trial reported two temporary stalls and completed all deliveries. No persistent stall occurred in the reported runs.

The autonomous excavation and clearance checks, excavation return suite, ant avoidance suite and Phase 6 traffic suite passed. Some isolated Unity projects logged an editor search-index exception during startup. The Play Mode checks continued and completed.

Both 40-second traffic benchmarks passed for 1, 2, 4 and 8 workers. With targeted stall diagnostics enabled, the eight-worker run delivered 25 loads and issued zero stall warnings. The benchmark uses the saved scene and its worker settings, separate from the seeded chamber fixtures.
