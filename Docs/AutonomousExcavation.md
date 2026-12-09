# Inspector-controlled Dig Mode

Select the basement test ant, open **Ant Excavation**, and toggle **Dig Mode** during Play Mode. It defaults to **off**, including in SampleScene. Add this optional component to other underground ants as needed; keep the existing world hierarchy, AntMovement, WorldLayerMember, kinematic Rigidbody2D and collider settings.

## Behavior and mechanics

Dig Mode is a manually selected behavior. AntExcavation.DigMode also exposes the setting to future internal motivations; the serialized `digMode` checkbox is the current control. The setting remains on after a tile completes. Disabling it cancels work or approach, clears references and passing maneuvers, and resumes the underlying ordinary behavior. Progress already contributed remains on the soil cell.

The mode only takes control for unloaded, unoccupied exploring/searching ants in an underground world with independent physics. Surface ants ignore it. Food, trail, nest and visual navigation tasks and active sniff investigations remain incompatible, so their existing behavior continues. No permanent role or new AntMovement behavioral state was introduced.

**Temporary local selection:** TrySelectLocalTarget examines open cells within a two-world-unit extent of the ant's current cell (sixteen cells at the current 0.125-unit resolution). It chooses the nearest solid cell with an orthogonally exposed face and a clear direct footprint-sized approach. It uses reusable buffers and existing world-local collision queries. This is a bounded testing selector, not a nest-expansion algorithm or pathfinder. If no face is directly reachable, the ant waits in Dig Mode. It does not resume exploration or plan around intervening walls. A distant frontier outside this local range requires future target selection or manually positioning the test ant nearer to soil.

Approach movement uses the existing ant-aware collision-safe movement commit. Once within interaction range, the ant stops, faces the soil and contributes work. Normal exploration, scent steering and border following do not override the selected action. Dig Mode approach does not start obstacle perimeter navigation. After completion, it selects another reachable local cell and may approach that cell naturally; it does not teleport into the opened tile.

The small AntMovement.Excavation bridge registers the controller, gates compatible tasks, exposes physical checks, and provides approach/facing operations. AntMovement's existing action gate skips ordinary steering while the mode controls movement. Only that active mode bypasses exploration's radius rule; existing grid bounds and collision safety remain. The original navigation state and navigation destinations are retained.

The physical excavation mechanism is unchanged: SoilTerrainData.AddExcavationWork accumulates shared work, then calls existing TryExcavate once. Multiple separated ants can contribute. Manual excavation clears all references through the same event. UndergroundTerrain still handles tile progress tint, tile disappearance and collision regeneration. This update does not modify soil data, terrain rendering, the manual tool, world layers, pheromones or sensory algorithms.

## Inspector settings

| Setting | Default | Meaning |
| --- | --- | --- |
| Dig Mode | Off | Explicitly select underground digging behavior. |
| Digging Work Rate | 0.5 work/second | Contribution while facing the target. |
| Digging Interaction Distance | 0.2 world units | Maximum gap between the ant footprint and exposed face. |
| Log Excavation Events | Off | Optional work start/completion/cancel logs. |

UndergroundTerrain retains Required Excavation Work (default 1). Existing customized work rates are preserved; the saved test ant currently has work rate 2. Selected workers retain the target line/progress Gizmos, and the existing tile tint provides lightweight feedback.

## Removed decision machinery

Removed enableAutonomousDigging, digDecisionProbability, digDecisionCooldown, decisionTimer, decisionRandom, DecisionCount, DecideToDig, and last-encounter memory/suppression. Scene serialization no longer contains the old decision settings. There are no random digging rolls, decision cooldowns or automatic exploration-to-excavation switches on wall contact.

## Validation

Run the isolated native Unity suite:

    powershell -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -AutonomousExcavation

Results are written to Temp/AutonomousExcavationValidation.log. Runtime results for this revision are recorded after validation. No nest-expansion intelligence, digging pheromones or colony policy is implemented.

This revision passed five native Unity 6000.6.4f1 Play Mode groups: shared cell work and one completion; stationary digging, tint, tile removal and traversable collision; multiple-ant contributions and manual cancellation; mode-off/on, work/approach cancellation, direct local approach and surface/loaded/blocked-corner guards; and the saved scene's serialized checkbox/default, continuous work across tiles, return to normal navigation and manual screen-click excavation.

The saved-scene test actually waits for real FixedUpdate ticks when toggling the serialized field; it does not rely solely on the public property setter. It temporarily changes work rate for its fixture without changing saved tuning. Compilation succeeds with two pre-existing obsolete landmark API warnings. The isolated editor emits the previously recorded internal UnityEditor.Search.SearchDatabase indexing exception and exits successfully.

No manual interactive gameplay session, standalone player build, visual animation review or colony-scale performance benchmark was performed. Terrain/rendering code and existing disappearance behavior were left untouched.

All 22 selected existing regression groups also passed in native Unity for this revision: seven collision-avoidance, four food-scent-recovery, three return-home border-exit and eight traffic groups. With five excavation groups, 27 groups passed. Logs: Temp/AntAvoidanceValidation.log, Temp/FoodScentRecoveryValidation.log, Temp/ReturnHomeExitValidation.log and Temp/Phase6Validation.log.

## Temporary excavation diagnostics

The saved basement test ant now has **Log Excavation Events** enabled. Toggle this on Ant Excavation for other ants, or turn it off to silence the temporary logs. Filter the Console by `DigDiagnostic`; every entry includes ant identity and simulation time. The selected ant's AntMovement **Navigation Status** also shows a live excavation snapshot, last target result and last navigation trigger.

Snapshots report `digMode`, active target, current digging/approaching/waiting action, underlying behavior, actual movement controller, border flag, traffic passing/yielding, estimated home distance, actual exploration distance/range, frustration-return flag and persistent-search distance/limit.

