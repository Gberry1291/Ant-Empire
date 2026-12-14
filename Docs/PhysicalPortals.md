# Physical portals and cross-world foraging

## Run the sample

1. Open the project in Unity 6000.6.4f1 and open `Assets/Scenes/SampleScene.unity`. Keep scene reload enabled. No setup menu is needed for this scene.
2. Expand Basement 1 World. Leave **Dig Mode** off on each worker's Ant Excavation component. This selects the existing default Explore behavior. The four workers start in the open chamber. One worker was shifted from x = 1 to 1.04 to give the neighboring worker room.
3. Under Surface World, inspect Food at local (2, 0, 0). Its existing trigger, Food Scent and Food Source provide sugar. The sample enables **Infinite Supply**, **Is Collectible** and **Can Be Divided**. The portion is 1 and collection takes 1 second. Other sources remain finite by default.
4. Press Play. Use the Surface and Basement 1 buttons to watch both ends. Select a worker and lock the Inspector to follow that same object across scene changes. Look for Explore, collection, loaded descent, Deposit Food, an empty load and another ascent. Deliveries count completed loads per worker. Existing Nest Storage should remain unchanged.
5. Select Nest or Basement Nest Entrance for outbound and inbound totals, reservations, active departures and failed destination searches. Enable **Show Portal Gizmos** and Scene view Gizmos to see the hole, a reference interaction perimeter for a standard worker and cyan arrival claims. Select **Ant simulation settings** on a worker to adjust Deposit Distance or enable Log Portal Stalls. A wait of five seconds triggers one warning per episode when enabled.

For a single worker disable the other three GameObjects before Play. For eight, duplicate workers under Basement 1 World and space their centers on a radius of 1.18 around local (0,0). Keep at least .32 between centers and avoid the queen at (.8,.81). For example, use angles 0, 90, 125, 160, 195, 230, 265 and 310 degrees. Verify clearance against the queen's actual radius before Play.

For manual digging, start a separate run with Dig Mode checked before Play on a basement worker. Leave the queen and her demand settings unchanged. Observe soil reservations, one load of dirt per finished cell, the underground blink and the return to work. To test a blocked arrival, add a temporary non-trigger Circle Collider 2D of radius 1.5 to a child at the center of the receiving endpoint on layer 6. Use an empty receiving world. Disable the blocker to resume trips. Toggle an endpoint off during a trip and check the source worker reappears with its load.

## Scene contract and defaults

Use one reciprocal World Portal Endpoint pair. Surface World is level 0 in the default scene. Basement 1 World is level -1 with independent 2D physics. Keep layer roots unparented with unit scale, the basement at z = 2048 and each endpoint at its layer's local origin. Both endpoint components reference each other and use ID `nest-entrance`. Assign Basement Terrain's Entrance to the basement endpoint transform. Retain the 24 by 24 cell chamber at .125 units per cell and a separate Pheromone Grid covering each world. No protected cells are excavated or widened by travel.

Use the sample workers as templates. They have a kinematic Rigidbody2D, layer 3, a trigger circle, Ant Movement, Ant Excavation and World Layer Member. Keep them outside solids at spawn. Unity physics layer 6 is used for solid terrain, the hole and temporary arrival colliders.

| Inspector setting | Default | Meaning |
| --- | --- | --- |
| Radius | .70 | World-space radius of the solid interior, configured before Play |
| Interaction Width | .13 | Extra reach beyond the body radius and obstacle clearance |
| Transit Seconds | .30 | Time hidden on the source side |
| Show Portal Gizmos | Off | Perimeter and active destinations |
| Deposit Distance | .32 | Extra radial distance beyond the outer interaction boundary |
| Log Portal Stalls | Off | Targeted worker warnings |
| Infinite Supply | Off | Enabled on the sample sugar cube |

The standard .15 navigation radius and .025 obstacle margin give an outer interaction distance of 1.005, a nominal arrival radius of .94 and a deposit threshold of 1.325. A larger worker or a larger deposit distance needs enough open space. A worker retains its load if it cannot clear the rim.

## Implementation

