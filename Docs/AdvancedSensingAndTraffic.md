# Phases 5.2, 5.3 and 6: sensing, trail commitment and traffic

Implemented sequentially, with native Unity Play Mode validation and a separate scoped Git checkpoint after each phase. The pre-change checkpoint is eb30891; Phase 5.2 is 77db9bb and Phase 5.3 is c7ab0ea. Phase 6 uses the commit titled "Organize local traffic with bounded keep-right passing". Unrelated assets, scenes and prefabs were not staged or rewritten.

## Phase 5.2: extended active sensing

AntMovement.Sensing.cs contains a bounded sensor and temporary investigation override. The existing exploration sniffDepth remains a frontier-grid scan depth; activeSensorySniffRadius is an independent world-space range. Stationary exploration sniffing samples when its existing sniff timer completes. Other relevant moving behaviors may sample on the sensory cooldown.

Each sniff prepares 48 sample points (three rings, sixteen angles), rejects obstructed sample segments using the existing permanent-obstacle filter, and evaluates existing scalar food/nest scent functions or Food Trail grid values. FoodScent registers enabled sources once, avoiding an allocating scene search for each sniff. Source coordinates are never returned as a steering goal. This is a finite local approximation of overlapping sensory and scent radii, not an exact overlap oracle.

Food seekers investigate food or a trail; homing ants investigate nest scent. Existing passive scent prevents unnecessary extended investigation. Established trail followers do not start investigations. A temporary approximate direction overrides steering without changing the underlying behavior state, using normal obstacle and ant collision handling. Investigation ends on relevant passive detection, visual acquisition, task change, six seconds, or 1.5 sniff radii of actual travel. Failure adds a small local failed-direction suppression and cooldown. A confirmed clear investigation route can release border following using the existing minimum-travel and confirmation gates. Border failure also terminates investigation.

## Phase 5.3: established trail commitment

Task-dependent precedence is vision, viable established trail, relevant scent, estimated/remembered navigation, exploration. Scent and remembered-food behaviors only join a trail if continuous local samples establish a usable direction. Loaded homers can join using homeVector; unloaded seekers use -homeVector. Near-zero estimates retain the existing heading fallback.

While a trail is viable, local food-scent awareness updates trackedFoodScent without invoking scent steering, reversal experiments or a behavior switch. Vision retains first priority. Direction selection still samples sixteen headings and requires three above-threshold points plus physical route clearance. Commitment and continuity dominate after the initial home cue fades; curves may legitimately lead toward home. The centering adjustment acts only laterally and is clamped, rather than repeatedly pulling toward a strongest cell.

Loaded inbound followers use the existing FollowingFoodTrail state with a temporary polarity flag. They retain their load, integrate only actual displacement, deposit along every actual return segment, recognize existing nest arrival, and retain nest vision. Food contact cannot replace an existing load. On bounded trail failure they resume nest-scent or PI homing. Outbound failure prefers currently detectable food scent, otherwise a remembered-food task or exploration. Existing failed-segment suppression and single-anchor circuit detection remain. Acquiring an established trail cancels any competing extended investigation.

## Phase 6: local traffic

AntMovement.Traffic.cs replaces the old reactive separation/heading feedback inside the shared movement commit. Navigation intention, temporary traffic adjustment, and final safe displacement are separate. Scent goals, homeVector, remembered destinations and trail polarity are never overwritten by traffic.

Potential crossing/opposing encounters establish a passing peer and fixed original navigation reference. World-space right is (reference.y, -reference.x). Both ants prefer their own right. Passing pressure falls as lateral separation becomes adequate; steering remains smooth. A maneuver ends when the peer clears/disappears, the route turns substantially, the task/visual task changes, arrival occurs, duration expires, or displacement exceeds a bound. Yielding and timeout retries are bounded. Same-direction ants reduce step length according to free following space and do not receive an automatic lateral push. Stationary collectors/resting ants remain detectable and passable where space permits.

When the preferred route is blocked, a fixed small emergency fan checks safe alternatives about the unchanged reference. Stable pair identity selects the ant allowed to try the alternate side; the other can yield or back out of a one-ant-wide corridor without changing its navigation goal. This is local collision resolution, not route planning. Initial overlaps use deterministic outward separation; the existing continuous safety checks prohibit deeper overlap.

Opposing trail traffic uses its committed trail direction as reference. The lateral offset remains small; active passing reduces trail-centering correction, and normal centering resumes afterward. No new grid channels or lane objects are created.

Border side -1 means wall on the right and the original inner clearance. Side +1 means wall on the left and outer clearance equal to the original clearance plus twice the ant footprint radius plus a separation margin. Side/front probes cover the wider clearance. If the outward space is blocked by another solid, preferred clearance falls back to the original corridor. Existing corner/tangent selection, food-recovery exit, return-home exit, trail reacquisition, loop detection and safety exits remain.

Every committed movement, including border steps, still passes continuous ant/solid checks and endpoint checks before the sole kinematic body-position write. Saturated query buffers yield conservatively. Waiting contributes no fabricated displacement, pheromone distance or PI progress.

## Scripts and tooling

