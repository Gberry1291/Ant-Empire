# Phase 5.1: short-range vision

## Scripts and architecture

ShortRangeVision.cs is a reusable, task-independent visibility sensor. It gathers nearby colliders into a fixed buffer and validates candidate target parts with radius checks and Physics2D linecasts against the existing obstacle filter. It has no behavior states, scent access, target selection policy or movement code. Other object types can later reuse its queries.

AntMovement owns relevance and the temporary visual-navigation override. Food-searching exploration, sniffing, persistent search, FollowingScent, FollowingFoodTrail and ReturningToFood can visually approach an available FoodSource. ReturningToNest, FollowingNestScent and ShouldBeHome can visually approach the existing nest object. Collecting, AtNest and Resting do not start visual movement. Loaded ants never select food visually. Vision also respects the existing temporary food-approach suppression after repeated failed detours; it adds no new retry cooldown.

The behavioral state stays intact while visual movement replaces its normal update, so no new task state or permanent role is added. Scent-strength experiments, zig-zagging, sniff timers and trail-following decisions are paused during visual navigation. Actual displacement still runs through the same path-integration, uncertainty and pheromone accounting afterward. Food contact and nest arrival remain the existing OnTriggerEnter2D/CollectFood and CheckNestArrival/EnterNest/DepositFood paths.

## Visibility and precision

Vision is 360 degrees and independent of scent/sniff ranges. Food targets use existing available FoodSource collection colliders, including triggers. The sensor first checks the nearest target surface, then a fixed set of alternate projected collider points for partial occlusion. Nest vision observes the existing NestStorage object anchor (or NestScent object when storage is absent), treated as the nest entrance. It does not use scent radius as a visible target.

Linecasts use the existing obstacle layer mask and ignore triggers, the observer, other AntMovement objects and the target's own shape. Solid sticks/rocks on the obstacle mask block vision. Pheromone grid cells have no colliders. Visual discovery never uses a scene-wide food scan. The food candidate query excludes the Ant layer so crowds cannot consume its target buffer. Target positions are exposed to movement only after radius/LOS validation and are cleared on contact loss. Checks refresh at the configured interval; invalid/depleted food, removed target colliders and destroyed targets are also rejected.

Acquisition uses 90% of Vision Radius; an already visible target is retained up to the full radius. This derived hysteresis reduces boundary flicker while never retaining it beyond the configured radius on a visibility sample. The current target is preferred while it remains visible, rather than switching to another nearby food every scan.

Direct movement steers toward the visible point using the existing controller and ant avoidance. It turns in place when initially facing far away and caps each step at the remaining target distance to avoid overshoot. It never teleports or calls food collection/deposition directly.

## Border following and losing sight

A visual target does not itself end border following. Vision checks a swept physical-footprint corridor all the way to the visible target part. If blocked, existing perimeter movement and loop/safety handling continue. Once clear, EndBorder("Visible target route clear") releases the detour. For vision radii longer than normal obstacle lookahead, border clear-goal checks also validate the full visible route. Existing successful nonvisual food-recovery, trail-reacquisition and return-home exits remain unchanged outside the visual override.

On visibility loss, precise visual memory is cleared. Scent baselines/timers are refreshed at the actual ant position and the executed heading is converted back to scent navigation's local space. If the previous food-scent method no longer has detectable scent, the existing ResumeExploration fallback is used. Trail-following commitment, remembered destinations and home-vector values remain intact; a trail follower requests fresh local samples before proceeding. Nest-scent navigation retains its existing fallback to PI homing. No precise visual point is injected into the home vector or remembered food destination.

Loaded visual return movement keeps Food Trail deposition. ShouldBeHome was previously stationary; if vision now supplies legitimate nest-directed movement in that state, its displacement is classified as a loaded return for the existing deposition method. Deposit strength, spacing, reinforcement, evaporation and visualization are unchanged.

## Inspector and setup

On each ant, expand Ant simulation settings > Short-Range Vision:

| Parameter | Default | Meaning |
|---|---:|---|
| Vision Radius | 1.25 world units | Full 360-degree retention radius; acquisition begins at 90% |
| Vision Check Interval | 0.1 seconds | Visibility sampling, minimum 0.02 |
| Show Vision Radius | On | Selected-ant radius circle and visible-point line |
| Log Vision Events | On | Detection, navigation-start and contact-loss transitions only |

The selected-ant Navigation Status shows Visual or Visual / FollowingBorder plus the current visible target. Vision Gizmos work independently of Show Obstacle Debug. Set Vision Radius to zero to disable the feature for comparisons.

No new components or roles need to be added to ants. Keep the existing enabled food-contact Collider2Ds and FoodSource components; do not use a large scent-only volume as a physical food collection collider. Keep Physics 2D Queries Hit Triggers enabled, as already required by existing ant trigger sensing. Solid occluders need enabled non-trigger colliders on the existing Obstacle Layer Mask; a landmark component alone does not make an object opaque. The existing nest object/entrance must match the current arrival anchor (currently world zero in Start); this phase does not relocate that anchor or change arrival conditions.

## Validation and limits

Run Tools/Validation/Run-BorderValidation.ps1 -ShortRangeVision. Isolated Unity Play Mode/Physics2D checks cover occlusion, partial visibility, ignored triggers/ants, invalid and destroyed targets, 360-degree sensing, range hysteresis, task relevance, suspended scent comparisons, trail memory, visual loss/fallback, body-clearance-gated border exits (including longer vision radii), natural stick rounding, existing food collection, visual nest delivery and loaded deposition, exhausted-home-estimate recovery, transition-only logging and unchanged out-of-range navigation through ordinary scent-testing intervals.

Other navigation suites test their own behaviors outside visual range; FoodTrailFollowing validation explicitly disables vision for that isolation. Vision validation separately tests trail-to-visual handoff.

Visibility is sampled rather than continuous, so changes can take up to Vision Check Interval to be observed. Finite surface samples can miss tiny visible slivers, and many non-Ant colliders can fill the fixed local candidate buffer. Nest detection currently uses its entrance anchor rather than every point of its sprite. Gizmos are Scene/debug visualization; no new rendered sprites or permanent scene objects are created. Visual tuning in the working colony and performance profiling at the intended ant count remain useful.
