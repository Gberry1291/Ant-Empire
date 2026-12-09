# Landmark spatial memory: observational Phases 1 and 2

Each ant owns a plain `AntLandmarkMemory` instance. No additional component or
manager needs attaching. The existing landmark registry and discovery/recognition
sets still supply the identities and currently visible landmarks. The network is
cleared between Play sessions, including when reloads are disabled.

## Coordinate convention and sensing

`homeVector` points from the ant toward its estimated nest; `-homeVector` is its
estimated nest-relative position. A confirmed nest entry resets the next trip's
origin through the existing navigation code. The spatial-memory code never writes
`homeVector`, food memory, heading, or state.

An observation is a noisy vector to the landmark's **transform position**. Detection
continues to use collider geometry. In particular, a long stick can be detected
near an end while its reference point is far away and uncertain. Long or irregular
objects may eventually need multiple recognizable features.

Observations are rotated by the existing `directionEstimationRotation`, then have
additional bearing and fractional-distance errors applied. Noise uses a private
`System.Random`, preserving Unity's movement/exploration random sequence.
Observation vectors and movement estimates therefore use compatible axes. These
are imperfect readings in the simulation's XY representation, not a calibrated
compass or a second navigation system.

Defaults under **Landmark Spatial Memory (Observation Only)**:

| Setting | Default |
| --- | --- |
| Landmark Bearing Error Degrees | 3 degrees, uniform maximum error |
| Landmark Distance Error Fraction | 0.08, uniform maximum fractional error |
| Landmark Uncertainty Per Unit | 0.02, extra standard-deviation growth per unit |
| Landmark Independent Baseline | 2 units |
| Maximum Landmark Observation Uncertainty | 3 units of standard deviation |

These are tunable engineering assumptions, not established biological accuracies.
The existing landmark check interval still controls sampling.

## Relationship uncertainty

Local measurement variance is

`0.05^2 + distance^2 * ((distanceError^2 + bearingErrorRadians^2)/3 + growth^2)`.

The `/3` converts uniform error bounds to variance. The shared heading variance
uses the existing movement bearing-error bound in radians, squared, divided by 3.
It is retained separately from local sensor noise.

For simultaneous observations A and B, the stored offset is `B.vector - A.vector`.
The relationship variance is the sum of local measurement variances plus shared
heading variance times **separation squared**, rather than treating the shared
heading error as independent for A and B. No cross-edge independence is assumed
and no global graph optimization is performed.

The nest has an explicit `Nest` node. While nest scent is detectable, the sensory
adapter generates a noisy nest vector; being inside its scent radius is not an
exact position fix. This idealized adapter assumes scent recognition can supply
a noisy relative bearing/range reading. It does not change nest-scent navigation.
Confirmed physical entry supplies a zero relative vector with variance reflecting
`nestArrivalRadius`, and forces a sample on that entry frame.

Without a reliable nest observation, a landmark may receive one tentative nest
offset: `-homeVector + observedVector`. Its variance includes accumulated
path-integration uncertainty and an additional 2-unit standard-deviation floor.
Tentative confidence is capped at 0.25 and repeated path-integration placements
are not fused as corroboration. Better sensory evidence can later update the link.
An anchor upgrade within the same heading-error epoch retains a shared-orientation
variance floor and does not increment the independent-observation count.
The accepted sensory viewpoint replaces tentative viewpoint metadata, so a long
trip's old path uncertainty does not permanently block subsequent sensory updates.

## Independent evidence and updates

Connections are stored once, with canonical endpoint order; reversing a connection
negates its offset. Nest and landmark nodes are personal to an ant.

Accepted evidence records only its estimated observer position, position uncertainty,
heading-error epoch, and journey number. This is sparse observation metadata, not a traveled path.
A new sensory update must be separated from every accepted viewpoint by at least
the configured baseline **plus both position-uncertainty estimates**. If a shared
heading error exists, it must also come from a different heading-error epoch.
This conservative gate can reject useful updates on long, uncertain trips.
Recognition events and detection-boundary crossings do not bypass the gate.

Updates use a variance-based gain capped at 0.5. Residual disagreement contributes
to posterior variance. Residual squared above four times the sum of prior and
measurement variances is a significant conflict: gain is reduced further and
uncertainty increases. One noisy reading cannot simply replace established memory.

Confidence is `1/(1 + variance)` using a one-square-unit reference scale. It is a
heuristic reliability score, not a probability. `independentObservations` counts
accepted evidence, not detection checks. First-journey metadata is retained for
later work on independent trips.

## Phase 2: selected-ant memory inspector

Enter Play Mode, select an ant GameObject in the Hierarchy, and enable Scene view
Gizmos. The AntMovement Inspector displays its live memory, connection details,
and navigation comparison. No extra component or scene setup is required.
Expand **Ant simulation settings** for the original serialized settings.
Only the actively selected ant is drawn, even with multiple objects selected.
Deselect the ant to hide its map. The selected editor refreshes reconstruction
at 10 Hz; other ants do no reconstruction work. Debug drawing is editor-only.

**Show Actual Landmark Positions** defaults on. Turn it off in the selected
ant's Inspector to hide actual markers, error lines, and actual landmark errors.
**Show Path Integration Vector** and **Show Landmark Home Vector** default on.
The common vector scale defaults to 1 (world units). These are temporary editor
preferences, reset when its Inspector is recreated; they do not modify prefabs.