- AntMovement.cs: sensory update hooks; task-dependent trail commitment/inbound support; loaded food-contact guard; shared traffic calls; preferred border clearance.
- AntMovement.Sensing.cs and .meta: active sensor and bounded investigation, as another part of the existing AntMovement component.
- AntMovement.Traffic.cs and .meta: intention-based traffic and lane clearance, as another part of AntMovement.
- FoodScent.cs: enabled-source registry only; attenuation and depletion calculations unchanged.
- AntMovementEditor.cs: selected-ant sensory and traffic status. Existing vision, trail and landmark displays remain.
- Tools/Validation/AdvancedNavigationValidation.cs: focused tests for the three new phases.
- FoodTrailFollowingValidation.cs: updated intentional priority expectations, retaining collection/delivery and route regression scenarios.
- AntAvoidanceValidation.cs: direct motor fixtures now align their home intention with their supplied movement command.
- Run-BorderValidation.ps1: adds -AdvancedNavigationPhase 52, 53 or 6.
- Assembly-CSharp.csproj: local generated-project includes for the two partial source files; Unity regenerates this file automatically. It is not part of the scoped source checkpoints.

PheromoneGrid, GridCell, NestScent, ShortRangeVision, landmark memory, home-vector integration formulas and behavioral task selection were not redesigned.

## Inspector defaults

Open "Ant simulation settings" on the existing AntMovement component. New fields take their code defaults; existing serialized tuning values remain as configured.

| Setting | Recommended starting value | Meaning |
|---|---:|---|
| activeSensorySniffRadius | 4 | Physical sensory sample range; independent of sniffDepth |
| activeSniffInterval | 3 s | Minimum interval between extended attempts |
| activeSniffThreshold | 0.02 | Minimum scalar sample strength |
| sensoryInvestigationTimeout | 6 s | Also bounded to 1.5 sniff radii of actual travel |
| showActiveSniffRadius / logSensoryEvents | false | Optional sensory gizmo and transition messages |
| antDetectionRadius (existing) | 0.8 | Local traffic anticipation range |
| antSeparationClearance (existing) | 0.02 | Extra space beyond combined collider footprints |
| antAvoidanceStrength (existing) | 1.5 | Keep-right lateral steering strength |
| passingCommitmentDuration | 2 s | Maximum time for one passing attempt |
| sameDirectionFollowingDistance | 0.35 | Desired free space ahead beyond collider footprints |
| preferredTrafficLaneOffset | 0.2 | Small rightward passing separation preference |
| outerObstacleLaneMargin | 0.04 | Added to two footprint radii for outer-lane separation |
| trafficYieldDuration | 0.25 s | Brief blocked-movement yield and timeout retry interval |
| logTrafficEvents / showTrafficDirections | false | Transition messages and cyan intention/magenta execution gizmos |

Existing trail settings remain: detection radius 1.5, threshold 0.05, interval 0.4 s, initial home influence 6, ongoing home influence 0.35, directional persistence 2.5, strength influence 1, sample distance 1 (at least one cell), reacquisition timeout 6 s. No additional commitment tuning controls were needed.

At a default footprint radius of 0.15 and border clearance of 0.1, preferred surface gaps are 0.1 inner and 0.44 outer. Match physicalRadius to the actual scaled physical body; large food-detection triggers should not be used as artificially huge ant bodies. Existing collider-size safety remains conservative.

## Unity configuration

No new components, prefab objects, roads or lane layers are required. Keep AntMovement and its kinematic Rigidbody2D. Keep ant contact colliders enabled on the Ant layer (currently layer 3), included by antLayer; the named Ant layer is also included automatically. Other ants remain excluded from permanent obstacle sensing. Food collection still requires working trigger contacts and the existing food collider/FoodSource setup. Keep relevant Physics2D layer interactions enabled.

Sticks/rocks need non-trigger Collider2D shapes on the configured obstacle mask (currently layer 6). Scent/vision sniff blocking uses that same solid mask. Keep the existing grid and enabled NestStorage/NestScent references. No scene/prefab configuration was changed automatically.

## Validation results

Native Unity 6000.6.4f1 batch-mode Play Mode validation ran in an isolated Temp/BorderValidation project, using actual runtime scripts, Physics2D queries and kinematic body movement. Tests construct fixtures and invoke controller ticks; they are not a visual play-through of the user's scene. The user's open editor was not used or closed. dotnet compilation also passed with zero errors and nine existing obsolete-API warnings.

