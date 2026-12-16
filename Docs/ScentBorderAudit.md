# Food scent recovery and border navigation audit

## What failed

An ant could reach the far side of a circular obstacle and still have no usable exit. In the original code, FollowScent moved first. At each comparison it tried weak recovery. That required both a minimum at or below 25% of the source scale and a rise of at least 10% of that scale. UpdateScentDirection suppressed reversals while bordering. MoveAlongBorder reserved the general clear-route exit for PI homing. It also let a clear cached goal veto loop failure, even when the current behavior had no way to take that route.

In nine seeded Play Mode trials the minimum observed while bordering was at least 95.3%. None reached the food approach. Four dropped into Exploring. The original general border validator also failed its first rectangular detour. Two additional issues became visible when measuring movement and re-entry, described below.

## Execution and handoff

All production changes are in `Assets/Scripts/AntMovement.cs`. FixedUpdate advances transit first, then allows excavation and the final portal approach to consume the step. Otherwise it updates vision and active sniffing. Visual steering takes precedence over investigation, followed by the behavior switch. A blocked food investigation transfers its detected source and direction into FollowingScent at BeginBorder. The investigation stops, so the next normal scent step can evaluate recovery.

MoveWithObstacles gives committed traffic maneuvers priority. Otherwise a blocked swept footprint starts a detour. BeginBorder compares clearance and goal alignment on the two tangents of the hit normal. A recent nearby failure favors the opposite side. MoveAlongBorder uses wall-relative probes, a corrected tangent and a local fan of swept alternatives. The traffic commit can limit, redirect or refuse the selected motion. It writes the kinematic body position synchronously. Border distance reads the actual before/after positions. FixedUpdate uses displacement for PI and deposition. Time.deltaTime in FixedUpdate is the physics interval. The ordinary scent timer, gradient confirmation and general goal timer have separate owners.

FollowScent gives TryExitBorderOnFoodScentRecovery first refusal on scheduled comparisons. WeakRecoveryReady preserves the original scale, minimum and rise tests. Zero local strength at a valid source still counts toward the minimum. The source may be temporarily out of range. A disabled, depleted, destroyed or foreign source cannot supply evidence. FollowScent releases an invalid detour and checks for another locally detectable source. The tracked source and minimum change together.

ConfirmFoodGradient samples at the actual endpoint of an ordinary scent step. BorderGoal with requireScentGradient uses four world-space samples and its existing magnitude floor. A forward antenna sample must improve on positive current scent. The candidate cannot point both backward along the current heading and inward against the local surface. No food position or obstacle bounds are used. A swept CircleCast in the current physics scene and MovementEndpointAllowed must both succeed.

The new probe length is the maximum of the movement step, direct sensing distance and the smaller of configured exit clearance and one comparison interval of travel. Defaults give 1.0 units at speed 2, between the 0.8 direct probe and 1.5 general exit distance. A grazing collider at 0.7 blocked confirmation. A collider centered 1.35 away allowed the shorter useful approach. Weak recovery keeps its previous full lookahead. The next movement always repeats normal collision and traffic checks.

Each direction must remain within roughly 20 degrees of the first confirmed sample (dot product at least 0.94). A new direction restarts the interval. Traffic adjustment, incompatible steering, loss of clearance, invalid samples, source changes and reversal invalidate confirmation. Exit requires the existing 0.3 seconds and at least max(0.25, twice physical radius) of actual travel. No serialized defaults changed. There is no re-entry cooldown.

ResumeFoodHeading calls EndBorder to clear the obstacle, cached goal, anchor flags, comparison timer and confirmation. The current tracked strength becomes the baseline. The validated world heading becomes currentDirection and is converted through InverseTransformDirection into generalDirection. FixedUpdate skips its usual displacement alignment on that handoff. The following tick uses TransformDirection. No second move or stale comparison occurs. The previous border heading remains available for failure fallback and is overwritten at the next entry.

## Additional findings and corrections

