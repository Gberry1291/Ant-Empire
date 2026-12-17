# Food trail recovery after traffic

> **Archived investigation.** Manual Unity testing found continued divergence and
> a new freeze at the food source. The implementation and runner switch were
> reverted. The results below describe the withdrawn implementation.
> `FoodTrailTrafficValidation.cs` depends on removed diagnostics and is retained
> for reference only. [Archived traces](FoodTrailTrafficTraces.zip) contain
> `before.txt` (baseline) and `traffic.txt` (withdrawn implementation).

## Historical reproduction

The isolated Unity Play Mode fixture used this command before the rollback.

```powershell
.\Tools\Validation\Run-BorderValidation.ps1 -FoodTrailTraffic -ValidationWorkspace TrailCheck
```

The runner writes `Temp/TrailCheck/FoodTrailTrafficValidation.log` and a tick trace in
`Temp/TrailCheck/traffic.txt`. The trace records the start position, then the
results of each movement update. The candidate column retains the last sampled
direction when sensing is suspended. A tick represents 20 ms. The tests call
the actual movement update in a fixed order with estimation error and evaporation
disabled. The two endpoint tests also simulate 2D physics with enabled workers.

In `wide10`, two workers start at (10, 10.08) and (8.6, 10.08) on a one-cell
horizontal ribbon crossed by a vertical branch in column 10. Speeds are 1.4
and 2 units/s. The leader stops for ticks 42 through 129. The enlarged 0.4-unit
radii stress lateral displacement. The fixture seeds the route, load and home
vector and lets the workers choose their own trail headings and maneuvers.
Straight catch-up without the stop followed normally before and after the change.

## Recorded sequence

| Tick | Original follower | Corrected follower |
| --- | --- | --- |
| 42 | Pass begins with heading (0.996, 0.084) | Same heading captured |
| 63 | Samples the crossing while passing and commits to (0.918, 0.396) | Keeps the captured heading |
| 84 | Off the ribbon at (11.149, 9.395), selects (-0.391, 0.920), triggering `Passing route changed` | Continues passing with the original intention |
| 107–108 | Already in another maneuver | In the outbound trace, `Passing peer cleared` ends movement for one tick. The next update steers toward (0.562, 0.827) while preserving (0.996, 0.084) |
| 138 | The original outbound worker has committed westward | Outbound worker resumes ordinary travel on the ribbon |

The old selection rule accepted a continuation while off the trail once joined.
Each new heading became the reference for the next angle check. The altered
intention also fed back into traffic classification. The release step itself
did not overwrite the heading.

## Integration

`AntMovement.Traffic.cs` flags emergency separation and alternate fan directions.
`AntMovement.cs` combines that flag with existing traffic ownership after movement.
This covers the first adjustment and the stationary release step. Speed-only
following continues normally. A worker still approaching its first trail resumes
initial selection without a fabricated commitment.

During an interruption the worker skips route selection, timeout progression,
travel credit and circuit checks. Actual displacement still updates path integration.
Recovery samples immediately and uses a temporary forward and lateral steering
target. A continuation must pass local trail, obstacle and alignment checks
against the stored direction. A forward step on the trail restores ordinary
selection. Additional interruptions retain the reference and remaining time.
The normal loss timeout and task-specific fallback still apply.

## Automated results

| Case | Before | After |
| --- | --- | --- |
| Crossing branch, outbound | Follower reversed and reached x=0. Longest stationary stretch 4.28 s | Both crossed x=21. Active recovery 0.60 s |
| Crossing branch, inbound | Follower turned up the branch and lost the trail near (10.56, 31.24) | Both crossed x=21. Active recovery 0.72 s |
| Missing continuation | Trail abandoned in both directions | About 6 s of recovery, then exploration outbound and homing inbound |
| Real endpoints after passing | No baseline endpoint measurement | 2/2 pickups and 2/2 deliveries |

All 36 continuous-route runs reached their checkpoints with no flagged reversals
or abandonment. Two additional missing-route runs verified fallback. A reversal
here means a joined heading with forward component below -0.25 on the fixture's
intended axis. The longest successful active recovery was 1.32 s. The longest
stationary stretch measured for the last worker was 0.58 s in crossing traffic.
These durations exclude maneuver time from the recovery clock.

The existing suites logged 126 passing checks across trail detection, selection,
following and deposition, collection and return orientation, scent recovery,
traffic, collision avoidance, border navigation, portals, autonomous excavation
and queen chambers. The portal, queen and excavation logs also contained a
Unity Editor SearchDatabase indexing exception during startup. Their gameplay
checks completed and the runners reported success.

The deposition code samples the actual segment at half-cell spacing, including
traffic displacement. The loaded crossing activated two new cells during traffic.
The outbound case reproduced the same initial divergence without depositing.
Inbound filtering excludes newly created cells from that return's snapshot.
Deposition remains unchanged. Effects on later journeys through reinforced or
new cells remain possible.

## Limits

The fixture reproduces a mechanism under controlled geometry. It does not
establish the cause of every rear-end event in the authored scene. Unity entity
priority can vary between runs. For a manual check, observe both polarities with
scene-sized workers, natural stops, evaporation and repeated trips through
intersections. Compare the Inspector's preserved direction, current commitment
and recovery outcome with the physical ribbon and actual deliveries.
