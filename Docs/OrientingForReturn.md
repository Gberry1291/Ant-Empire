# Orienting for return

## Behavior

Only a positive FoodSource.RequestFood result starts this phase. CollectFood keeps the existing load, destination memory and trail generation snapshot. It clears food vision, samples the local trail and asks TryBeginFoodTrailFollowing for the actual inbound direction chosen by TrySelectFoodTrailDirection. This uses the existing three continuity samples, homeward polarity, local clearance and failed-segment memory. A stronger peak toward the food cannot by itself choose the departure direction.

Otherwise the worker uses its normalized world-space homeVector. If that vector is exhausted it keeps its physical facing and hands off to the existing arrival logic. No nest position enters the turn calculation.

FixedUpdate handles the phase before portal approach, vision, sniffing and normal steering. OrientForReturn uses Mathf.MoveTowardsAngle on the actual Rigidbody2D rotation, with local +Y as forward. It applies the same angle to the transform and body and derives currentDirection and generalDirection from the new facing. This matters because the last translation heading can differ from the displayed facing. The turn uses Time.deltaTime in FixedUpdate, which is the simulation step. It ends within the configured tolerance. The next step belongs to the usual return controller.

The target stays fixed during the turn. At handoff a trail is checked once against the original generation snapshot and local selector. If the grid disappeared or the selector no longer supports the committed direction (dot product below 0.99), the worker finishes facing its PI bearing. There is no repeated strategy search. A valid route retains its heading through the first return step, then normal sampling resumes. Physical obstruction of a PI direction is handled by ordinary movement and border following.

The turn requests zero translation. Peers can sense the worker's full footprint and committed departure direction. Loaded priority still applies. The traffic solver can accept a retreat request or correct unsafe separation. A safety step pauses rotation and updates PI only for real swept displacement. A PI target then reflects the new position. The turning phase skips both pheromone paths, travel counters and the ordinary displacement update. The first actual return segment resumes the existing deposition spacing.

## Inspector

On an AntMovement component expand **Ant simulation settings → Return Orientation**. Return Orientation Speed defaults to 90 degrees per second and Return Alignment Tolerance defaults to 5 degrees. Navigation Status shows the behavior, strategy, world heading, remaining degrees and traffic interruption. The portal objective also shows the turn while it takes priority.

## Changed files

* Assets/Scripts/AntMovement.cs — AntState, CollectFood, TryBeginFoodTrailFollowing, FixedUpdate, OrientForReturn, relative heading and angle helpers, serialized settings and NavigationStatus.
* Assets/Scripts/AntMovement.Traffic.cs — NavigationIntention and CommitAntAwareMovementWithTrafficBudget expose the committed direction and limit motion to safety work during this phase.
* Assets/Scripts/AntMovement.Portals.cs — ImmediateObjective reports the phase.
* Tools/Validation/AdvancedNavigationValidation.cs — CheckOrientation, CheckInterruptedOrientation and ReturnTrail cover the new turn and handoff.
* Tools/Validation/TargetArrivalValidation.cs — The arrival test waits for orientation after a real collection trigger.
* Tools/Validation/PortalValidation.cs — The continuous test counts observed turns while validating repeated deliveries.
* Tools/Validation/AntAvoidanceValidation.cs — The stationary oversized worker now has zero speed so the solver knows it is stationary.

## Unity validation

Isolated headless Unity 6000.6.4f1 Play Mode, 0.02-second steps, default settings. The angle tests call the worker's FixedUpdate synchronously. They check body and transform agreement, direction, shortest arc, speed limit, fixed position, load, PI and deposition. The reversal case places an obstacle in the return path and checks border entry after alignment.

| Initial difference | Arc traveled | Time | Remaining |
|---|---:|---:|---:|
| +45° | 41.4° | 0.46 s | 3.6° |
| −90° | 86.4° | 0.96 s | 3.6° |
| 180° | 176.4° | 1.96 s | 3.6° |

The return-trail suite also exercised a failed pickup, orientation on a previous worker's deposits, an established ribbon with a stronger outbound side, evaporation during the turn, first-step heading retention, and a seeded higher-priority retreat request followed by resumption.

The live portal test used infinite sugar and workers starting underground. These are counts from the final 60-second run for each group. The editor samples less frequently than the physics simulation and may miss very short turns. A loaded worker may still be in transit at the cutoff.

| Workers | Turns observed | Deliveries | Portal stalls |
|---|---:|---:|---:|
| 1 | 13 | 13 | 0 |
| 2 | 25 | 24 | 0 |
| 4 | 42 | 41 | 0 |
| 8 | 53 | 52 | 3 |

An early implementation treated loaded orienting ants as stationary for right of way. The eight-worker run exceeded the 15-second delivery-gap limit. Keeping loaded priority and exposing the committed departure direction resolved that failure in subsequent runs. Temporary waits remain possible. The final run passed separation, reservation, load accounting and continuous delivery assertions. Both entrance-scent controls completed two deliveries.

The default border, FoodTrail, FoodTrailDetection, FoodTrailFollowing, ShortRangeVision, ReturnHomeExit, TargetArrivalExperiment and AdvancedNavigationPhase 6 and return suites passed during development. The final emergency separation change was followed by reruns of Portals, both advanced phases listed here, FoodTrailFollowing and TargetArrivalExperiment. No interactive visual review or long-duration stress test was performed. The tests use centered circular worker footprints as in the project scene.

AntAvoidance initially gave inconsistent results for a high-speed mover passing an unstepped worker configured with positive speed. After giving the stationary fixture zero speed, the unchanged passage and clearance assertions passed in two isolated projects.

For visual review, select a worker during collection, slow Play Mode and watch its local +Y axis and Navigation Status while the load changes. Check that the center stays fixed through the turn, the remaining angle decreases and the trail begins only with actual return travel. Repeat after a trail is established and near a blocking wall.

Run the focused validation from the project root with the existing runner.

```powershell
& .\Tools\Validation\Run-BorderValidation.ps1 -AdvancedNavigationPhase return
& .\Tools\Validation\Run-BorderValidation.ps1 -Portals
```