| Finding | Evidence and effect | Correction and validation |
|---|---|---|
| Lost surface at the edge of sensing | In two radius 0.7 approaches all three diagonal probes could miss. The 30 degree curl returned to the same position after 12 steps. Travel reached 29.2 with almost zero net orbit about the obstacle. The anchor could remain pending. | MoveAlongBorder rechecks the last inward normal with one step of extra reach on a miss. Anchor acquisition can settle after one sensing range of travel even without contact. Both approaches now exit after 2.08 units. |
| Compact loops and unusable clear goals | A small orbit can fit inside the 1.2 departure gate and finish well below the 6 unit travel gate. The smallest baseline trials showed over eight net rotations. The clear-goal veto was independently visible in source. | Retain the original travel/departure path. Also accept a signed turn of at least 305 degrees at defaults with at least four radii of travel (floor 0.25), matching heading and anchor proximity. Before ordinary departure, tighten proximity to at most two radii. Reset turn on anchoring or reversal. A clear heading alone no longer cancels failure. Enclosed circles failed at 0.94 and 0.98 turns. |
| Premature gradient exit during development | On the 30-unit wall a clear diagonal after 8.32 units pointed back into the wall. The ant re-entered after 0.28 units, reversed side and traveled another 24.36. | Reject simultaneous backward and inward alignment. The long wall and undersized gap now each have one entry, zero failures and lateral excursions of 15.62 and 3.72. |
| Steering and state leaks | Source inspection showed that a clear portal or excavation goal could feed an underlying home or trail exit, a prior traffic block could mask a tick with no legal fan candidate, and a post-move comparison could run after FailBorder changed behavior. No isolated live reproductions for these branches. | Require behavior steering for PI and trail exits. Clear the stale blocked flag when no candidate reached traffic. Stop FollowScent if movement changed the behavior. Portal, traffic, PI, trail and excavation regressions exercise surrounding paths. |
| Stale source and collection | Cached scent reads lacked a world check. Unavailable sources produced zero indefinitely. Physical contact changed state while leaving border cleanup until the next tick. | Validate world and source before sampling. OnTriggerEnter2D ends the detour on accepted contact. Disabled-source test and real trigger arrival pass. Portal departure and EndPassage retain existing world rebinding, transient reset and inventory handling. |
| Validation drift | Collection fixtures disabled workers despite the active-worker trigger guard. A detection fixture expected logs with logging disabled. The old border event check expected a homing reason for scent. | Enable the tested workers during synchronous physics simulation, enable detection logging in that fixture, and require the new reason. Prior failures in vision, trail following and detection cleared. Target arrival and capped event checks pass. |

## Preserved behavior and open questions

* Exploring, persistent search, FollowingNestScent and ReturningToFood have no general heading-clear exit. They rely on discovery, state changes, vision, arrival, scent loss or detour failure. The previous experiments deliberately restricted ordinary exits. Test an isolated straight wall with vision disabled for each behavior before changing those policies. A remembered-food vector alone does not authorize a direct exit.
* ReturningToNest requires a clear confirmed PI route and improvement over entry distance. Failure keeps the load. FollowingFoodTrail requires a viable local trail before resuming travel. Vision requires the full visible corridor. Investigation and dirt transport use their own objectives. The portal controller checks a clear approach segment and reservations independently. Dig start and transport pause cancel the relevant border commitment. Disable clears local navigation except during synchronous migration. Portal completion clears failed-side memory and cached local sources.
* Collider changes preserve side and progress. A forced adjacent-collider handoff passed. A single anchor can still miss complex loops, especially around composite seams and deep concavities. Test offset seams and U-shaped passages under opposing traffic. Passing bypasses ordinary border accounting. Adjusted movement keeps the selected heading and cannot trigger a loop on that tick. Wall-clock retry expiry continues while waiting. Long crowds could therefore change retry behavior.
* A local probe cannot certify the entire route. A second obstruction may legitimately start another detour. Strong gradients outside the tested speed, radius and fixed-step ranges, moving obstacles, many overlapping food sources and repeated transitions through dense traffic need longer observation. Direct scent comparison still samples the strongest local source. The border comparison stays source-specific.