Filled discs show remembered landmarks, with name, route confidence, and route
uncertainty. The white nest marker is the map origin; the white wire marker is
the current ant. Purple small wire discs show actual landmarks; purple dotted
lines connect remembered and actual locations and labels show XY positional error.
Unanchored nodes remain listed in the Inspector and have no drawn location.
Connections involving unanchored nodes are listed as unanchored, without invented
endpoints. Connections use their own confidence colors; remembered markers use
route confidence. Default thresholds: green >= 0.65, yellow >= 0.25, red below
0.25. Both thresholds are editable in the Inspector. The connection table shows
offset, confidence, uncertainty, independent observation count, and source.

### Reconstruction and route selection

LandmarkMapSnapshot is a reusable derived view of the existing graph, not another
persistent memory. Dijkstra search starts at the ant's Nest node at (0, 0).
Traversing an edge adds its remembered offset, negating it when traversed in
reverse. It never reads landmark transform coordinates. Among alternate routes,
it minimizes accumulated standard deviation (sum of edge uncertainties). This
conservative bound accounts for possible correlated errors instead of assuming
independent edge evidence and adding variances. Equal-cost routes retain the
first encountered estimate. It does not fuse routes or optimize graph geometry.
The Inspector's Via field identifies the predecessor on the selected route.

Route confidence is a heuristic: the minimum of the route's edge confidences and
1 / (1 + accumulated uncertainty squared). It is distinct from each edge's stored
confidence, and is not a probability. Existing tentative path-integration anchors
remain valid low-confidence routes, explicitly identified in the connection table.
No discovery, recognition, connection-update, or confidence-update logs remain;
exploration-loop diagnostics and unrelated warnings/logs are preserved.

### Landmark home estimate and navigation errors

For each latest acceptable observation of an enabled, nest-connected landmark:

    estimated ant position = remembered landmark position - observed vector
    landmark home vector = observed vector - remembered landmark position

All positions in this calculation are nest-relative XY, compatible with the
existing homeVector. Choose the single observation with the smallest sum of
route uncertainty and observation uncertainty. Do not average readings, resample
sensors, or use true ant/landmark coordinates. The current batch is held until
the next sensory sample, and expires after one configured sampling interval;
disabling an ant invalidates its sample immediately. Observations rejected by
the existing uncertainty ceiling cannot localize the ant. No acceptable current
reading means “Landmark home estimate unavailable”, with no cyan arrow or fallback.

Orange is the existing path-integration home vector; cyan is the landmark-derived
home vector. Both start at the actual ant solely for display and use identical
scaling. Angular error compares the vector to the true nest direction. Endpoint
error is the distance between the predicted and actual nest; it is independent
of display scale. Angular error is N/A if either direction is effectively zero;
zero-length valid estimates can still have a meaningful endpoint error.
Unavailable landmark estimates have no reported errors.

The actual nest for these diagnostics is AntMovement's existing nestPosition,
currently hardcoded to world (0, 0), rather than a new interpretation of the
NestScent transform. Keep the nest at that origin for consistent gameplay tests.
True positions are read only in editor diagnostic drawing/comparison. No error
measurement, map reconstruction, or inferred home vector feeds back into movement.

### Validation

**Tools > Ant Empire > Run Landmark Memory Checks** runs deterministic fixtures
through production observation APIs. It checks nest-tree anchoring, tree-rock
composition, reversed canonical offsets, a reliable two-edge route beating an
uncertain direct route, isolated nodes, home-vector sign, absent/stale readings,
transform-position isolation, and separate ant networks. Test objects are removed
in a finally block and are never saved as scene assets.

Validation performed: all runtime and editor scripts compiled against the installed
Unity 6000.6.4f1 references (existing API deprecation warnings only). The fixture
menu method passed in an isolated Unity batch project with built-in modules and
exited with code 0. This does not validate visual rendering or gameplay in the
main scene, which was already open in another editor.

For visual and gameplay acceptance, use Play Mode:

1. Near the nest, let an ant observe a tree; select it and compare filled and
   purple wire markers (A).
2. Let it observe tree and rock simultaneously; inspect the rock's Via field and
   connection offsets (B/C). The deterministic fixture supplies competing routes.
3. Recognized landmarks with observations above the acceptance ceiling remain
   unanchored; verify their Inspector entry has no fabricated position (D).
4. While a connected landmark is visible, compare orange/cyan arrows and errors;
   leave detection range and verify cyan disappears on the next sample (E).
5. Run six or more ants, switch selection, and deselect; only the active ant's
   map should appear (F).
6. Observe exploration, food collection, return, sugar deposit, and resumed
   foraging with diagnostics enabled and disabled (G).

### Limitations and Phase 3

The landmark result is sample-and-hold, not continuously propagated between
observations, so motion during an interval can add apparent endpoint error.
The graph may already contain the current reading, and tentative nest anchors
may originate in path integration: the two navigation estimates are not always
independent evidence. Conservative uncertainty does not solve that dependency.
Dense maps can have overlapping Scene labels; detailed connections stay in the
Inspector. Scalar uncertainty, small-angle propagation, long objects represented
by one feature, static remembered offsets, and unbounded accepted-viewpoint
metadata retain Phase 1's limitations. There is no full covariance, global map
optimization, or moving-landmark handling.

Phase 3 should establish provenance/correlation and freshness policies, reject
conflicting localization fixes, and validate uncertainty calibration before
adding bounded confidence-gated navigation corrections. Landmark steering is
intentionally absent from this phase.