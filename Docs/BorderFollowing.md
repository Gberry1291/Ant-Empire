# Phase 1 border navigation

## Integration

AntMovement retains its behavioral state (FollowingScent, ReturningToNest, PersistentSearch, etc.) and adds a separate FollowingBorder navigation override inside MoveWithObstacles. All displacement still ends in the same circle sweep and kinematic Rigidbody2D position write. FixedUpdate continues to integrate actual displacement into the home vector and central exploration deposition. Landmark inference remains diagnostic only.

The existing sensing routine now returns the nearest hit as well as free distance, using its reused 32-hit buffer and trigger/layer filter. Border following uses a fixed set of scalar/vector fields and collider/source references, with no position lists, obstacle graphs or global manager.

## Navigation

On first obstruction, local tangent clearance and goal alignment choose a side. A recently failed approach chooses the opposite side. The side stays fixed through normal following. Three side/diagonal probes and a forward probe supply local surface normals; the tangent and a clearance correction determine the next heading. A bounded direction fan handles blocked tangents and concave pockets. If contact disappears at an end, the ant curls toward the chosen wall side and tries to reacquire it. The final movement sweep always remains authoritative.

Switching locally sensed colliders updates the current surface without restarting distance, loop or side state. No collider bounds or complete obstacle geometry are used to calculate routes.

Food/nest scent comparison cannot reverse the underlying heading during a detour. Exit goals use four nearby scent-strength samples on the cached detected food source or nest scent, the current PI home vector, the remembered-food vector, or the exploration heading. Scent gradients are refreshed at the existing scent-check interval. Outside border mode the original scent algorithm remains active.

An exit requires the goal heading to be physically clear over Border Exit Clearance (at least the existing detection distance and full movement step), a brief confirmation period, and some actual detour travel. The scent comparison baseline is refreshed on exit. There is no requirement to complete a whole perimeter before using an available route.

## Failure handling

The loop anchor initially records entry, then settles once when the ant acquires preferred boundary clearance. Loop detection requires departure beyond twice the position tolerance, the minimum actual travel, a return near the anchor, a compatible heading, and a currently blocked goal. Collider changes never reset this evidence. This is a likely unsuccessful circuit, not proof of inaccessible food.

A failed circuit records one temporary failed position, side, expiry and attempt count. Reentry near that location tries the opposite side. After two failed food approaches, food-scent acquisition is suppressed briefly while normal search resumes. Physical food contact still takes priority. Exploring ants report one failure to the existing frustration system. Homing ants keep returning and retain their food load.

A genuinely stationary detour first tries the local fan, then reverses side once after the existing Obstacle Failure Interval. Only a second sustained inability to move reports a failed dead end. Productive movement has no time limit. Exploration's no-discovery penalties and routine sniffing are deferred during an active detour; discovery, food, radius/grid bounds and higher-priority behavior still apply. Persistent-search distance continues measuring actual travel and is assessed when border mode finishes.

## Inspector and debugging

Expand Ant simulation settings, then Border Following:

- Border Clearance: preferred surface gap beyond Physical Radius (0.1).
- Border Correction Strength: gap correction (2).
- Border Exit Clearance: clear goal-direction lookahead (1.5).
- Border Exit Confirmation: clear-route hysteresis (0.3 seconds).
- Border Minimum Loop Distance: actual travel before circuit detection (6).
- Border Loop Position Tolerance: approximate anchor matching (0.6).
- Border Loop Heading Tolerance: allowed heading difference (55 degrees).
- Failed Detour Memory Seconds: temporary retry/food-approach suppression window (15).

Existing physical footprint, detection distance, obstacle mask, collision clearance and blocked-failure interval are reused. The selected-ant Inspector adds NAVIGATION STATUS without changing landmark map calculations. Show Obstacle Debug adds a magenta loop-anchor circle, surface normal and clearance ring alongside the existing desired/executed headings. No debug objects or routine logs are created.

## Limits

One anchor cannot recognize every multi-obstacle loop. Local steering is not a maze solver or a guarantee of reaching enclosed goals. A truly sealed pocket can leave a homing ant unable to move, but its food and delivery goal remain intact. Spawn-overlap recovery and moving obstacles sweeping through ants remain outside this phase. Very high speed requires correspondingly useful sensing/exit distances; the full-step sweep still prevents tunneling. Existing home-vector exhaustion behavior is unchanged.

## Validation

Build: `dotnet build Assembly-CSharp-Editor.csproj --no-restore` passes with nine pre-existing obsolete Unity API warnings and no errors.