## Executed validation

Unity 6000.6.4f1 ran headless Play Mode in isolated Temp projects. Circle trials used seeds 42 + angle at 0, 90 and 215 degrees, a centered obstacle at 2.5, food at 5, radius-100 scent, and a 15-second limit. These tests invoke FollowScent on scripted workers with synchronized Physics2D queries. Success means reaching within 0.35 of the scent source in FollowingScent. Harvest and delivery are measured separately in the live portal tests. Turns below are signed angular displacement around the center, so opposing circuits can cancel.

| Radius | Original result across three angles | Corrected time on border | Travel | Net turns |
|---|---|---|---|---|
| 0.12 | 0 reached, 8.29–8.45 absolute net turns | 0.66–0.86 s | 1.32–1.72 | 0.22–0.30 |
| 0.70 | 0 reached, two tight local curls and one abandonment | 1.04 s | 2.08 | 0.23 |
| 1.30 | 0 reached, three abandonments | 1.72–1.74 s | 3.44–3.48 | 0.28 |

All nine corrected cases reached the approach with one entry, one clear-gradient exit, no failed attempt, no full circuit and no detected penetration. The polygon, box, adjacent sticks, forced collider change, long wall, narrow gap, six independent ants and enclosed box passed. A 9.5-unit barrier with a 5.1-unit scent radius, speed 3 and 0.1-second comparison forced signal loss and passed the original weak exit. Separate checks cover minimum travel, rapidly changing directions, zero gradient, source changes, traffic interruption, rotated handoff, timer and baseline.

In PortalValidation the opposite-rim worker started underground. After clearing prior colonies' trails in the fixture, it entered on Entrance interior at (0.002, -0.980), exited in FollowingScent at (1.270, -0.142) after 1.84 units and 0.32 seconds of confirmation, and made two deliveries without first-trip abandonment. The outside-scent control also delivered twice. With old trails present the first attempt delivered twice without demonstrating a gradient exit, so delivery alone was insufficient evidence.

| Workers | Seconds | Ascents | Descents | Deliveries | Portal stalls |
|---|---|---|---|---|---|
| 1 | 60 | 23 | 23 | 23 | 0 |
| 2 | 60 | 39 | 38 | 38 | 0 |
| 4 | 60 | 41 | 37 | 37 | 0 |
| 8 | 60 | 90 | 85 | 84 | 0 |

Those are one final run's totals. An earlier eight-worker run recorded one stall and continued delivering. The harness checked physical separation, reservation conflicts, inventory accounting, world membership, cancellation and deposit clearance. Counts vary with simulation timing.

### Regression results and limits

The following runner modes passed during the update. Border, Portals and FoodScentRecovery were repeated after the final wall guard. The other suites exercised intermediate revisions. An initial AntAvoidance run copied an incomplete edit and failed compilation. The subsequent complete build and rerun passed. Some runs logged a UnityEditor.Search.SearchDatabase startup index exception outside the test code. Results below use the test assertions and process exit status.

| Area | Passed runner modes |
|---|---|
| Borders, clearance, sensing and arrival | default Border, FoodScentRecovery, ObstacleSensory, ShortRangeVision, TargetArrivalExperiment, NestApproach, ReturnHomeExit |
| Traffic, trails and investigation | AntAvoidance, FoodTrail, FoodTrailDetection, FoodTrailFollowing, AdvancedNavigationPhase 52, 53, 6 and return |
| Excavation and worlds | ExcavationReturn, AutonomousExcavation, QueenAnt including chamber runs with 1, 2 and 4 workers across two seed sets, UndergroundTerrain, WorldMembership and Portals |

Two runner modes failed.