Events include:

- Every selected cell: coordinates, exposed neighbor, distance, nearest-eligible-center selection rule, eligibility conditions, rejected face count and consecutive reselection count. Rejected counts refer to tested faces; one cell may expose several faces.
- Every target release, including approaches: completion/manual removal, mode disabled, incompatible task, world/terrain change, missing exposure, wrong side, solid footprint overlap, nearby-ant separation, blocked sweep or saturated physics buffer. The last result remains visible after the target is cleared.
- Action/controller transitions: turning without contributing work, active work, approach, waiting, and ordinary navigation taking over.
- Selection failure: nearest rejected candidate, its rejection reason and cumulative failed scans. This distinguishes repeated scans from actual movement attempts. Reports are limited to once every five seconds while waiting.
- A target with no measured movement or work progress for two seconds: reports a possible stalled/inaccessible approach, traffic yield or facing delay, at most once every five seconds. This is diagnostic evidence, not a conclusion that a cell is unreachable. Ant displacement or shared cell progress resets the stall timer.
- Actual navigation hooks: exploration step rejection by the grid/radius rule, Explore boundary handling, AbandonSearch returning home, and estimated home-vector exhaustion. Counters count triggered checks, including hypothetical exploration scan endpoints; they do not prove the ant executed that movement. The mode normally bypasses ordinary exploration-radius steering while active, so zero such triggers is useful evidence.

No target-selection criteria, excavation work, retry policy, navigation priorities or collision results were changed by these diagnostics. They do not mark cells inaccessible, force a new target, or recover a stuck ant automatically. Runtime string formatting is concentrated in event reports/selected Inspector display; ordinary controller observation is gated by the existing log toggle.

Diagnostic validation passed seven native Unity Play Mode groups, including captured selection/release/mode/stall messages and actual CheckHomeArrival, AbandonSearch and exploration-radius trigger hooks. Existing shared work, cancellation, local approach, fine-grid collision and manual tool checks passed in the same suite. Runtime and Editor assemblies compile successfully with the two existing landmark API warnings. The reported gameplay stoppage itself was not manually reproduced; these logs are intended to identify its cause on the next run.

## Target rejection breakdown

Failed-selection summaries now include exactly one **primary** category per rejected solid face: Protected, ExposedNeighborNotOpen, NonAdjacentFace, FaceSideClearanceFailed, CurrentFootprintBlocked, OtherAntBlocking, CurrentOverlapBufferFull, NearbyAntBufferFull, ApproachSweepBufferFull, or ApproachSweepBlocked. NotSolidOrOutside is instrumented at validation but excluded by the existing solid-face counting rule. Some categories are normally zero because the selection loop already supplies adjacent open neighbors. Counts reset every scan; their total equals rejectedFacesThisScan. Distance-pruned faces and non-solid neighbors remain excluded, preserving the old meaning of the total.

Nearest rejected selection still uses solid-cell center distance with the original strict less-than tie rule. Its report adds primary reason, exposed neighbor, ant world position, proposed working position/distance, actual excavation footprint radius, collider local/world radius and offset/enabled state, cell size and tangentRoom. If validation returned before calculating a working position, the report reconstructs that same formula for diagnostics only and labels it as such. No extra physics queries are performed.

Global observations are reported separately: current-footprint overlap, insufficient current ant separation, and current/nearby query saturation. These are observed only if a face reaches that validation stage. A face-side failure can mask later global checks; an unobserved condition is **not** reported as proven clear. Sweep obstruction/saturation remains candidate-specific. Each primary count records only the first failing check; downstream checks are not evaluated for extra reasons.

There is no standalone working-position overlap test and no explicit target-distance out-of-range rejection in the existing code. The output states these limitations instead of inventing counters that imply those checks ran. All actual rejection exits are instrumented. Existing summary throttling (first failure, then at most every five seconds), movement, physics calls, working positions, target scoring and excavation behavior remain unchanged.

Modified runtime files: AntExcavation.cs (scan bookkeeping and first-failure tags), AntExcavation.Diagnostics.cs (counters and detailed summaries), and AntMovement.Excavation.cs (precise tags on existing footprint/query exits plus collider metadata). Tools/Validation/AutonomousExcavationValidation.cs adds accounting/reset, nearest detail, throttling and logging-on/off selection checks.

This rejection-diagnostics revision passed eight native Unity Play Mode groups. New assertions verify per-scan reset, primary totals, nearest-reason/position metadata, global-condition reporting, unchanged summary throttling and the same successful selected target with logging enabled/disabled. Existing fine-grid excavation, movement, shared contributions, cancellation and manual tool tests also passed. The scene fixture now explicitly controls its own Dig Mode instead of assuming the user's saved checkbox is off; the authored scene was not changed. Runtime and Editor compilation passed with two existing landmark API warnings. The specific reported 48-face gameplay failure was not manually reproduced or fixed.

## Experimental excavation-only footprint

Ant Excavation now exposes **Excavation Safety Margin**, default 0.005 world units, clamped nonnegative in both Inspector validation and runtime reads. Existing saved tuning and Dig Mode settings are retained. No other Inspector adjustment is required.

AntMovement.Excavation.AntExcavationFootprintRadius contains the root CircleCollider2D's complete world-space geometry around the movement origin: conservative transformed radius + transformed offset magnitude + excavation margin. Nonuniform/negative scaling uses the largest planar transform stretch (also bounded by the existing lossy-scale maximum). Missing, disabled or invalid circle geometry falls back to the unchanged navigation footprint plus margin. The same helper supplies validation and diagnostics. For the current saved ant: colliderWorldRadius=0.1000, navigationFootprintRadius=0.1500, excavationFootprintRadius=0.1050, excavationSafetyMargin=0.0050.

