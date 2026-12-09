# Nest approach and local trail correction

## Findings

Native Unity probes reproduced missed acquisition at 1.2 units with visionRadius=1.25: UpdateVision used a 90% acquisition radius (1.125), so entering the advertised visual radius did not necessarily acquire the nest. A second probe at one unit with a pending scan timer also retained no target. Inbound FollowingFoodTrail was already eligible for nest vision, and visual navigation already ran before ordinary steering; the missing acquisition left the established trail in control. This permits a trail passing near the nest to carry an ant onward without a visual correction.

A separate probe reproduced an anchor inconsistency: with a nest at (5,3), vision targeted the nest object but Start initialized nestPosition to (0,0). CheckNestArrival returned false next to the actual entrance. The saved SampleScene nest is at the origin, so this additional bug does not explain that scene's particular sighting. No trace or visual replay of the originally observed ant was available; these are reproduced mechanisms, not a claim to identify its exact sequence.

Traffic retained a fixed passing reference until the navigation direction changed about 75 degrees. Near an entrance, the visual bearing can turn considerably over a small displacement while the old passing reference still points past it. Outgoing initial trail selection also fell back to the current/random heading when the home vector was near zero, despite existing remembered-food information, and did not exclude locally visible trail choices leading straight back into the entrance.

## Targeted changes

AntMovement.cs:

- NestVisualAnchor supplies one shared entrance object (existing NestStorage, falling back to NestScent). Initialization and actual arrival verification use this entrance; arrival radius and deposit behavior are unchanged. This does not steer PI toward actual coordinates outside vision or overwrite movement estimates.
- Returning ants acquire the nest at the full configured vision radius. While the known entrance is in that radius, UpdateVision performs its bounded LOS check each controller tick instead of waiting for the scan timer. Food acquisition keeps its previous 90% hysteresis and scheduled local candidate scans. There are no new scene searches.
- Existing ReturnToNest, FollowingNestScent, ShouldBeHome and inbound trail relevance remains. Loaded moving ants also retain nest relevance defensively if their behavior/trail-polarity transition has not yet caught up. Collecting, AtNest and Resting are excluded from this defensive moving-state rule.
- The existing visual override suspends normal trail, PI and scent-direction experiments, follows the visible entrance and uses the existing arrival/deposit path. Full physical corridor checks still gate border exits. LOS loss still clears visual contact and resumes the previous navigation behavior; remembered paths are not substituted for actual visual contact.
- Near-zero initial outbound trail polarity can use rememberedFoodDestination + homeVector rather than a random departure heading. If the entrance is locally visible and the ant has left its existing arrival region, local outward polarity and sample-corridor checks reject choices that immediately re-enter the entrance. Continuous candidates are still required. A committed outbound trail whose only viable local continuation returns into the visible entrance is abandoned through the existing failure/fallback mechanism, retaining food memory when available. The check uses a current vision query, not globally known nest coordinates or trail destination knowledge. Homeward bends elsewhere remain valid.

AntMovement.Traffic.cs:

- During visual nest navigation, a passing reference is completed/rebased when the objective bearing changes by roughly 30 degrees instead of the ordinary 75-degree threshold. Fixed keep-right reference, bounded duration, safe yielding/backing, peer separation and final continuous collision checks remain. Visual food traffic and ordinary traffic thresholds are unchanged.

No pheromone grid, deposition, reinforcement, evaporation, concentration, threshold, arrival radius, scene/prefab tuning, navigation state, or centralized route-optimization code was changed in this correction. Inefficient trail cells remain available and naturally evaporate when no longer reinforced. Physical constraints can still require a temporary detour or yield.

## Validation

Tools/Validation/NestApproachValidation.cs adds eight native Unity 6000.6.4f1 Play Mode groups:

1. Full-radius nest acquisition with an intentionally pending scan timer in all four returning modes.
2. Twelve approach directions with home vectors deliberately pointing away from the nest. All deliver using the unchanged 0.3 fixture arrival radius; PI changes only by actual displacement before the existing arrival reset.
3. An established trail passes 1.2 units from the nest and extends over ten units beyond it, with an inaccurate home estimate aligned with the bad branch. Visual navigation overrides it and delivers before following the overshoot. Remote cells receive no new reinforcement and later evaporate through the existing decay method.
4. A stationary ant obstructs the approach to the entrance. The loaded ant passes without overlap and deposits normally.
5. A stick occludes the nest; no target is acquired through it. Perimeter movement exposes a reachable approach, preserves physical clearance and delivers.
6. A non-origin nest initializes and verifies arrival at the same entrance used by vision and deposits normally.
7. Outgoing initial polarity uses food memory at zero PI and rejects an immediate return toward a locally visible entrance after departing it.
8. A locally continuous outbound branch returning into the visible entrance is abandoned for the remembered-food task. Its pheromone values are not deleted.

Run Tools/Validation/Run-BorderValidation.ps1 -NestApproach. Logs are Temp/NestApproachProbe.log and Temp/NestApproachValidation.log. Tests construct isolated runtime fixtures and controller ticks; they do not replay the user's scene. The tests deliberately align the inefficient ribbon's cell centers with its near-nest path, so the ant actually enters sight range instead of drifting outside it under normal trail centering.

All eight new groups and 78 existing regression groups passed (86 total). Additional existing suites cover vision/physical collection and delivery, traffic/lanes, sensory obstacle regressions, self-trail prevention, trail commitment, active sensing, return-home detours and loop fallback, food-scent recovery, trail following/deposition/evaporation, and ant collision safety. Logs are Temp/NestFix-*.log. Compilation has zero errors and nine pre-existing obsolete-API warnings. The legacy evaporation fixtures now use an explicit reference rate or derive full-expiry time from the configured rate, so the user-tuned code default (0.01 / 4) and saved-scene rate remain untouched. The legacy loaded-detour fixture now places its actual NestStorage object at its expected (8,3) entrance, instead of using a conflicting world-origin object.

## Limits

The original rare event's exact timing, unsaved Inspector settings and traffic arrangement were not captured. No long-running visual scene replay or colony-scale performance benchmark was performed. Nest visibility still uses the existing entrance point, not arbitrary parts of a nest sprite. A genuinely occluded/out-of-range entrance cannot override a trail. Multiple-nest assignment and dynamic relocation of the entire PI/landmark reference frame are outside this change; actual visible arrival uses the entrance object, while existing movement-estimation rules continue normally.

Local departure sensing cannot identify a branch that loops back only after leaving sight range. Existing trail continuity, commitment, failed-segment suppression and loop-failure fallback still apply. No global route quality is inferred or stored. No Inspector changes are required.
