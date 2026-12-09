# Food Trail pheromones

The original deposition phase provides evaporation and Scene-view visualization. Phase 3 added local detection; Phase 4 now allows eligible searching ants to approach and follow trails. See FoodTrailFollowing.md for current navigation rules. Deposition and the linear decay model are unchanged; the Food Trail decay rate is now one-third of the original value. See ObstacleSensoryRegression.md for the current lifetime and validation.

## Scripts

- GridCell.cs: independent foodTrail value and active-cell bookkeeping; existing exploration/food/home/danger values retain their behavior.
- PheromoneGrid.cs: capped single-cell deposition, strength lookup for diagnostics/future use, one grid-level evaporation update, and amber Gizmos.
- AntMovement.cs: DepositFoodTrailForMovement records actual loaded-return displacement after each state update. Movement and navigation decisions are unchanged.

Deposition requires carriedFoodAmount > 0 and a movement-start state of ReturningToNest or FollowingNestScent. Border following is a navigation override and needs no extra state condition. Starting-state eligibility includes the final arrival movement before EnterNest deposits the load. Collection, empty-handed returns, searching and stationary ants do not deposit. If the load is lost or delivered, deposition stops and its distance accumulator resets on the next update.

Drop positions are spaced at half the current grid cell size, carrying the remaining distance across frames. Long steps receive intermediate drops along the actual movement segment; short steps accumulate distance. This captures obstacle and ant-avoidance detours without recording intended movement, teleporting particles, or producing stationary buildup. The first actual loaded return movement starts the trail at its departure point.

Food Trail deposits have no adjacent-cell footprint or diffusion. Multiple ants reinforce the same cell up to the configured cap. The grid maintains a preallocated list of active cell indices, bounded by the number of grid cells. Once per Update, active strengths lose evaporationRate * deltaTime. Values at or below 0.001 become exactly zero and leave the list. No per-ant grid scan or deposit allocation is required.

## Inspector and display

On the PheromoneGrid component, under Food Trail:

| Setting | Default | Purpose |
|---|---:|---|
| Food Trail Deposit Strength | 0.25 | Amount per distance-spaced drop |
| Food Trail Max Strength | 1 | Maximum per cell after reinforcement |
| Food Trail Evaporation Rate | 0.0033333334 | Absolute strength lost per second; zero pauses decay |
| Show Food Trail | On | Draw the amber/orange trail |
| Show Exploration | On | Preserve green exploration display; turn off for a trail-only view |

Enable Scene-view Gizmos. Food Trail opacity follows normalized strength and fades with evaporation. It is drawn slightly in front of exploration for readability. Hiding either display does not affect deposition or evaporation. A single 0.25-strength drop lasts about 75 seconds at the defaults; cells with multiple drops/reinforcement last longer, up to about 300 seconds at the cap. These are runtime Gizmos, not player-build rendered trail sprites.

## Validation

Build check: dotnet build Assembly-CSharp-Editor.csproj --no-restore.

Run Tools/Validation/Run-BorderValidation.ps1 -FoodTrail for isolated Unity checks. They cover empty startup, capped reinforcement, no diffusion/channel interference, evaporation and active-cell reactivation, frame-rate-independent decay, equivalent distance deposition for long/short steps, contributions from multiple ants, empty/stationary/non-return exclusions, loaded border/scent returns, stop-on-unload, and actual food collection plus a loaded stick detour ending in nest storage deposition. Visualization uses the existing Gizmos approach and should be visually checked in your scene.

## Phase 3: local detection (extended by Phase 4)

The following records the original passive-detection phase. Phase 4 now permits searching ants to enter FollowingFoodTrail after detection; food-scent and remembered-food targets retain priority. The detector still supplies local sensory memory, while separate directional samples control trail travel.

PheromoneGrid.TrySenseFoodTrail scans only grid cells intersecting the ant's sensing circle, reading the actual foodTrail channel. It requires positive strength at least equal to the configured threshold, selects the strongest local concentration (nearest cell center for equal strengths), and reports its approximate world-XY direction. A concentration is detectable when the sensing radius reaches its cell's near edge, even if the ant is not standing on that cell. This read-only query allocates no arrays or collections and ignores visualization toggles.

AntMovement.UpdateFoodTrailDetection runs after movement and navigation updates. Unloaded Exploring, SearchingForUnexplored, PersistentSearch, FollowingScent and ReturningToFood states qualify: these are the current model's foraging/search states, with no permanent roles added. ReturningToNest, FollowingNestScent, ShouldBeHome, Collecting, AtNest and Resting do not qualify. Any carried food also prevents detection. Ineligible ants clear sensory memory immediately without scanning or emitting trail reactions. Disabling an ant clears its temporary memory.

Eligible ants sample on a timer and retain only a nearby flag, strongest concentration and direction until the next sample. Leaving range or evaporation below threshold clears strength/direction and emits one lost event. Entering range emits one detected event. Continuous presence updates the values without repeated logging, even if a different cell becomes strongest. No cell positions, path lists or global trail map are memorized. Detection writes no navigation heading, home vector, behavioral state, food target, border mode or random-generator state.

### Ant Inspector

Expand Ant simulation settings > Food Trail Detection (sensing only):

| Setting | Default | Purpose |
|---|---:|---|
| Food Trail Detection Radius | 1.5 | Local sensing radius in world units |
| Food Trail Detection Threshold | 0.05 | Minimum absolute positive concentration |
| Food Trail Detection Interval | 0.4 seconds | Sampling interval, minimum 0.05 |
| Log Food Trail Detection | On | Detected/lost Console events only |

Select an ant during Play Mode to see FOOD TRAIL DETECTION below Navigation Status: eligibility, nearby flag, strongest strength and approximate direction. A zero direction means the selected cell center coincides with the observer; it is not a navigation command. Logs are prefixed [FoodTrail ant=...] and include the ant as Console context.

Run Tools/Validation/Run-BorderValidation.ps1 -FoodTrailDetection for isolated checks of local range/cell-edge sensing, threshold/strongest direction, grid offsets, sampling timing, transition-only logs, reentry and evaporated-trail loss, all eligible/excluded states, loaded-ant exclusion, scent-target/border preservation, and identical movement/PI for trail-present versus trail-absent ants. No trail attraction, following or lane behavior exists in this phase.