Only the excavation bridge's ExcavationRadius changes. Face-side/tangent calculations, interaction gap, working stance, current-position soil overlap, excavation approach sweep and the worker's separation radius use it. The existing 0.025 clearance and 0.003 stance padding remain. Current-position overlap now queries the full excavation radius instead of subtracting 0.001, keeping the query outside actual collider geometry even when the configurable safety margin is zero.

Shared AntFootprintRadius and every general traffic/navigation call remain unchanged: nearby peer envelopes, passing margins, movement commit safety and normal movement still use their original navigation radii. In particular ApproachExcavation still calls CommitAntAwareMovement, so navigation may refuse an approach that the smaller excavation validation accepts. This distinction is intentional; a stalled approach remains diagnostic evidence, without a collision bypass, forced excavation or alternative-target fallback. Nearby ants retain their existing conservative peer envelopes.

No collider, ant transform, Rigidbody2D setting, layer, soil resolution, scoring/order, face count, target-persistence rule or work/removal system was changed. One existing working position per face is still tested. Diagnostics now include both radii and the margin in every event snapshot and nearest-rejection detail, with the original counters and throttling.

Modified files for this experiment: AntExcavation.cs (margin), AntMovement.Excavation.cs (geometry calculation and excavation-only validation radius), AntExcavation.Diagnostics.cs (radius snapshot), SampleScene.unity (new margin only), and the validation suite/documentation. The actual long-running gameplay deadlock has not been established as resolved; no long manual excavation session was performed.

The footprint experiment passed 17 native Unity Play Mode groups (ten excavation/diagnostic/geometry and seven existing collision-navigation groups). Tests verify 0.105 versus 0.150 on the saved ant, unchanged collider/scale, nonuniform scale and offset, negative-margin clamping, disabled-collider fallback, acceptance of a physically clear position rejected by the old larger envelope, rejection of actual soil overlap and wall-crossing sweeps, diagnostic accounting and manual editing. Runtime and Editor builds passed with the two existing landmark API warnings. The isolated editor continues emitting its previously documented internal SearchDatabase indexing exception; test processes exit successfully.

## Multiple working positions along local exposed boundaries

The current working-position experiment replaces the original single-stance validator with **at most seven deterministic samples per face**:

1. The original projected/midpoint stance.
2. Negative and positive lateral offsets.
3. A farther-back stance.
4. Farther-back negative and positive lateral offsets.
5. The ant's current position, only if it passes the same side, reach, overlap and interaction checks.

That list contains seven positions total; skipped positions outside the local exposed boundary are not counted as tested. Lateral step is max(half a cell, excavation footprint radius). Back step is min(half the excavation radius, half the digging interaction distance). For the saved ant these are 0.105 and 0.0525 world units. The original 0.025 clearance and 0.003 stance padding remain.

Up to two logically adjacent faces in each lateral direction extend the usable boundary. Each must have solid soil and an orthogonally adjacent open cell on the same side. The test stops at a break; it never merges unrelated walls or scans the whole terrain. The actual interaction point stays on the selected target cell's face, even if the worker stands beyond that individual cell's width. Every sample must remain within the existing digging reach of that interaction point.

Validation separates current-position safety, working-position overlap (including nearby ants), the original straight swept approach, and an unobstructed interaction ray ending just short of the selected face. WorkingPositionBlocked identifies an invalid endpoint; ApproachSweepBlocked identifies a clear endpoint whose direct approach is blocked. WorkingOverlapBufferFull, InteractionBlocked, InteractionBufferFull and InteractionOutOfRange supplement the existing categories. The current position must also be on the exposed side, in range and have an unobstructed interaction before work is contributed; otherwise the ant approaches the accepted stance through its unchanged collision-safe movement commit.

Local candidate enumeration, strict nearest-soil-center scoring and tie ordering are unchanged. The ant can now be on a different side of a face's infinite plane when selecting a future stance, provided a valid stance and direct approach exist; the old current-position plane check no longer prematurely rejects the entire face. It must still reach the exposed working side before digging. Collider dimensions, excavation radius (0.105), navigation radius (0.150), safety margin, rates, progress/removal, Dig Mode and general navigation are unchanged. No indirect route, new role or expansion policy was added.

Diagnostics count exposed faces evaluated, positions tested, midpoint/alternative face acceptances and rejected faces. Individual failed-position counts are a separate breakdown and are never summed into rejected-face totals. Each failed position records its first failing check. If all positions fail, a face receives one representative primary reason from the furthest validation stage reached (interaction, then approach, then endpoint, then preliminary/global checks; ties retain the first sample). Global current-overlap/query failures can stop sampling early because further stances cannot cure them. Nearest-rejected detail reports the actual tested representative stance, sample index and tested count, rather than reconstructing a hypothetical position. Preliminary failures have no tested position. Existing failure throttling is preserved.

Runtime changes are isolated to AntExcavation.WorkingPositions.cs (new partial), AntExcavation.cs (scan accounting and safe work/approach integration), AntMovement.Excavation.cs (endpoint/interaction checks), and AntExcavation.Diagnostics.cs (actual sample diagnostics). No Inspector configuration is required. The maximum sample count is a fixed constant. Buffers are reused; no candidate objects or per-frame collections are created.

Limitations remain: only a finite local sample set and straight-line approach are considered, and shared movement still uses the larger navigation envelope. A face can remain unreachable or an approach can stall. This does not guarantee a complete excavation or resolve the reported five-minute case without a longer gameplay reproduction. No visual animation review, standalone build or colony-scale performance benchmark was performed; existing terrain animation/rendering code was untouched.