| Suite | Passed groups | Coverage |
|---|---:|---|
| Phase 5.2 | 5 | Extended food -> investigation -> passive -> vision, actual PI; blocked samples; loaded nest relevance; trail investigation; bounded failure/unrelated tasks |
| Phase 5.3 | 3 | Trail over scent and investigation; scent fallback; inbound polarity/load/contact safety/reinforcement/PI/nest vision/homing fallback; no-trail homing |
| Phase 6 | 8 | Keep-right/cleanup; fast follower/stationary collector; opposing inbound/outbound trails; blocked outer lane; timeout/arrival cleanup; actual opposing stick border lanes; one-ant-wide back-out/passing; six simultaneous nest deliveries |
| Existing ant avoidance | 7 | Head-on; high speed/large stationary collider; overlap recovery; opposing border steps; six-ant crossing; all moving behaviors; sequential high-speed sweeps before physics sync |
| Existing trail following | 10 | Initial polarity; side join; curved/homeward legs; gaps/evaporation/failure suppression; stick ribbon; confirmed exit; physical border reacquisition; isolated patch; circuit; vision/collection/reinforcement/delivery |
| Existing return-home exit | 3 | Progress/confirmation/clearance gates; loaded stick detour and PI; loop-failure fallback |
| Existing food-scent recovery | 4 | Recovery thresholds, local gradient, stale-baseline protection and unrelated exits |
| Existing vision | 17 | Radius/LOS/target validity, task relevance, border route clearance, scent fallback, physical collection/delivery and movement integration |
| Existing trail detection | 4 | Local cell-edge range/threshold/direction, interval and transition logs, sparse-trail task preservation, movement/PI comparison |
| Existing trail deposition | 4 | Bounded deposition, actual path/distance, evaporation and loaded return |

All 65 test groups above passed. Final logs are under Temp/Final-*.log. A transient Unity startup termination occurred before a test entry point; it was retried. No such aborted run is counted as a passing test. The new traffic and inbound tests were rerun after integration fixes.

Reproduce individual checks with:

    powershell -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -AdvancedNavigationPhase 52
    powershell -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -AdvancedNavigationPhase 53
    powershell -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -AdvancedNavigationPhase 6

Existing flags include -AntAvoidance, -FoodTrailFollowing, -FoodScentRecovery, -ReturnHomeExit, -ShortRangeVision, -FoodTrail and -FoodTrailDetection. Run sequentially because they share the isolated project.

## Limits and recommended manual checks

Finite sniff samples can miss a tiny scent region between sample directions. They sample existing isotropic scent fields and block rays to sensory sample positions; this does not add scent diffusion or change FoodScent's propagation model. The enabled-source registry avoids repeated scene searches, but sampling cost still grows with the number of active food sources.

Traffic remains local: dense enclosed jams with nowhere to retreat cannot be guaranteed solvable, and pair priority is stable for the current runtime rather than a saved global ranking. The single trail circuit anchor cannot recognize every complex loop. Depleted sources stop emitting scent and remain unavailable to vision/collection; trails without a usable destination expire through bounded reacquisition/circuit fallback rather than gaining omniscient depletion knowledge. No colony-scale performance benchmark or long-duration visual simulation was performed. Existing exploration/scent code still contains allocations outside the new reusable sensor/traffic paths.

In the actual scene, watch a lone explorer and an extended food investigation, then inspect straight, curved, homeward-bending and multi-stick trails. Verify that food/nest scent does not steal viable trails, but target vision does. Let trails evaporate or deplete food and confirm bounded fallback. Test head-on and fast/slow pairs, opposing loaded/unloaded trail traffic, both wall-side lane assignments, and a narrow passage with an opening for backing out. Increase ant count around food/nest and watch for clipping, repeated goal reversals, circular movement, stalled borders and repeated reacquisition. Use the selected-ant status and optional event logs/gizmos; confirm waiting produces no PI or deposition progress. Simultaneous physical food collection under heavy crowding still deserves a visual scene test; automated coverage includes physical collection/delivery plus separate six-ant simultaneous loaded delivery and crossing scenarios.


## Return-trail correction (2026-11-16)

The original inbound join gate accepted any three-sample continuous candidate. Home alignment was only a score preference, so an ant could select its own new ribbon behind it when no homeward ribbon existed. Following/reacquisition also sampled that ant's continuing new deposits.

Each active Food Trail cell now has a generation assigned when it becomes nonzero. Reinforcing an active cell retains its generation; complete evaporation and later reactivation assigns a new generation. An ant captures the grid generation after successful food collection, before depositing. Inbound direction samples, occupancy and reacquisition consider only generations at or before that cutoff. Initial inbound joining also requires a positive homeward alignment greater than 0.25. No contributor identities, paths, age scans or extra Inspector settings are needed. Outbound sampling still uses the complete trail channel.

Consequently a first return on an empty grid uses the existing ReturnToNest behavior while creating its route. Later outbound and inbound ants can use that route. New cells from any ant after this ant collected food are conservatively excluded for this return trip; pre-existing reinforced cells remain valid. An established inbound trail that disappears cannot be replaced in its own validity checks by fresh deposits. Existing recovery timeout and failed-segment suppression remain; abandonment now returns directly to ReturningToNest, with normal scent/vision choices available on subsequent normal controller ticks. Deposition and evaporation strength/rate calculations are unchanged.

Additional isolated Unity Play Mode tests cover actual food collection/default return; first-ant movement, deposition and PI without self-following; subsequent outbound/inbound use; continued reinforcement during trail loss and fallback with load preserved; failed-segment suppression; cell reinforcement/evaporation/reactivation eligibility; and continuous candidates facing away from home. Run the six focused groups with Run-BorderValidation.ps1 -AdvancedNavigationPhase return. The existing Phase 5.3 fallback assertion now expects ReturningToNest directly.