* **WorldLayers** passed coincident-coordinate physics, peer, vision, smell, grid, switching, background simulation, unloading and saved-world ascent checks. Its final assertion requires eight deliveries in 45 seconds. In isolated copies with seed 492 before scene load, the working scene delivered 4 before and 4 after. The committed scene delivered 1 before and 4 after. All four updated workers had ascended twice with one delivery each and zero reported portal stalls. A separate 90-second observation of the working scene reached 12 deliveries. This shows continued cycling but leaves the throughput requirement unmet. The working scene already included an extra rock and food moved from x=7.69 to x=19.66. Neither the working scene nor the 45-second acceptance threshold was edited. Profile time to discovery, harvest, return and deposit separately before tuning this benchmark.
* **FreshFoodScent** throws when reflecting the removed hadDetectableFoodScent field. The earlier experiment was explicitly superseded in BorderFollowing.md. Its expected immediate encounter exit conflicts with the current recovery tests. The historical test was left intact.

### Files and reproduction

Production changes cover FixedUpdate, OnTriggerEnter2D, FollowScent, weak and gradient recovery helpers, GetCurrentFoodScent, BeginBorder, EndBorder, BorderGoal, BorderScent, MoveAlongBorder, loop arming, NavigationStatus and LogNavigationEvent. The existing AntMovementEditor already displays NavigationStatus. No scene, prefab, physics layer, portal implementation, traffic solver or serialized tuning was changed.

Under `Tools/Validation`, BorderValidation adds seeded circles, enclosed goals, a large weak-scent detour, irregular polygon, wall entry limits and corrected event assertions. FoodScentRecoveryValidation adds the negative gates and handoff checks. PortalValidation adds first-discovery and repeat-trip controls. ShortRangeVisionValidation, FoodTrailFollowingValidation, FoodTrailDetectionValidation and TargetArrivalValidation correct fixture setup. BorderFollowing.md links to this audit.

From the project root, run each command separately. The validation script uses an isolated copy. The additional paired scene observations above were one-off Temp experiments.

```powershell
& .\Tools\Validation\Run-BorderValidation.ps1
& .\Tools\Validation\Run-BorderValidation.ps1 -FoodScentRecovery
& .\Tools\Validation\Run-BorderValidation.ps1 -Portals
& .\Tools\Validation\Run-BorderValidation.ps1 -WorldLayers
```

### Manual Unity checks still recommended

1. Use a disposable scene copy. Start one Explore worker in Basement 1 on the opposite rim from an infinite surface sugar cube. Place the cube 3.5 units from the entrance center with scent radius 8. Start with no existing food trails. Keep the entrance solid and retain normal vision.
2. Enable Debug Navigation Events for that worker and filter the Console for `[Navigation ant=`. Watch the Inspector for entry behavior, side, collider, travel, anchor, net turn, distance to anchor, loop arming, current and minimum signal, weak thresholds, gradient, swept clearance, confirmation, rejection reason, attempts and last exit. Events are capped. A healthy trace shows the same entry ID on BorderEntered and BorderExited, FollowingScent in Direct mode, and Clear food scent gradient. Earlier clear visual contact may validly take over.
3. Follow the worker through physical collection, descent, temporary deposit, re-ascent and a second delivery. Repeat with radius 2 from the near side. Check world-local inventory, reservations and clear space around the entrance.
4. Replace the obstruction in the travel path with ordinary solid circles of radii 0.12, 0.7 and 1.3 on the obstacle layer. Keep food inside passive sensing range and beyond vision. Try several angles and check for a single entry without abandonment. Enclose the signal to observe loop failure. Repeat with a long wall, narrow opening and offset composite seams.
5. Repeat the independent obstacle layout with 2, 4 and 8 active workers. Observe passing and yielding, simultaneous opposing arrivals and any stalls across several minutes. Live multi-worker circle traffic, composite seam stress, interactive scene inspection and long-duration performance profiling were not run. The six-worker scripted test establishes independent state only.