* **Travel intent** lives in `AntMovement.Portals.cs`. CurrentWorld follows WorldLayerMember. DestinationLevel, NeedsWorldChange, BehaviorMode, ImmediateObjective and the active passage describe separate concerns. The worker handles direct travel between 0 and -1. There is no route planner. Empty workers ascend, keep the existing visual, scent, trail, zigzag and harvesting behavior on the surface and use existing homing outside the local approach. A loaded arrival in Basement 1 enables the temporary deposit action. Successful clearance removes the load and increments Deliveries. No storage, feeding or job scheduler is involved.
* **Physical connection** lives in `WorldPortalEndpoint.cs` and `WorldPortalEndpoint.Transit.cs`. The endpoints create solid circles and display a ring. The worker approaches the nearest arc or probes nearby bends around obstructions. Only an explicit request at the rim can start travel. The receiver checks grid bounds, solid colliders, other workers' actual navigation envelopes and solid reservations. It samples alternating angles around the ring. A temporary collider protects the selected space from regular movement and simultaneous requests. Multiple nonconflicting trips can run at once. Blocked workers can withdraw, change their approach and retry through local traffic.
* **Commit** keeps the source footprint stationary and hides its renderers. Normal actions pause. The endpoint rechecks the destination and either cancels safely at the source or detaches the same worker, moves its root with SceneManager.MoveGameObjectToScene, reparents, refreshes membership, sets body position and outward heading, synchronizes physics and releases the claim. A guard distinguishes Unity's synchronous disable during migration from actual cancellation. Disabling or destroying a participant releases claims. Camera changes have no role in this process.
* **Navigation** in `AntMovement.cs`, `AntMovement.Excavation.cs` and `AntMovement.Traffic.cs` uses the existing sweeps, peer separation, following, passing, retreat and border movement. Radial approaches use the projected contact distance to avoid mutual following between side-by-side ants. The arrival rebinds local grid, scent and nest references and rebases path integration at the local entrance. Surface landmark and food memory remain on the worker, suspended underground. Short-lived border, visual, sniff, trail, waypoint and traffic state is cleared. Existing local queries use the worker's actual physics scene.
* **Dirt** stays in `AntExcavation.Cycle.cs` and `AntExcavation.Route.cs`. Physical endpoints supply reachable perimeter targets and a short interaction ray. Tight local bends use footprint-checked waypoints. The existing blink, soil ownership, chamber logic, personal routes and pheromone guidance remain separate from travel. Legacy scenes with a plain entrance transform retain their arrival tolerance.
* **Other files** include the two new Unity script metadata files, `FoodSource.cs`, `Assets/Editor/AntMovementEditor.cs`, `Assets/Editor/WorldLayerSetup.cs`, the sample scene, `Docs/LayeredWorld.md`, `Docs/WorldMembership.md` and this report. Validation changes are in `Tools/Validation/PortalValidation.cs`, `WorldLayerValidation.cs`, `AutonomousExcavationValidation.cs` and `Run-BorderValidation.ps1`. Fixtures previously placed inside the hole now use the rim. The digging test isolates the worker from other foragers and checks trail use across the full sequence because the initial short trips can use personal waypoints alone.

## Validation

Run from the project root in PowerShell. The runner builds an isolated Unity project under Temp. Run one suite at a time per validation workspace.

```powershell
powershell.exe -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -Portals
powershell.exe -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -WorldLayers
powershell.exe -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -AutonomousExcavation
powershell.exe -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -QueenAnt
```

The headless Play Mode portal fixture used independent physics, soil, two grids and one renewable cube. Each row covers 60 simulated seconds. Wait is total measured local approach time before accepted requests divided by completed crossings, excluding transit. This is an estimate because an accepted trip can still be in flight at the cutoff.

| Workers | Ascents | Descents | Deliveries | Mean wait (s) | Blocked arrivals | Waits ≥5 s |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 23 | 23 | 23 | .222 | 0 | 0 |
| 2 | 41 | 39 | 39 | .329 | 0 | 0 |
| 4 | 63 | 61 | 61 | .425 | 0 | 2 |
| 8 | 90 | 82 | 82 | .470 | 0 | 0 |

In this run the eight-worker group delivered 6–15 loads per worker. No sampled overlap, conflicting reservation, load-accounting error or 15-second colony delivery gap occurred. Sampling is per editor update and cannot prove every intermediate physics step. Separate checks passed for the solid interior, a resident's sweep against a reservation, a blocked receiver, a new obstruction during transit, resumption, disabled workers and endpoints, destroyed workers, simultaneous opposite trips, absence of stale body registration, grid ownership and delayed deposit. The saved scene produced 48 deliveries across four workers in 45 simulated seconds in a separate run.

## Regression results and limits

* The directional excavation suite passed 22 hauling and return journeys, including trials with pheromone influence disabled. Blink cancellation, renderer restoration, manual mode switching, manual digging, soil clearance, demand-independent digging and recovery checks passed.
* World layers, world membership, excavation return navigation, homing border exits and food scent recovery passed. The advanced traffic suite passed all 16 groups in the Regression workspace. A separate run failed the multi-worker retreat chain. The final queen rerun passed the one-, two- and four-worker scenarios across both seeds. One earlier repeat reached full satisfaction with 25 of 26 dirt deliveries complete at the 110-second cutoff. The chamber test uses a plain delivery transform.
* The old BorderValidation and AntAvoidanceValidation suites also failed against an isolated checkout of the original revision. BorderValidation skips startup and omitted the grid. With the null check in place it still expects a strong scent to cause a border exit, which conflicts with the current scent recovery gate. AntAvoidanceValidation fails its high-speed stationary oversized-peer passage assertion. The newer targeted tests cover additional cases but those two suites remain red.
* Results vary with local crowding. One eight-worker run exceeded 15 simulated seconds without a delivery. Two consecutive reruns produced the table above. A temporary stall or an obstructed arrival preserves the load. There is no guarantee of progress through a permanently blocked passage. Clearance scans use the resident workers in a layer, which has a cost at larger colony sizes.
* Unity's isolated editor emitted a SearchDatabase indexing exception during startup, including in passing runs. Checks above used Play Mode with no graphics. Manual review of rendering, buttons, Gizmos and Inspector presentation, player builds, long-duration stress, unusual scales and larger populations remains outstanding.
