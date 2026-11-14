> Later behavior: [Phases 5.2, 5.3 and 6](AdvancedSensingAndTraffic.md) supersede the original trail priorities, inbound eligibility, and reactive avoidance described below. This document records the earlier phase.

# Phase 4: local food-trail following

## Behavior and navigation

AntMovement appends FollowingFoodTrail to its behavior states. It has three small internal phases: Approaching, Traveling, and Reacquiring. Existing exploration/sniffing/persistent-search ants can join when local detection reports a trail. Carried food, homing, collection and nest rest exclude joining. FollowingScent and ReturningToFood may sense trails but retain their existing target/task. There are no permanent roles.

Approaching uses the detector's local direction to reach the trail. Traveling samples 16 local candidate headings at the existing detection interval. Each candidate must have above-threshold pheromone at half, one and one-and-a-half sample distances, pass local obstacle clearance, and remain in the grid. This rejects isolated deposits and avoids continuously chasing the strongest nearby cell. The next trail cell's center provides a small centering correction; turns use the existing smooth steering. Movement slows during large trail turns to keep the ant on a one-cell ribbon.

Initial polarity uses -homeVector.normalized, falling back to currentDirection when the estimated home vector is near zero. It never reads actual nest/food coordinates. Home alignment has a dominant initial weight. After joining, that weight blends toward the smaller ongoing value over three sample distances of actual travel. Directional persistence and strength then dominate. Candidates that reverse the committed heading by more than about 104 degrees are rejected after joining; a curved route may gradually turn toward home without causing a polarity reversal. Intersections use the same continuity, strength, persistence and outward preference scores.

## Obstacles and other priorities

All movement uses MoveWithObstacles and the shared ant-aware collision commit. Border following remains a separate navigation override. FollowingFoodTrail gets its own exit: a viable continuous local trail must be under the ant, and its selected direction must pass the existing clear-goal, confirmation-time and minimum-border-distance checks. EndBorder("Food trail reacquired") then executes the existing safe step. The successful food-scent-recovery and return-home-only exits are unchanged. A failed border attempt abandons this trail segment rather than repeating the perimeter indefinitely.

Existing CheckForFoodScent is polled on the trail steering interval. Actual scent switches behavior to FollowingScent, retaining existing scent navigation and food collection. Physical food contact can also select Collecting through the existing trigger path. Loaded returns continue to use the existing Food Trail deposition, with no strength gradient or routing metadata added.

Testing exposed an exact-180-degree numerical issue in the existing SteerTowards: Vector3.RotateTowards could rotate out of XY, and projecting back to XY erased the turn. A narrowly gated XY rotation handles only exactly opposed headings. This permits turning home after collecting food at the end of a straight trail; path integration is unchanged.

## Loss and bounded memory

When continuous samples fail, Reacquiring retains the last useful direction and may blend gently toward locally detected pheromone ahead. It does not reverse toward an old peak. Recovery timeout also bounds approaches to isolated deposits. Failure resumes normal exploration and suppresses the same approximate local segment for twice the timeout within a radius derived from sensing/sample distance. Other segments can still be found. A single position, heading, travel counter and departure flag detect likely closed trail circuits. No waypoint lists, global destination coordinates or trail maps are stored.

## Inspector

Food Trail Following adds:

| Parameter | Default | Effect |
|---|---:|---|
| Food Trail Initial Home Influence | 6 | Strong outward polarity preference at joining |
| Food Trail Home Influence | 0.35 | Weaker outward preference after commitment |
| Food Trail Directional Persistence | 2.5 | Retain the selected travel direction |
| Food Trail Strength Influence | 1 | Prefer stronger continuous candidates |
| Food Trail Sample Distance | 1 | World-space lookahead unit; at least one grid cell |
| Food Trail Reacquisition Timeout | 6 seconds | Bound lost-trail searches and unproductive approaches |

Existing Detection Radius, Threshold, Interval (0.4 seconds) and Log Food Trail Detection settings are reused. The selected-ant Inspector shows stage, committed direction, actual trail travel and recovery time. Show Obstacle Debug also draws the committed trail direction in amber. Transition messages cover approach, initial selection, following, loss/recovery, food-scent takeover and abandonment; there is no per-frame logging.

## Validation and limitations

Run Tools/Validation/Run-BorderValidation.ps1 -FoodTrailFollowing for isolated Unity Play Mode checks. They cover outward joining, near-zero fallback, task eligibility, side approaches, curved/homeward trail segments, local gap recovery, loss timeout and failed-segment suppression, travel around a stick, natural border encounter/reacquisition, confirmed trail exits, isolated-patch rejection, closed circuits, actual scent takeover, physical collection, return reinforcement and storage delivery. Existing AntAvoidance, ReturnHomeExit and FoodScentRecovery suites exercise shared navigation regressions.

This is local navigation, not maze solving. Coarse grid cells, weak/patchy trails, sharp corners, crowds and unsuitable sample distances can cause failed attempts. The single circuit anchor cannot recognize every complex loop. Sample distance should match grid resolution and trail curvature, and the sampling interval should be short enough for the configured speed. Visual tuning and large-colony performance profiling remain useful. Searches examine bounded local samples on a timer and allocate no candidate arrays or path histories; existing food-scent queries remain the existing mechanism.