The isolated Unity 6000.6.4f1 Play Mode/Physics2D harness passes these checks: unobstructed travel; single stick and rounded obstacle with no footprint penetration; extended wall (over 15 units of lateral detour); gap smaller than the footprint; nearby sticks; explicit collider handoff preserving anchor and distance; six independent ants; empty and loaded homing with actual-displacement PI and exploration-deposition rules; enclosed scent loop; delivery priority after failure; and navigation reset at nest arrival.

Run `Tools/Validation/Run-BorderValidation.ps1` to reproduce. It copies scripts into Temp/BorderValidation and starts a separate headless Unity editor; it does not load or modify your working scene. The harness invokes navigation steps directly during Play Mode with synchronized physics queries. This is deterministic integration coverage, not a substitute for visual tuning or long-running scene simulation. It skips normal ant Start and configures goals explicitly, so physical food collection/trigger timing and full colony behavior still need scene testing. Results are written to Temp/BorderValidation.log. The validator source lives outside Assets and is not included in game builds.

## Event-based navigation diagnostics

Enable **Debug Navigation Events** under **Ant simulation settings > Navigation Event Diagnostics** on the ant being investigated. Filter the Unity Console for `[Navigation ant=` and disable Console Collapse to preserve event order. Click a message to select its ant. Logging defaults off; Navigation Event Log Limit defaults to 200 messages per ant per Play session. Increase the limit or restart Play Mode if it is exhausted.

Events are `BorderEntered`, `BorderExited`, `BorderDirectionChanged`, `BorderSideReversed`, and `FoodScentReversal`. Each record includes the ant ID, time, entry sequence number, behavioral state, current navigation mode, most recent border-exit reason, whether that event triggered food reversal or changed border heading/side, side, position, current obstacle, heading, and actual distance since the most recent entry. A new entry also includes the previous entry's accumulated distance for correlating rapid exit/reentry. Food-reversal records include the world-space goal before and after reversal.

`distanceSinceEntry` continues increasing in Direct mode; `borderDistance` is the existing border-only counter. This distinction makes post-exit reversals visible. Heading-change events compare against the last reported border heading, so gradual turns accumulate until Navigation Direction Event Angle (45 degrees by default) is reached. Side reversal is recorded immediately. These diagnostic counters do not feed movement decisions or consume random samples.

Interpret a trace as follows:

- Direction-change events with the same entry number and FollowingBorder mode mean the ant rounded/reversed within the same detour.
- BorderExited with `Useful route found`, followed by FoodScentReversal in Direct mode, identifies reversal by the ordinary scent algorithm after exit.
- A subsequent BorderEntered with a new entry number identifies a fresh obstacle encounter. Its obstacle name and previous entry distance help distinguish immediate reentry from continued border following.

There is no per-frame logging or position history. The heading threshold and total message cap bound output. The isolated validator checks entry/exit events, corner direction events, food reversal after exit, Direct-distance accumulation, reentry correlation, and the logging cap in addition to its existing movement checks.

## Controlled experiment: arrival versus ordinary exit

Ordinary `Useful route found` exits are currently commented out intentionally. The previous general-navigation validator expects those exits and is not the acceptance test for this experiment. Run `Tools/Validation/Run-BorderValidation.ps1 -TargetArrivalExperiment` instead.

The production change is limited to immediate border cleanup in two existing arrival paths:

- `OnTriggerEnter2D`: after the existing behavioral exclusions and available FoodSource check, `EndBorder("Food reached")` runs before the existing Collecting transition. No scent radius is interpreted as physical arrival. `CollectFood` still owns the collection wait, quantity request, food memory and return-state transition. Collection remains stationary.
- `CheckNestArrival`: after the existing nestArrivalRadius condition succeeds, `EndBorder("Nest reached")` runs before entering AtNest. `ReturnToNest`/`FollowNestScent` already return on a successful arrival check. FixedUpdate's existing EnterNest call still owns DepositFood and rest/retry behavior. No new movement is added on arrival.

Food contact already worked independently of the steering override: it selected Collecting, and the next FixedUpdate cleared border navigation through its general stationary-state guard. The experiment now gives that contact an immediate, explicit Food reached exit instead. Food can appear ignored because disabling all ordinary goal-clear exits also prevents the ant from taking a clear scent-directed route away from the boundary. Unless its boundary route actually touches the food collider, there is no physical food arrival to process. Trigger/collider setup and availability still matter; detecting scent alone is intentionally insufficient.

Loop detection, failure retries, disable cleanup, paused-behavior cleanup and the existing blocked-retreat policy remain in place. The isolated experiment checks dispatch actual Physics2D food-trigger callbacks, collect a real FoodSource portion, deposit that load through the existing nest storage path, reject scent-only arrival, retain border commitment despite a clear goal, and exercise the existing loop condition plus disable/paused safety exits. The loop check seeds the preexisting loop evidence; it does not claim a full natural circuit test for this experimental policy.

