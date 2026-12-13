# Queen chamber excavation

## Try it in Unity

1. Open SampleScene, enter Play Mode and select the basement. Keep a stationary queen in an open, accessible part of the chamber with a clear path to the nest entrance. Check that her excavation demand is positive.
2. Select an underground worker in scent range. Enable **Dig Mode** on **Ant Excavation**. Repeat with two and four workers. Ants remain under manual control for activation.
3. Inspect **Chamber phase**, **Exploration direction** and **Reserved soil**. Enable **Show Chamber Gizmos** and Scene view Gizmos to see the selected worker's yellow reference range and cyan heading ray.
4. Watch a worker deposit dirt. Its phase should change to **Returning to queen**. A fresh random direction appears once it reaches her vicinity.
5. Lower the queen's desired accessible space and desired directional availability to their minimum values while a worker is digging. Once demand reaches zero, allow time for the last committed work and entrance blinks. The workers remain in **Demand satisfied** until you toggle Dig Mode off and on.
6. To test tunnels, disable the queen or move a worker out of scent range before enabling Dig Mode. Inspect its effort ID and direction. The **Always Join Existing Effort** checkbox applies only to tunnels.

### Worker settings

| Inspector field | Default | Effect |
|---|---:|---|
| Queen Reference Proximity | 0.45 world units | Extra arrival allowance beyond the two footprint radii |
| Chamber Exploration Seconds | 5 | Active time to investigate one heading, including queen detours |
| Max Border Exploration Distance | 3 world units | Cumulative wall travel per attempt, excluding traffic maneuvers |
| Show Chamber Gizmos | Off | Draw the reference range and exploration heading for the selected worker |
| Always Join Existing Effort | On | Join the oldest active tunnel effort in the terrain and wait for a local trail if necessary |

## Behavior

A worker samples queen scent on entry to Dig Mode. Positive demand selects chamber behavior even if a tunnel effort exists. It retains the queen through delivery, including beyond scent range. The queen's existing request remains available for diagnostics. Chamber workers read no target cell, approach or preferred direction from it.

Each attempt samples one uniform world-space heading over 360 degrees. The cyan ray stays on that heading while the worker steps around the queen. The worker resumes that bearing once the queen is behind it. There is no sector assignment or history.

When a wall blocks a step and no nearby face can be reserved, the worker chooses one available tangent, randomly if both are open. It keeps the wall on that side and uses local surface normals and diagonal probes to follow corners. Each soil scan still checks the working stance, reservations, protection, reach and queen assessment radius. Temporary movement outside the radius is allowed.

Watch **Exploring border**, **Follow direction**, both distance fields and **Last exploration restart**. Shorten the distance setting to see the worker leave a busy wall sooner. During border exploration the distance budget replaces the heading timer. On exhausting the budget or making no progress for 1.5 active seconds, the worker clears its temporary heading and returns to the queen. Traffic waiting, yielding and retreat pause the search limits.

The same physical work, reservations, cargo, entrance blink, traffic and recovery routines serve both behaviors. Chamber workers retain their recorded route and can use entrance-side bends until a direct approach opens or the route leads away from the queen. They skip the old dig-site endpoint and directional excavation pheromones. Tunnel workers still return to remembered work.

Zero demand latches completion. A committed worker can finish its cell and deliver the load. An uncommitted worker waits while still servicing traffic. Restoring demand alone does not restart work. Workers may keep retrying while positive demand persists without accessible local soil.

## Validation and implementation files

Run the repository's Tools/Validation/Run-BorderValidation.ps1 with -QueenAnt for the queen, passage and seeded chamber fixtures. Use -AutonomousExcavation, -ExcavationReturn, -AntAvoidance, -AdvancedNavigationPhase 6, -ExcavationTrafficBenchmark and -ExcavationTrafficBenchmarkWithStalls in separate invocations for the regression groups. Each run uses an isolated project under Temp.