This working-position revision passed 18 native Unity Play Mode groups (eleven excavation/geometry/diagnostic and seven existing collision-navigation groups). A deterministic obstruction fixture rejects the original stance and accepts a safe alternative beyond the individual target face using the continuous exposed boundary. Tests independently verify endpoint versus approach rejection, bounded counts, interaction reach, blocked soil interactions, unchanged 0.105/0.150 radii, physical overlap rejection, shared excavation, manual editing and normal movement resumption. Runtime and Editor builds pass with the two existing landmark API warnings. The previously documented internal Unity SearchDatabase indexing exception is still emitted by the isolated editor; validation exits successfully. The five-minute gameplay stall was not manually reproduced.

## Stalled-approach target retries

**Excavation Approach Timeout** (Ant Excavation, default 2 seconds) now applies specifically while approaching a target. It reuses the existing observed position, cell work and stall timer; there is no second timeout. Progress is a meaningful reduction in remaining stance distance (over 0.001 units, measured against best distance so tiny jitter does not reset it), or new shared excavation work. Changing the sampled stance alone does not count as progress. Ordinary stationary digging/facing resets the approach timer. Recovery works with logging off and never treats trafficYielding alone as evidence of a failed approach.

On timeout, AntExcavation.Retry records the cell/world in a fixed **16-entry** ring with a **30-second** expiry, clears the active target through ClearTarget (including its subscription), and immediately runs the existing nearest eligible local selection. Temporarily excluded cells are skipped across all their faces. If B also stalls, both A and B remain excluded while C is considered. The replacement does not move until the next tick. Cell completion (including another ant/manual completion of the active cell), leaving Dig Mode or changing world clears the exclusions; expiry also makes cells eligible again. A bounded ring can eventually replace the oldest entry rather than grow indefinitely.

If no target can be selected, Dig Mode retains its safe waiting state and retries selection at most every **0.5 seconds**. It reports whether all local solid targets were excluded or the remaining candidates failed physical validation. No exploration, random movement, teleportation or forced excavation was added. Successful completion can allow a previous failed cell to be reconsidered after terrain has changed.

The existing first-failure and five-second waiting-summary throttling remains. Each timeout reports failed cell, failed stance, time without progress, exclusion count and next target/none, plus a reselection event on success. Face rejection totals still count only actual geometric/eligibility failures; temporarily skipped faces are reported separately. The original diagnostic-only stationary-work warning is superseded by this operational approach-only timer.

Changed runtime files: AntExcavation.Retry.cs (new bounded retry component partial), AntExcavation.cs (selection skip/wait and completion cleanup), AntExcavation.Diagnostics.cs (shared progress timer and retry diagnostics). Multiple-position validation, target scoring/order, footprints, SafeLocalTravel, MovementEndpointAllowed, shared movement/traffic, terrain, work rate, animations and manual tool code remain unchanged. Tests and documentation were updated. No scene tuning or saved Inspector settings were overwritten.

The larger navigation footprint can still block some stances accepted by excavation. This fallback tries another cell; it does not fix that geometric discrepancy or guarantee a route when all local targets are inaccessible. No long manual gameplay session, visual animation review, standalone player build or colony-scale benchmark was performed.

This retry revision passed 20 native Unity Play Mode groups (thirteen excavation/recovery and seven existing collision-navigation groups). Recovery fixtures deliberately suppress movement to trigger A/B/C timeouts without depending on trafficYielding, verify operation with logging disabled, preserve replacement subscriptions after an old target changes, clear exclusions on completion, bound storage to 16 entries, and make expired entries selectable again. The saved single-ant scene also runs the timeout path. Existing physical overlap/wall-sweep, manual edit, footprint, working-position and movement tests pass. Runtime and Editor compilation passed with the two existing landmark API warnings. The isolated editor still emits its previously documented internal SearchDatabase exception; test processes exit successfully.

## Phase 1: dirt transportation work cycle

Phase 1 adds six individual work stages under the existing Inspector Dig Mode: **SeekingSoil, ApproachingSoil, Excavating, CarryingDirt, DepositingDirt, ReturningToDigSite**. These are controller stages, not new AntMovement food/exploration states or construction phases. Phase 2 wall-shape preferences and narrow-space aversion are deliberately not implemented and require a separate tested/approved iteration.

Only the ant whose AddExcavationWork call actually opens a cell receives a dirt load. Other workers recognize the open cell and release their targets, without receiving duplicate loads. Manual excavation also cancels workers without creating a load. A dirt load is one private boolean; no dirt GameObjects, piles, particles, terrain filling or global storage were added. While loaded the ant cannot select another soil target.

Each successful excavation records its actual valid working position, excavated cell coordinate/world center, and owning terrain. This individual two-point memory replaces the previous site after every completion; it never chooses the actor's spawn position as its permanent destination. Return arrival accepts a configurable nearby position rather than an exact coordinate.

The transport destination is the terrain's existing **Entrance** Transform, already assigned in SampleScene to the underground nest entrance. No new entrance coordinates or automatic portal transfers were invented. A missing entrance or mismatched remembered terrain/world causes safe waiting with a diagnostic, preserving the load. On entrance arrival, one stationary DepositingDirt tick confirms physical contact/range and clears exactly one load; the ant then returns toward its latest remembered working area. No deposits are made merely because an estimated vector reaches zero or a scent is detected.

### Navigation reuse and isolation

The movement bridge steers toward the known entrance or individually remembered world point through the existing MoveWithObstacles, obstacle sensing, border following, swept collision checks and CommitAntAwareMovement. Current border goals are overridden only while dirt transport owns movement. An excavation-only goal-clear border exit uses the existing exit distance, minimum detour travel and confirmation duration. Existing loop failure reports to the excavation controller instead of abandoning the ant's underlying food/exploration task. Ordinary surface/food/nest border behavior remains unchanged.

No second path integrator or terrain planner was created. Existing homeVector integration continues to account for actual displacement through the unchanged central movement bookkeeping. Dirt navigation uses the explicit remembered destination as a bearing; it does not overwrite homeVector or invoke surface ReturnToNest/food delivery. It stores two destination points and at most one local recovery direction, not a visited-cell history or a map of tunnels. All physics queries remain in the ant's owning world. Dirt is independent of carried food and does not generate Food Trail pheromones.

