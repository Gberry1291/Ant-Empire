# Obstacle/sensory regression and trail lifetime

## Findings before changes

A native Unity probe reproduced a sensory override during an existing food detour: border=True, food strength=0, investigation=True, sampled direction=(0,-1). TryStartActiveSniff allowed a new investigation during FollowingBorder. FixedUpdate then dispatched TryInvestigateScent instead of FollowScent, bypassing the existing scent-recovery evaluation. The generic investigation goal-clear exit could release the detour under the reason "Investigation route clear". The two initial center-approach probe runs reached food, but used this incorrect exit rather than food-scent recovery. The user's reported 75% failure rate was not statistically reproduced.

Code inspection also found that ClearVisualContact(true) resumed exploration when a food-scent ant lost vision with zero passive scent, even during an active detour. It replaced the original scent intention with the executed tangent. A dedicated transition test now protects this case. A local food-trail detection could also change behavior during a committed food detour.

The existing UpdateScentDirection already separates border sampling from ordinary scent reversals. It remains unchanged. The regression involved routing around that protected path, rather than a missing reversal guard inside it. Traffic with no peers does not inject passing steering. Inner/outer lanes maintained contact and rounded both ends in the new tests; no lane geometry change was needed.

## Targeted changes

- AntMovement.Sensing.cs: do not begin a fresh sensory investigation while following a border. When an existing food investigation encounters a solid, transfer its locally sampled FoodScent reference and approximate direction to FollowingScent before border entry. End that investigation so normal perimeter movement and scent-recovery sampling run without its timeout or generic exit. ActiveSniffSensor returns the strongest sampled source reference as well as its approximate direction; it never supplies source coordinates for steering.
- AntMovement.cs: losing vision with zero scent preserves a border-following ant's food state and original intention. New trail acquisition waits until an existing detour finishes. Food-scent recovery retains its original minimum/recovery thresholds and gradient sampling, and now also requires a swept physical corridor clear for the existing borderExitClearance/obstacle lookahead. This prevents a stronger scent on the blocked side from releasing a detour into the same stick.
- Corner/tangent selection, border sides, preferred clearances, keep-right movement, return-home exits, failed-detour memory, loop detection, and path integration formulas remain unchanged. Existing visibility/full-body route checks remain in place. A clear visual route or physical target arrival can still end the detour.
- PheromoneGrid.cs and Assets/Scenes/SampleScene.unity: reduce the linear Food Trail decay rate by three. No deposition strength, reinforcement, concentration cap, detection threshold or other pheromone channel is changed.

## Effective evaporation values

The code default is 0.01 / 3 strength units per second. The saved scene value is 0.0033333334, replacing 0.01. A search of all saved Assets scenes, prefabs and assets found one serialized Food Trail rate and updated it. No new Inspector control or runtime multiplier is introduced. Inspector values in an already loaded/unsaved scene should be checked after reloading the saved scene.

Linear decay remains strength = max(0, strength - rate * elapsed), with the existing very-weak-value cutoff. A 0.25-strength cell stays at or above a 0.05 threshold for approximately 60 seconds instead of 20. A full-strength cell stays usable for approximately 285 seconds instead of 95. All usable lifetimes scale by three at unchanged starting strength and threshold; reinforcement can extend them further. Values at or below the existing 0.001 cutoff still become zero.

## Validation

The new Tools/Validation/ObstacleSensoryValidation.cs runs in native Unity 6000.6.4f1 Play Mode in the isolated Temp/BorderValidation project. Its seven groups cover:

1. No new sniff/trail takeover during a food detour; zero-scent visual loss retains state, source, mode and heading.
2. A pre-existing extended food investigation hands its sampled source to committed perimeter navigation.
3. Food recovery strength is evaluated while blocked, but only a clear gradient route exits.
4. Six forced-side approaches (three initial offsets, both perimeter directions) round both ends using inner/outer lanes. All reached food, experienced zero scent on the detour, and recorded zero food-scent reversals or new border entries after the initial entry. Each exited with Food scent recovered.
5. Six natural approaches from exploration at +/-30 degrees and three offsets exercise sniffing, passive handoff, automatic border entry and visual approach. All reached food.
6. Two consecutive sticks, with the second extending farther, produce two obstacle encounters and reach food.
7. The 0.25/0.05 usable lifetime changes from 20 to 60 seconds. Large and small evaporation steps agree.

Run Tools/Validation/Run-BorderValidation.ps1 -ObstacleSensory. Logs: Temp/ObstacleSensorProbe.log and Temp/ObstacleSensorValidation.log. The fixed-side tests control the initial side to cover both paths; the natural cases let the controller choose. Food reach in these fixtures is measured by actual proximity to the food collider; the existing vision suite separately exercises physical collection and delivery.

All seven new groups and 61 existing regression groups passed (68 total). Existing native suites were also run for scent recovery, loaded return-home stick detours and loop fallback, inner/outer traffic passage, first-ant self-trail exclusion and established inbound/outbound use, extended sensing, vision/contact loss, food collection/delivery, trail routes, evaporation/deposition and local detection. FoodTrailValidation's full-expiry check now derives its elapsed duration from the configured decay rate instead of assuming the old 200-second bound.

Compilation passed with zero errors; nine existing obsolete-API warnings remain. No visual replay of the user's exact scene, long-running failure-rate measurement, exhaustive approach-angle sweep, arbitrary maze test or colony-scale benchmark was performed. Local navigation and existing loop-failure recovery remain bounded heuristics. Unsaved Inspector changes in the user's editor were not inspected or overwritten.