## Fresh food-scent handoff

A fresh food-scent encounter now ends border following with `Fresh food scent detected`. This is a steering handoff, not physical target arrival: collection still requires the existing collider contact and available FoodSource checks.

One boolean remembers whether the last existing food-scent sample was detectable (`strength > 0`). `CheckForFoodScent` updates it on detection or no detection; `FollowScent` updates it at its existing scent-check interval, even while FollowingBorder overrides movement. An undetectable-to-detectable transition ends border mode once. Continuous detectable scent does not repeatedly exit, and an observed loss rearms the handoff for reacquisition around an obstacle. No new scan, sampling timer, scent threshold, state or cooldown is added. While following a border, FollowScent continues using its existing cached detected-source strength query.

On a fresh handoff, FollowScent skips the ordinary strength comparison for that sample because EndBorder has just reset its baseline. Existing scent navigation resumes on the next tick; existing collision checks can start another detour only if subsequent movement is blocked. The original goal-clear Useful route found block remains disabled. Navigation Status displays the fresh-scent reason through the existing last detour result.

Focused handoff checks can be reproduced with `Tools/Validation/Run-BorderValidation.ps1 -FreshFoodScent`. This validator establishes a continuous encounter, samples loss outside the radius, samples reacquisition while behavior remains FollowingScent, verifies no immediate reversal, verifies no repeated exit during continuous scent, checks initial detection while border following, and checks the Navigation Status reason. It does not require the older arrival experiment's immediate physical-contact cleanup, which is separate from this change.

## Current experiment: food-scent recovery replaces fresh encounters

This supersedes the fresh-scent handoff above. `hadDetectableFoodScent` and `ObserveFoodScentEncounter` are removed. The previous FreshFoodScent validator describes the superseded experiment; run `Tools/Validation/Run-BorderValidation.ps1 -FoodScentRecovery` for the current policy.

`BeginBorder` initializes the minimum strength from the tracked source at the ant's current position. `FollowScent` calls `TryExitBorderOnFoodScentRecovery` at its existing scent-check interval. That helper updates the minimum and exits only if the minimum is at most 25% of the source's configured scentStrength and the current strength is at least 10% of configured strength above the minimum. Scent need not reach zero. A source change resets the minimum so evidence and normalization from different sources cannot mix.

On recovery, the helper obtains a freshly sampled local direction through `BorderGoal(requireScentGradient: true)`, calls `EndBorder("Food scent recovered")`, converts that direction to local space for generalDirection, and resets scentCheckTimer. It skips the ordinary comparison for that sample, preserving EndBorder's current-strength baseline. The next ordinary comparison occurs after normal movement and the existing check interval. If the local gradient is undefined, the helper waits rather than falling back to an old heading. Other BorderGoal callers retain their existing fallback behavior.

CheckForFoodScent retains its original detection/state transitions with the obsolete encounter observer removed. Ordinary Useful route found exits remain commented out. Border movement, corner handling, loop detection, nest/exploration logic and FoodScent calculations are unchanged. Recovery adds a float minimum and one source reference; it performs no new global source scan.

Focused isolated Unity checks cover continuously positive weak scent, insufficient recovery, minima above 25%, source-strength scaling, recovery from zero, minimum reset at entry/source changes, rotated local-space gradient handoff, undefined-gradient rejection, baseline/timer reset, the first normal comparison, the homing guard, disabled ordinary exits and disable cleanup.

## Return-home-only clear-route exit

`ReturningToNest` can now exit border following with `Useful route found`. `BeginBorder` records `homeVector.magnitude` as borderEntryHomeDistance. `MoveAlongBorder` refreshes the PI home direction every tick for this behavior, then applies the existing goalClear lookahead, borderClearTime confirmation, and minimum border distance. It also requires current home-vector magnitude plus Border Home Progress Tolerance to be no greater than the entry estimate. This Inspector tolerance defaults to 0.15 world units (runtime minimum 0.01) to avoid interpreting tiny estimation changes as progress.

The exit calls EndBorder and performs the existing swept clear-goal step. It does not require reaching the estimated origin. No home-vector integration or corner/collision code changes. FollowingScent, FollowingNestScent and exploration cannot use this exit; successful food-scent recovery remains separate and unchanged. Existing loop detection and retry policy remain available when progress is unavailable, and failure retains the load and homing state.

Run `Tools/Validation/Run-BorderValidation.ps1 -ReturnHomeExit` for isolated checks of all exit gates, current versus cached home heading, entry-distance recording, a loaded ant's complete stick detour, actual-displacement PI, behavior restrictions, and loop-failure fallback preserving delivery. `-FoodScentRecovery` runs the unchanged food-recovery regression checks.