After no meaningful physical movement, or an existing failed-border report, recovery tries bounded local headings relative to the unchanged goal: +60, -60 and 180 degrees, with short collision-safe travel. After three attempts, it waits five seconds before another bounded attempt round. These are navigation recovery directions only, not excavation/tunnel directions. It retains the destination and dirt during waiting; terrain is never cleared to force a route. Existing excavation-target timeout/exclusions remain separate and apply only to approaching soil.

### New Inspector settings

| Setting | Default | Meaning |
| --- | --- | --- |
| Dirt Deposit Arrival Tolerance | 0.3 units | Physical entrance-area arrival, with unobstructed contact check. |
| Dig Site Arrival Tolerance | 0.35 units | Near enough to the most recently remembered working area. |
| Dirt Navigation Stall Timeout | 2 seconds | No physical movement during transport before local recovery. |

No saved scene tuning was overwritten. Keep Basement Terrain's Entrance assigned and use Dig Mode as before. Disabling Dig Mode suspends the cycle and preserves any dirt/site memory; re-enabling resumes delivery first. Cross-world hauling/transfer rebinding is not implemented. If the ant changes to a different terrain while holding material, it waits rather than delivering to the wrong world.

Diagnostics include work stage, carrying flag, remembered working/cell positions, navigation goal/distance, no-movement time, recovery counts/waiting, and successful excavation/deposit/return counters. Recovery reports terrain step blockage and nearby-ant count separately from trafficYielding, because that flag can also indicate terrain blockage. Inspection uses existing DigDiagnostic output and selected-ant navigation display.

### Files and limits

Runtime files: new AntExcavation.Cycle.cs; integration in AntExcavation.cs and AntExcavation.Diagnostics.cs; transport movement bridge in AntMovement.Excavation.cs; narrowly gated goal/exit/failure hooks in AntMovement.cs; and the existing entrance getter in UndergroundTerrain.cs. Validation, project compile entries and this documentation were also updated. AntMovement.Traffic.cs, SafeLocalTravel, MovementEndpointAllowed, collider sizes/settings, grid dimensions, target scoring, work rate, tile disappearance, manual tool and pheromone code were not changed.

Straight destination bearings plus local perimeter navigation are not guaranteed to solve every branching cave, one-cell passage or blocked/incorrect entrance. Heading turns and detours can produce inefficient routes. Safe waiting and diagnostics remain the fallback. Long manual digging, colony-scale transport congestion, visual animation review, standalone-player performance, and arbitrary complex tunnel networks still require further testing. No Phase 2 implementation is included.

Phase 1 passed 38 native Unity Play Mode groups: sixteen excavation/cycle groups and twenty-two existing collision, food-scent, PI-return and traffic groups. The saved ant completed two real excavate/carry/deposit/return cycles around an inserted chamber obstacle; runtime checks rejected teleportation, physical soil overlap, duplicate loads and repeated deposits. Shared-worker completion awarded one load, manual editing remained functional, and bounded blocked-navigation recovery preserved the carried load/goal without phantom deposits. Runtime and Editor builds pass with two existing landmark API warnings. The isolated editor continues emitting its previously documented internal SearchDatabase indexing exception and exits successfully. Phase 2 remains unimplemented pending separate user testing and approval.

## Underground excavation-route pheromone and entrance blink

### Navigation inspection and drift findings

The dirt cycle steers toward a remembered world-space point, not homeVector. Accumulating PI error therefore is not the direct input to this return steering; central path integration remains unchanged. The site is assigned only by CompletedOwnExcavation after actual cell completion. Existing recovery preserves that destination. Broad heading reversals, perimeter detours, the 0.35 return tolerance and nearest-cell selection can nevertheless move the actual working area over successive successful excavations; circular excavation is not by itself proof of memory loss.

One interruption defect was identified: ClearTarget reset the stage to SeekingSoil even when there was no active soil target. A mode/task interruption during ReturningToDigSite could lose the pending return intention without changing the coordinate itself. The reset now requires an actual target to have been cleared. Blink cancellation and repeated mode-disable tests cover this case. This is a code finding, not a claim that the reported manual 5–20-trip failure had one proven cause.

### Route channel, deposition and world ownership

PheromoneGrid.Excavation.cs extends the existing grid with a separate bounded **excavationRoute** strength (maximum 1), a direction toward the dig site, and an active-cell list. GridCell stores this alongside, independently of, food and exploration. Only points verified open in the owning underground terrain can receive deposits. Reads mask solid terrain too, including solid portions of coarse pheromone cells. WorldContext ownership rejects cross-layer deposits. No Surface grid tuning, Food Trail strength/evaporation, soil resolution or collision settings changed.

Only actual CarryingDirt movement deposits this channel, including obstacle detours and local recovery steps. Samples are spatially bounded (approximately 0.25 units with the saved grid), follow the actual committed movement segment, and do not create objects. Seeking, digging, returning and blinking do not deposit. Each deposit reinforces strength and a weighted local vector opposite the observed entrance-bound motion. Different ants can reinforce shared cells; their personal destinations remain private.

Evaporation is linear, delta-time based and updated once per grid over active route cells. Values below 0.001 are removed. No diffusion was added. At default rate, an isolated 0.15 deposit lasts roughly one minute; reinforcement can increase lifetime up to roughly 400 seconds at strength 1. The channel is cyan in the existing Gizmo visualization. It is a route cue, not soil attraction/recruitment or a wall preference score.

### Personal direction, sensing and loop limits