| Files | Responsibility |
|---|---|
| Assets/Scripts/AntExcavation.Chamber.cs | Association, approach, exploration, completion, status and Gizmos |
| Assets/Scripts/AntExcavation.ChamberBorder.cs and its .meta file (new), AntMovement.Excavation.cs | Local obstacle sensing, queen detour and wall following |
| Assets/Scripts/AntExcavation.cs, AntExcavation.Effort.cs, AntExcavation.FrontSearch.cs, AntExcavation.WorkingPositions.cs | Manual selection, tunnel coordination and local work |
| Assets/Scripts/AntExcavation.Cycle.cs, AntExcavation.Blink.cs | Shared delivery, arrival and handover |
| Assets/Scripts/AntExcavation.Route.cs, AntExcavation.RouteMemory.cs, AntExcavation.RouteProgress.cs, AntExcavation.ReturnDiagnostics.cs | Destination, route use, progress and stall reporting |
| Assets/Scripts/QueenAnt.cs, QueenAnt.Space.cs | Expose the same clamped assessment radius used by the queen |
| Assets/Scripts/UndergroundTerrain.ExcavationTrails.cs | Tunnel effort membership and cleanup |
| Assets/Editor/AntMovementEditor.cs | Worker Inspector |
| Tools/Validation/QueenChamberValidation.cs, QueenAntValidation.cs, AutonomousExcavationValidation.cs, Run-BorderValidation.ps1 | Simulations, regression fixtures and isolated project setup |
| Docs/QueenChamberExcavation.md | Setup, behavior and observation notes |

## Full-circle exploration results

Unity 6000.6.4f1 tested a stationary queen with a single offset delivery entrance, an existing passage and initial satisfaction of 62.5%. The fixture used 0.6 seconds of work per cell. Each run began with 10.5 square units of accessible area. The counts below come from opened cells, with quadrants measured only after the simulation.

| Workers / seed | Seconds | Attempts | Cells / deliveries | Border reservations | SW / SE / NW / NE | Satisfaction | Stall alerts |
|---|---:|---:|---:|---:|---|---:|---:|
| 1 / 902 | 79.7 | 14 | 14 / 14 | 1 | 5 / 4 / 2 / 3 | 81.8%* | 0 |
| 2 / 903 | 67.0 | 26 | 26 / 26 | 2 | 9 / 7 / 7 / 3 | 100% | 0 |
| 4 / 905 | 43.6 | 28 | 27 / 27 | 0 | 7 / 5 / 8 / 7 | 100% | 1 |
| 1 / 1352 | 80.3 | 18 | 18 / 18 | 2 | 8 / 4 / 3 / 3 | 87.8%* | 0 |
| 2 / 1353 | 72.9 | 26 | 26 / 26 | 2 | 13 / 4 / 8 / 1 | 100% | 1 |
| 4 / 1355 | 40.7 | 28 | 26 / 26 | 1 | 9 / 6 / 7 / 4 | 100% | 0 |

\* Single-worker percentages were measured before the fixture lowered demand during committed work after 75 seconds. Both workers finished their last deliveries. All four multi-worker runs reached satisfaction naturally. No search exhausted its budget in these six runs. Three searches ended without digging when the colony reached satisfaction. Both stall alerts cleared. No fixture detected a stale reservation, overlap, abandoned load or excavation outside the radius.

The single-worker run with seed 902 spread activity across four quadrants, compared with three in the original run below. It completed fewer deliveries. Sampling a uniform heading does not guarantee uniform excavation or increased throughput. Wall availability, traffic and worker position still matter.

### Targeted checks

- From one position south of the queen, 1,200 headings populated every 30-degree bin with 77 to 115 samples. A forced northward search passed the queen without changing heading. The minimum center separation was 0.550 units.
- The short wall test stopped at 0.800 units. With a 4-unit budget the worker followed a corner and reserved eligible soil after 1.800 units. Both tests checked actual path length and side consistency.
- The asymmetric chamber test found the previously undeveloped north wall on the first attempt. With every relevant passage wall reserved, the worker made four searches without digging outside the permitted area.
- Autonomous excavation, front clearance, excavation return, Phase 6 traffic and the 1/2/4/8-worker benchmark with stall diagnostics passed. The eight-worker benchmark logged one stall alert.
- The standalone avoidance suite failed the high-speed pass around an oversized stationary collider. With a 20 ms timestep, the original and modified builds both stopped at (-0.10, -0.93). A temporary diagnostic copy continued past that assertion and passed the six other checks. The repository's avoidance test and general traffic mechanics are unchanged. Unity also logged a search-index startup exception in some batch projects.

## Original 156-degree search observations (before refinement)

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
