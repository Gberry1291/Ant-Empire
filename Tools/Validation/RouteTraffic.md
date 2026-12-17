# Surface traffic at food trails

## What changed

The archived interruption experiment was absent from the active scripts. Its notes,
fixture and traces remain untouched. The manual .35 continuing and .5 initial
following thresholds and the working scene edits were retained.

Previously a stationary leader lost its following classification immediately.
A peer inside the forward strip could start a right-hand pass even if it would
clear before contact. When the sweep constrained a step, the alternate fan
could turn as far as 140 degrees without a pass. An overlap also produces an
outward step. A stalled head-on pass can initiate retreat and requests for room.
Only the first three mechanisms needed changes for ordinary crossings.

* `Assets/Scripts/AntMovement.Traffic.cs` derives commitment from joined trail,
  visual and task state. The crossing ranks are loaded trail 5, empty trail 4,
  other loaded 3, destination or scent or integration 2 and exploration 1.
  Equal ranks use the existing entity tie break. Ordinary passing retains its
  loaded-first comparison. Excavation routes have no new policy.
* `Assets/Scripts/AntMovement.cs` clears inactive agreements and skips exploration
  progress and zigzag advancement during a stationary yield. Trail sampling,
  collection, return rotation, displacement accounting and deposition are unchanged.
* `Tools/Validation/RouteTrafficValidation.cs` and
  `Tools/Validation/Run-BorderValidation.ps1` provide the Play Mode checks below.

## Encounter decisions

At least one worker must have joined a surface food trail for crossing priority.
The policy excludes border steering, portal approaches, excavation control,
active passes, collection and return rotation. The same-direction test comes
first. Opposing headings below a dot product of −0.4 retain ordinary passing.
For other angles the workers project closest approach over at most one second
within the existing nearby query. They compare the predicted separation with
both footprints, clearance and 0.02 units of margin.

The waiting worker records one peer and its task. Both consult that decision
before assigning fresh ranks. The waiting worker retains its route while the
winner crosses its forward strip, then releases once the projected step is
clear. Changes of task, eligibility or peer availability invalidate the decision.
The physical sweep still limits the winner. If the waiter already occupies the
winner's corridor, it can step backward along its own route after the yield delay.
Overlap separation and retreat requests take precedence.

The Inspector's Route Stall Timeout defaults to two seconds. Forward progress
of 0.025 units refreshes the stall clock. A stall or three times the timeout
in one agreement allows ordinary avoidance for the passing commitment interval.
Accumulated waiting earns precedence for a new encounter until the worker
has advanced one body diameter. This is local fairness, with no guarantee in
a permanently blocked corridor. The traffic readout shows peer, role, wait,
reason, escalation and release. Log Traffic Events enables transition messages.

Two limited surface endpoint corrections also affect workers without a joined
trail. Workers approaching the same pickup can briefly queue behind a collector.
Workers stalled at the same visible food or nonportal nest stop treating a more
distant worker as a leader. These address observed reciprocal and multi-worker
queues without granting crossing priority to flexible-only pairs. Collection and
rotation never promise translation. Longer stops still permit passing.

## Automated measurements

Run from the repository root with the Unity Editor closed for the chosen
temporary workspace.

```powershell
.\Tools\Validation\Run-BorderValidation.ps1 -RouteTraffic -ValidationWorkspace RouteCheck
```

The log is `Temp/RouteCheck/RouteTrafficValidation.log`. For comparison the
original scripts were used in an isolated project with the manual thresholds
restored and new-policy assertions omitted. These are individual runs.
Unity entity priorities vary across projects.

The motor tests use 20 ms steps, a physical radius of 0.15, a 0.1 trigger
radius and 0.02 clearance. They supply fixed intentions, so lateral deviation
is distance from the requested line, not a count of lost pheromone trails.
All workers cleared their checkpoints before and after.

| Encounter | Pass starts before → after | Maximum lateral units before → after | Revised stationary worker-ticks |
| --- | --- | --- | --- |
| Trail and explorer | 2 → 0 | 0.268 → 0 | 27 |
| Equal trails | 2 → 0 | 0.268 → 0 | 27–28 |
| Loaded and empty trails | 1 → 0 | 0 → 0 | 27 |
| Oblique | 2 → 0 | 0.252 → 0 | 25 |
| Four with a paused leader and crossing | 2 → 0 | 0.340 → 0 | 151 |
| Sixteen loaded workers and explorer | 12 → 0 | 7.634 → 0 | 155 |
| Head-on | 2 → 2 | 0.180 → 0.180 | 12 |
| Waiter already in corridor | 2 → 0 | 0.126 → 0 | 98 |

The explorer crossed the stream center at tick 135 versus 93 originally.
The revised policy trades some speed for route retention. The closest measured
separation was 0.320 units. A separate check covered reverse update order,
disable, repeat encounter and a priority worker making no progress.

On a seeded ribbon with a branch and a stopped leader, both workers picked up
food outbound and both delivered inbound in both versions. The three-worker
tests below started without a seeded route or load. They used vision, sensing,
physics triggers, one-second collection, in-place turns, evaporation and
storage. Each manually advanced 30 seconds of movement and physics.

| Start | Baseline pickups / deliveries | Revised run A | Revised run B |
| --- | --- | --- | --- |
| Nearby food | 13 / 13 | 21 / 19 | 15 / 14 |
| Two simultaneous pickups | 10 / 8 | 21 / 21 | 11 / 9 |

All revised workers delivered at least twice. In run B some loaded workers
later traveled several units away from the nest. Similar divergence occurred
on the original scripts. These runs cannot establish that incorrect trail
choices are fixed or quantify reversal frequency in the authored scene.
The fixture steps methods in a fixed order and does not reproduce all game
timers, player actions or the scene layout.

## Regression and manual checks

The Unity suites covered food trail deposition, detection and following,
target arrival, return orientation, traffic, collision avoidance, borders,
portals, autonomous excavation and queen chambers. An early portal test
stopped delivering at eight workers before the endpoint queue correction.
The subsequent 60-second portal checks completed with 13, 25, 14 and 55
deliveries at one, two, four and eight workers. The four-worker run had gaps
over eight seconds while loaded workers were following near the entrance.
The portal, excavation and queen logs also recorded a Unity Editor
SearchDatabase indexing exception. Gameplay assertions completed.

No manual Editor gameplay session was performed. Recommended checks in
`SampleScene` with normal evaporation and worker settings follow.

1. Let workers establish a trail. Watch a faster follower catch a stopped
   worker outbound and inbound. Compare navigation, movement and executed
   directions and verify the queue clears without lateral pressure.
2. Cross that trail with explorers and another food route at right and oblique
   angles. Check equal and unequal loads, then repeat with the same pair.
   Watch for one stable waiter and actual resumption after clearance.
3. Place food within sight of the entrance, then just beyond it. Observe
   simultaneous pickups, complete turns, loaded departures and incoming
   workers for several minutes. Record storage increases, wrong-way travel
   and the longest interval without delivery.
4. Repeat with four and eight workers around the portal and a longer stream
   at a crossing. Check reservations, queue release, head-on passes and
   ordinary retreat in narrow space. Compare delivery gaps with the automated
   observations above.