Each carrier retains at most **64 spatial route points** from its own latest hauling leg, using a fixed ring (roughly the latest 16 units at normal spacing). Returning ants inspect at most **nine local probes every 0.15 seconds**. Samples must be open and locally visible, and proposed headings must pass the existing navigation obstacle/endpoint checks. They combine the shared outward route direction with their own locally reachable recent segment, committed return heading and remembered site. An opposite/incompatible shared flow is ignored; the strongest scalar concentration alone is never treated as a destination.

Default steering blends a 0.65 pheromone contribution with personal guidance. The destination and arrival test remain the remembered site. Route guidance does not select soil or set another ant's excavation coordinates. Weak, ambiguous or missing signal uses personal site navigation. Existing border following overrides local steering as needed and retains the remembered final goal. Diagnostics label that border override explicitly.

Return heading continuity rejects abrupt reversal along a sampled trail. Four seconds of trail-guided travel without net site-distance improvement suppresses the trail for six seconds, allowing existing memory/border navigation to correct it. Existing movement-stall recovery suppresses guidance temporarily too. Exhausted return recovery records FailedReturnAttempts and the actual site/revision at return start versus failure, while preserving the destination and safe waiting. No exploration fallback silently clears memory.

### Entrance blink and heading synchronization

Entrance arrival now starts a nonblocking **0.3-second** blink in DepositingDirt. It records arrival heading, stops navigation, snapshots each child Renderer's enabled state, hides only renderers, clears one carried load and records one deposit. The GameObject, controller, world, collider, identity, route memory and excavation memory remain active/intact. Other ants and all world simulations continue.

On completion, the ant restores the original renderer states and prefers the reversed arrival heading. If that heading is blocked, it tests a bounded local angular fan. It synchronizes logical heading, general direction, movement/traffic intention and Transform/Rigidbody orientation, verifying the rotated physical envelope before exposing it. There is no relocation or surface transfer. If no safe heading exists, it does not force one through soil; ordinary remembered-goal recovery remains available. Heading orientation changes are confined to this entrance action, not surface steering.

A guard requires a legitimate loaded journey outside the deposit region before entry. Clearing the load and guard prevents repeated blinks while remaining nearby. Mode/component cancellation restores visibility, retains the already-counted deposit and resumes the pending remembered return on re-enable; it does not manufacture another load or reset memory. A hidden ant is treated as stationary by the existing traffic system without disabling its collider or changing passing rules.

### New Inspector settings

| Component | Field | Default |
| --- | --- | --- |
| PheromoneGrid | excavationRouteDepositStrength | 0.15 |
| PheromoneGrid | excavationRouteEvaporationRate | 0.0025 per second |
| PheromoneGrid | showExcavationRoute | true (cyan Gizmos) |
| AntExcavation | excavationRouteFollowingInfluence | 0.65 |
| AntExcavation | excavationRouteSensingRadius | 0.75 world units |
| AntExcavation | entranceBlinkDuration | 0.3 seconds |

SampleScene already has an independent basement pheromone grid covering the terrain; no Editor wiring or saved tuning changes are required. Additional underground worlds need their own appropriately positioned PheromoneGrid, as before. A missing grid simply leaves personal-memory navigation available.

### Diagnostics, files and remaining limits

DigDiagnostic now includes route strength, selected guidance/influence versus personal memory or border override, bounded point count/cursor, memory revision, failed returns and completed blinks. Memory revisions change only on successful own excavation. Failure summaries compare the site before/after the return attempt. Existing terrain-blockage versus nearby-ant reporting, counters, target rejection diagnostics and throttling remain.

New runtime partials: PheromoneGrid.Excavation.cs, AntExcavation.Route.cs, AntExcavation.Blink.cs. Integration changes: PheromoneGrid.cs, GridCell.cs, AntExcavation.Cycle.cs, AntExcavation.cs, AntMovement.Excavation.cs, and the blink-only stationary predicate in AntMovement.Traffic.cs. Validation, project compile entries and this documentation were updated. No soil/target scoring, global pathfinding, wall aversion, chamber regulation, recruitment, construction phases, ant roles or dirt piles were added.

The pheromone channel uses the existing grid resolution, coarser than 0.125 soil. Solid masking and local line/sweep checks prevent unsafe use, but junctions and conflicting shared flows can still be ambiguous. The fixed history window can truncate long routes. Direct-memory plus local recovery is not guaranteed to solve every cave network. Successful local soil choice can intentionally shift the work site; this feature does not force a nest shape. Large-colony performance, arbitrary tunnel mazes, long manual gameplay and visual animation review still require testing.

Validation for this route/blink iteration: 65 native Unity 6000.6.4f1 Play Mode groups passed (21 excavation/route/blink and 44 existing collision, scent recovery, home return, traffic, Food Trail and nest-approach groups). The saved underground ant completed two normal-time obstacle-detour journeys plus twenty additional journeys at 4x test time scale with the unchanged fixed physics step. Tests checked memory updates only on own excavation, bounded history, guidance use/fade/opposite-direction rejection, no teleportation/physical clipping, exact one-load deposits, 0.3-second simulated blinks, restored original visibility, synchronized inward heading, background surface simulation and view switching during the blink. Cancellation restores visuals and pending return, and re-entry without a new load cannot deposit/blink again. Runtime and Editor builds pass with two existing landmark API warnings. The isolated editor's previously documented SearchDatabase indexing exception is still emitted; validation exits successfully. Long unaccelerated manual sessions, visual animation review, many-ant underground congestion and arbitrary cave networks remain untested.

## Return-route reliability corrections (November 2026)

### Confirmed defects and scope

Four code defects were confirmed: (1) personalCue was discarded whenever pheromone guidance was inactive, including cached timer returns; (2) the 64-point ring overwrote the oldest excavation-side samples; (3) border following received final-site coordinates while steering used a waypoint/cue; and (4) any physical displacement reset the only cycle stall clock, while the other progress detector depended on active pheromone. The dirt cycle's world-space destination itself still changes only after successful own excavation. These defects are established from the code/tests; no claim is made that a particular old manual five-trip failure had one single cause.

The original spatial sampling represented approximately 63 intervals at 0.25 units, or 15.75 metres nominally (about 17.6 metres when normal 0.04-unit steps rounded deposits to 0.28). Curves and loops can make travelled distance longer than endpoint spacing. The original manual journey lengths were not supplied, so original-buffer saturation in that exact run cannot be established. New runtime metrics report actual raw/stored counts, journey length and saturation rather than assuming it happened.

### Independent personal waypoints

Personal route memory is recorded even when no pheromone grid exists. It now drives return navigation with following influence zero, weak/faded signal or no signal. Every tick resolves the held waypoint before the pheromone timer's cache branch. Pheromone is an optional correction to that direction; no final-site vector is mixed through a wall into a valid personal route leg. With a personal route, correction is capped at 35% even if the existing influence setting is larger, and is disabled within two navigation radii of a waypoint for precise arrival.

The chronological carrying route is traversed backwards. The cursor only decreases after the ant physically reaches a waypoint within a small navigation-derived tolerance (0.075 units for the saved ant), or after a local, full-footprint-clear bypass to the next older point. Nearness or a thin interaction ray alone does not certify reachability. Full navigation-footprint overlap and swept-segment checks validate known route legs. A blocked held waypoint is explicitly labelled as requiring a detour, rather than silently replaced by the final destination. Unrepresented links from truncation can only be reconnected locally with a certified clear segment; otherwise diagnostics show a limited direct-memory fallback while retaining the cursor.

Pheromone-only immediate objectives are cached separately; during an obstacle detour the local objective is held rather than sliding toward the final site. Changing the Inspector influence to zero also disables cached pheromone steering immediately. No pheromone channel, deposition strength or evaporation behavior was changed in this revision.

### Bounded route compression

AntExcavation.RouteMemory.cs retains a fixed 64-point array, chronological order, excavation-side origin and latest entrance-side endpoint. Spatial samples are supplemented by actual movement-direction changes so bends are not missed between deposits. Approximately collinear interior samples (dot > 0.98, error <= 0.03 units) may be removed only if a navigation-footprint sweep certifies the shortcut. Significant bends are not removed merely to meet the budget. Compression never searches for a route outside the known journey.

At capacity, it searches the bounded interior set for a safe redundant point. If none exists, the retained interior prefix and origin remain, the latest endpoint is updated, and loss of intermediate detail is reported as truncation/discarded samples. Any uncertifiable replacement segment is an explicit gap. It never claims that an overcomplex route is fully represented. Some routes require more essential geometry than 64 slots; the preserved parts plus local recovery may still be insufficient.

The actual stopped entrance position is finalized when CarryingDirt transitions to DepositingDirt, before the existing blink. This preserves the entrance endpoint even if it is less than a normal sample interval from the last deposit. The blink script itself is unchanged, as are its duration, load accounting, visibility restoration and safe heading synchronization. Return initialization starts at the finalized endpoint and does not overwrite the first route objective with the reversed heading.

### Immediate objectives and local movement

The stable final destination remains rememberedWorkingPosition/cycleGoal. The movement controller receives a separate immediate waypoint or local cue objective; BorderGoal uses that same point. Dirt-specific border exit requires that immediate point's swept route to be clear, with the existing minimum border distance and confirmation duration. It does not require final-site visibility. A deliberate objective change during border following resets exit confirmation and keeps the current following side/perimeter state.

A related near-waypoint defect was reproduced: ordinary lookahead could detect a wall beyond the local waypoint and initiate an unnecessary border detour. A still-turning old heading could also carry the ant past a short route leg. Dirt travel now caps lookahead/step to the immediate goal and turns in place before large heading changes (within about ten degrees before moving). Actual angular improvement is not counted as a physical stall. These branches require excavationTravelActive; surface steering, permanent-obstacle side selection, collision radii and traffic logic are unchanged.

### Progress and bounded recovery

Three quantities are independent: physical no-movement time, best progress toward the held waypoint/advancement through the route, and best progress toward the final site. Meaningful reductions use a 0.03-unit tolerance rather than oscillating position deltas. Reaching or safely bypassing a waypoint counts as route progress even when straight-line distance to the final site increases.

The existing Dirt Navigation Stall Timeout still handles physical immobility. The new **Return Route Progress Timeout**, default **12 seconds**, detects movement with no useful local progress regardless of pheromone activity; it allows twice that window while following an obstacle. The final-distance clock is diagnostic, not a rule that forbids valid detours away from the site.

Corrections preserve the destination, waypoint array and held cursor, suppress unhelpful pheromone, and use the immediate objective as their reference. A failed waypoint is cooled down for three seconds; only a certified local bypass can advance past it during that interval. Otherwise it waits briefly instead of immediately reselecting the same failed goal. The existing three-attempt local recovery/five-second safe-wait policy remains. Exhausting an episode reports the reason and retained memory, rather than silently resetting the excavation site or beginning unrelated digging.

Diagnostics distinguish personal route, pheromone-assisted route, direct memory fallback, border following, turning, recovery, cooled-waypoint wait and safe recovery wait. They include final/immediate positions, cursor/count/distances, physical movement without local progress, local progress without final progress, timers, raw/stored/compressed/discarded samples, capacity/truncation/origin/endpoint span, and start/end memory revisions. Meaningful mode/waypoint transitions and failures are logged; there is no new per-frame Console stream.

### Changed files and validation commands

Runtime changes: AntExcavation.Route.cs, new AntExcavation.RouteMemory.cs, new AntExcavation.RouteProgress.cs, AntExcavation.Cycle.cs, AntMovement.Excavation.cs, and dirt-only hooks in AntMovement.cs. New Tools/Validation/ExcavationReturnValidation.cs supplies focused native fixtures; AutonomousExcavationValidation.cs adds repeated pheromone-off journeys; Run-BorderValidation.ps1 exposes the new switch. Project compile metadata and this documentation were updated. AntExcavation.Blink.cs, AntMovement.Traffic.cs, PheromoneGrid.Excavation.cs, terrain/grid dimensions, target selection, work sampling/rate, food behavior and physical parameters were not changed.

    powershell -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -ExcavationReturn
    powershell -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -AutonomousExcavation

The focused fixture includes a 40m / >160 raw-sample route compressed with both endpoints intact, a real 45m L-corridor return with pheromone disabled, an occluded final destination with reachable waypoint/border exit, a wall beyond a close waypoint, an explicitly overcomplex 110-sample route, physical wandering without local progress, useful local progress away from the final site, and a ray-visible gap too narrow for the navigation footprint. Existing real-cycle tests retain two normal-time plus twenty accelerated fixed-step cycles, now including ten consecutive journeys with pheromone influence zero before restoring it.

Remaining limits: finite memory can explicitly truncate very complex routes; dynamic blockage or geometry incompatible with the unchanged 0.150 navigation footprint may still require waiting/recovery. No global pathfinding, complete terrain map, shape preference, new role or arbitrary increase in history capacity was introduced. Long manual runs, arbitrary tunnel networks and many-ant performance remain unverified. Intentional work-site changes after excavation and nearest-soil selection can still change nest shape; they are distinct from return-memory loss.

Validation completed: 74 native Unity check groups passed (8 focused return-route, 22 autonomous excavation, and 44 navigation/traffic/food regression groups). This includes 22 real excavation/deposit/return cycles, ten consecutive journeys with pheromone influence zero, and the separate 45m L-corridor return. The editor C# project compiled with zero errors and two existing obsolete landmark-API warnings. Unity's batch editor also emitted an internal SearchDatabase exception; the validation checks completed successfully. These fixtures do not reproduce every possible manual tunnel layout or establish many-ant performance.

## Persistent excavation intention and reservations

Dig Mode now starts an excavation effort at the ant's current position and heading when local soil selection first runs. `originalExcavationPosition` and `preferredExcavationDirection` stay fixed through sideways digging, dirt delivery, entrance blink and return. `excavationFront` advances to the actual working position after successful excavation. The return destination remains the existing latest `rememberedWorkingPosition`, never the original effort position.

An effort ends explicitly when Dig Mode is disabled, the component is disabled/destroyed, eligibility/task ownership is lost, or world membership changes. Re-enabling eligible Dig Mode begins a new effort from its then-current position/heading. Target abandonment, local retry, temporary lack of soil, and ordinary dirt-cycle transitions do not reset the intention. If no local target is valid, existing bounded exclusions and half-second retries remain in effect; there is no automatic random redirection or global route search.

Local selection keeps the existing two-metre search and all exposed-face/working-position/footprint checks. Available forward cells within a 60-degree cone receive priority over lateral alternatives. Within each tier, distance and alignment break ties. Strongly rearward candidates are excluded. Reservations and temporary failed-target exclusions remove unavailable candidates before expensive stance validation. A lateral choice does not rotate the stored preferred direction. This is a local preference, not a guaranteed tunnel shape or expansion planner.

`SoilTerrainData` holds one owner reference per cell (a fixed array sized with the existing grid). Solid + no owner means available; solid + owner means reserved; Open means excavated. `TryReserve` checks and assigns in one main-thread operation before the ant commits its target. Work on a reserved cell is accepted only from its owner. ClearTarget releases ownership on abandonment, task changes, manual removal, mode/component disable and world changes. Successful excavation clears ownership before publishing CellChanged. Destroyed/disabled owners are also pruned on lookup. Manual excavation remains able to remove a reserved cell, cancelling the ant's target without awarding it a dirt load. Reservation queries are O(1); no cell GameObjects or full-grid reservation scans were added.

New Inspector setting: **Excavation Duration**, default **3 seconds** of aligned active work for a fresh cell. It replaces `diggingWorkRate`; the saved SampleScene test ant is explicitly set to 3. Work is scaled by the cell's RequiredExcavationWork so hardness configuration does not accidentally alter this duration. Interruptions release ownership but retain cell-owned progress; a later owner finishes the remainder. Turning or approaching contributes no work. One ant-completed cell still awards exactly one dirt load.

DigDiagnostic now includes effort activity, original position, persistent direction, current front, target, reservation owner, progress, duration, forward/side selection reason, and effort termination reason. Runtime files changed: AntExcavation.cs, AntExcavation.Cycle.cs, AntExcavation.Diagnostics.cs, SoilTerrainData.cs and UndergroundTerrain.cs, plus the scene's duration setting. Route memory, route guidance, blink, traffic, terrain dimensions and footprint parameters are unchanged.

AutonomousExcavationValidation was updated to replace obsolete shared-target expectations with exclusive reservation/cleanup tests and add a forward-unavailable sideways-fallback fixture. The existing carrying/blink/return regression fixtures remain in use. Repeated-cycle fixtures explicitly use a shorter one-second duration for test throughput; the default-duration fixture verifies the three-second work rate. Manual observation is still needed for long-run tunnel morphology, congestion at many adjacent working faces, and performance at large colony sizes.

Validation for this update: all 23 autonomous excavation groups and 8 return-route groups passed in native Unity (31 total). The real-cycle fixture completed 22 dirt delivery/return cycles, including ten consecutive pheromone-disabled returns; the separate 45m L-corridor return also passed. Compilation succeeded with zero errors and the two existing obsolete landmark API warnings. Batch Unity emitted its existing internal SearchDatabase startup exception; both test runners completed with exit code zero. Long-run tunnel shape and many-ant congestion/performance require manual testing.
