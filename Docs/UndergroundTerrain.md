# Phase 7.1: destructible underground terrain

## Use in SampleScene

Open Assets/Scenes/SampleScene.unity and press Play. Surface remains the starting view. Select Basement 1 in the existing navbar. Brown Tilemap soil fills the underground view around the existing entrance; the initial open chamber is 3 by 3 world units. In the Editor or a Development Build, left-click a solid cell to excavate it. Each click removes one cell. Holding/dragging is not a brush tool in this phase.

Clicking Surface, the navbar, another raycastable Canvas UI element, an open/protected cell, or outside the terrain does not excavate. Switching views retains the same logical grid, Tilemap and collision context. No ant transfers or autonomous digging are enabled. The screenshot at Temp/UndergroundTerrain.png shows the entrance chamber plus a short tunnel excavated by the validation fixture; the saved scene starts with only the chamber open.

SampleScene is configured already; no manual setup is required. During Play Mode, the runtime hierarchy under Basement Terrain contains Soil Grid and Soil Tilemap. No cell GameObjects or cell Rigidbody2Ds are created.

## Scripts and components

| File | Responsibility |
|---|---|
| SoilTerrainData.cs | Pure C# authoritative cell states, protection, bounded excavation, neighbor/frontier queries, and change notifications |
| UndergroundTerrain.cs | One Unity Grid, Tilemap, TilemapRenderer, TilemapCollider2D, CompositeCollider2D and static Rigidbody2D; projects logical changes into visuals/physics |
| ManualExcavationTool.cs | Temporary development click input, selected-world checks, UI shielding and pointer-to-grid conversion |
| Assets/Editor/UndergroundTerrainSetup.cs | Optional menu for adding terrain to another selected underground world |
| Tools/Validation/UndergroundTerrainValidation.cs | Logical, Tilemap/physics, UI and saved-scene runtime tests |

The saved scene adds only a Basement Terrain controller/tool object under Basement 1 World. The existing entrance transform is assigned as the chamber location. Grid/Tilemap/native collider objects and default soil art are created at startup. Terrain builds in Start, after WorldLayer finishes moving the underground hierarchy into its independent physics scene during Awake.

Existing ant scripts, world-layer logic, navbar behavior, surface obstacle navigation, food handling, pheromone values and physics settings were not modified for this phase. The validation runner adds the built-in Tilemap module to its isolated test project.

## Inspector defaults

Select Basement 1 World / Basement Terrain in Edit Mode. Configure these before starting Play; view changes do not regenerate terrain or apply a new initial chamber.

| Setting | Default | Meaning |
|---|---:|---|
| Width / Height | 384 / 384 cells | 147,456 logical cells; 48 by 48 world units |
| Cell Size | 0.125 world units | Independent of the existing pheromone-grid cell size |
| Grid Origin | (-24, -24) | Minimum corner relative to the terrain object |
| Entrance | Existing basement entrance Transform | Seeds the open chamber at this location |
| Initial Chamber Size | (24, 24) cells | 576 initially open/protected cells; remaining 146,880 are solid |
| Soil Tile | None | Optional TileBase art; otherwise a free procedural soil tile is generated |
| Soil Color | (0.36, 0.23, 0.13) | Color for the default generated earth texture |
| Solid Obstacle Layer | 6 | Existing obstacle layer, within this basement's private physics scene |
| Enable Manual Excavation | true | Toggle on the separate ManualExcavationTool; component can also be disabled/removed |
| Layer Manager / View Camera | Assigned in SampleScene | The existing global view controller and main camera; startup fallback lookup is available |

The current ants have a 0.15-world-unit swept physical radius and move at 2 units/second. Their CircleCollider2D radius is 0.5 scaled by 0.2, so the swept radius is the conservative footprint. A single 0.125-unit-wide passage is narrower than the 0.30-unit swept diameter and remains blocked. Four cells (0.5 units) provide single-ant clearance; wider passages are needed for passing traffic. At speed 2, an ant traverses sixteen soil cells per second. Ant size, speed and collision radii are unchanged.

The generated sprite uses pixels-per-unit derived from Cell Size, so its visual dimensions match its collision cell. If assigning custom art, use matching sprite dimensions/PPU. Solid cells force grid collision even when a supplied art Tile has no collider; the source asset is not changed. Advanced animated/rule-tile behaviors have not been tested.

For another configured underground layer, select its WorldLayer container and use Ant Empire > Terrain > Add Soil To Selected Underground World, then save the scene. The menu selects an existing terrain instead of duplicating it. Independent Physics must be enabled on the underground WorldLayer. Keep terrain container scale at one; place all terrain beneath its owning world. The data/view components support further underground layers without hardcoding Basement 1.

## Data and API

SoilTerrainData owns a compact private array of SoilCellData values. State is Solid or Open; IsProtected is independent metadata. Cell data does not reference Tilemap, Sprite, GameObject, Rigidbody2D or a camera. Future hardness, excavation progress and soil quantity can extend this value data and its methods rather than adding per-cell objects. No such gameplay systems are implemented yet.

Logical API:

- Contains(x,y) and TryGetCell(x,y,out cell): bounds and a value copy of cell metadata.
- IsSolid / IsExcavated / IsProtected: state checks. Outside-grid coordinates are neither solid nor open; callers should use Contains when interpreting world boundaries.
- TryExcavate(x,y): changes an unprotected solid cell to open and emits one CellChanged event. Invalid/protected/already-open requests return false without geometry updates.
- CreateEntranceChamber: initial seeding of protected open cells. This is used before attaching the rendering listener; it is not a batch gameplay excavation API.
- GetNeighbors(x,y,reusableBuffer): up to four bounded orthogonal neighbors, in left/right/down/up order. Supply a buffer of at least four entries.
- BordersOpenSpace(x,y): whether a solid cell touches traversable open space through an orthogonal neighbor. Manual testing does not require adjacency; autonomous digging can use this query later.

UndergroundTerrain exposes Data, Tilemap, Layer, CellSize, CollisionRevision, WorldToCell(worldXY), CellToWorldCenter(cell), IsSolid, IsExcavated, TryExcavate and BordersOpenSpace. World-to-cell conversion uses the owning Tilemap's transform and cell size, including its underground rendering depth. The grid indexes are independent from pheromone-cell indexes. Use these APIs rather than painting/removing Tilemap tiles directly during gameplay.

Data remains authoritative if the view is changed or recreated in a later adapter. In this phase persistence means the live scene/session: stopping Play, unloading the author scene or reinitializing a game creates a fresh grid. Disk saving/loading is deliberately not implemented.

## Collision and performance

Solid tiles use grid-shaped collision. One TilemapCollider2D merges into one CompositeCollider2D on a static Rigidbody2D. The composite uses filled polygons, so remaining soil has actual solid area while open cells/chambers have no collision.

Initialization uploads the tile block once. Each successful excavation calls SetTile for that cell only, processes pending TilemapCollider2D changes, and regenerates Unity's merged geometry synchronously. The Tilemap collider's incremental-change threshold is 64. Unity must regenerate composite contours when topology changes; this is not a full logical-grid or visual-tile rebuild. Repeated, protected, outside and UI-rejected clicks do not update geometry.

There are no per-cell Update methods, objects, colliders or bodies. The renderer uses chunk mode. The logical constructor caps allocation at one million cells. The original Phase 7.1 9,216-cell terrain and a smaller fixture were tested at that phase; very large fragmented terrains, bulk multi-cell excavation and colony-scale performance were not benchmarked. Chunked colliders or batched edits may become useful later as excavation complexity grows.

All generated terrain objects inherit Basement 1's runtime scene before their physics components are created. Obstacles use the existing layer-6 mask inside that private PhysicsScene2D. Native tests at identical surface/basement XY confirm surface casts do not see soil. Switching the player's camera does not change terrain ownership or simulation.

## Manual-tool lifecycle and safety

The tool is available only when Application.isEditor or Debug.isDebugBuild is true. Ordinary release builds return before polling or editing. Disable Enable Manual Excavation, disable the component, or remove it to retire the development tool while retaining all terrain APIs.

The tool uses the existing Input System, with a legacy-input fallback for compatible projects. It projects clicks onto the selected terrain's depth plane, rejects points outside the camera/grid, checks the existing navbar bounds, then performs an EventSystem raycast against all Canvas GraphicRaycasters. Pointer data and result buffers are reused. It edits only when the selected world is exactly its own underground WorldLayer. No surface click handlers or ant behaviors were changed.

## Actual validation

Seven terrain groups and 93 existing regression groups passed in native Unity 6000.6.4f1 Play Mode (100 groups total). Compilation passed with zero errors and two existing obsolete landmark-lookup warnings.

Terrain checks cover:

1. Pure logical initialization, protected entrance, bounds, idempotent edits, neighbor buffers and open-space frontiers.
2. A 400-cell fixture with 36 open chamber cells; visual/data agreement, coordinate round trips, filled solid collision and only one static body plus Tilemap/composite colliders.
3. Immediate single-cell tile/collision removal, retained neighbor collision and no geometry revision for invalid edits.
4. Existing kinematic AntMovement footprint traversing an excavated 0.5-unit corridor and stopping against remaining soil; surface casts at the same XY remain clear.
5. Real manual-tool methods for valid soil clicks, protected/outside/surface/disabled rejection, navbar shielding, another Canvas overlay's raycast blocking, and state retention across layer switches.
6. Custom non-colliding art still produces solid-cell grid collision without changing the tile asset.
7. The actual configured SampleScene loads with soil/chamber, starts on Surface, and surface ants continue moving while Basement 1 is shown.

Tests allow a real UI layout frame before checking a newly created overlay. An initial saved-scene startup test caught early terrain creation during the parent scene migration; deferring construction to Start resolved it. Existing world/navbar, vision, traffic, stick-detour, self-trail, nest, scent, trail-deposition and evaporation tests passed afterward. Ants used for physics probes exist only in test fixtures, not in the shipped basement.

The basement was rendered with Direct3D to an offscreen texture and visually inspected. The isolated editor still emits the previously documented internal UnityEditor.Search.SearchDatabase indexing exception; it does not originate in the game scripts and test processes exit successfully. Minimal scene validation also lacks the full surface URP asset setup; the user's main rendering assets remain untouched. No ordinary release-player build, physical hardware mouse click session, autonomous excavation, large-world benchmark or full visual replay of surface gameplay was performed.

Commands:

    powershell -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -UndergroundTerrain
    powershell -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -RenderUndergroundTerrain

Logs: Temp/UndergroundTerrainValidation.log and Temp/TerrainRegression-*.log. Preview: Temp/UndergroundTerrain.png. Run isolated suites sequentially.

## Autonomous excavation

Phase 7.2 adds shared cell work and an optional Inspector-controlled Dig Mode (default off), replacing the earlier random decisions. See [AutonomousExcavation.md](AutonomousExcavation.md) for setup, defaults and validation. The earlier validation section above records Phase 7.1 testing; autonomous excavation was added afterward.

## Current soil resolution

The current saved Basement 1 terrain and component defaults use 384 by 384 cells at 0.125 world units. The origin stays (-24, -24), covering [-24, 24) on both axes. Increasing the chamber to 24 by 24 cells retains its original [-1.5, 1.5) physical bounds and entrance anchor. No ant transforms, colliders, portal positions or world-layer settings were changed.

Grid cell size and generated sprite PPU both derive from the single Cell Size setting; no transform or tile scale multiplier was added. Tilemap world/cell conversion, manual ray projection, four-neighbor adjacency and composite geometry already use that grid and need no separate coordinate scaling. Existing serialized terrain settings were updated as well as code defaults. Restart Play Mode to generate the finer grid; changing resolution during an active simulation does not resample existing terrain.

Dig Mode retains a two-world-unit local search extent, calculated in cells (sixteen at the current resolution). Exposed-face eligibility no longer requires an entire ant to fit inside one cell. Instead, its existing footprint-overlap and swept-clearance checks determine whether it can stand in open space and work on a smaller face. It still cannot overlap soil or squeeze down a one-cell-wide passage. The local selector can excavate neighboring cells to make room; it does not automatically clear a footprint or introduce expansion planning. Work requirements/rates, progress feedback, tile removal, shared contributions and cancellation are unchanged. Each completed cell removes one-quarter of the area at the preceding 0.25-unit resolution (one-sixteenth of the original 0.5-unit cell area).

The preceding 0.25-unit resolution update passed 20 native Unity 6000.6.4f1 Play Mode groups: six excavation/resolution, seven terrain/manual-tool/world-isolation, and seven existing ant-collision groups. Checks include the saved fine grid, 144-cell chamber, single-cell click alignment with neighboring soil retained, coordinate round trips, generated sprite dimensions, continued Dig Mode, and narrow versus widened passage collision. Compilation passed with two pre-existing obsolete landmark API warnings. The isolated editor still emits its previously documented internal SearchDatabase indexing exception; validation processes exit successfully. No manual gameplay session, standalone build, visual animation review or large-colony performance benchmark was performed. Logs: Temp/AutonomousExcavationValidation.log, Temp/UndergroundTerrainValidation.log and Temp/AntAvoidanceValidation.log.

The current 0.125-unit revision passed 13 native Unity Play Mode groups (six excavation/resolution and seven terrain/manual-tool/isolation). The saved 384-square grid contains 576 entrance cells, with unchanged world/chamber bounds and ant footprint. Dig Mode, manual single-cell editing, collider regeneration, UI protection and hidden-world simulation passed. Compilation passed with the same two existing landmark API warnings. No manual gameplay session, visual animation review or colony-scale benchmark was performed.

Excavation transport now supports a separate underground directional route channel and a renderer-only entrance blink. See [AutonomousExcavation.md](AutonomousExcavation.md#underground-excavation-route-pheromone-and-entrance-blink) for settings, memory/recovery behavior and validation. Soil grid, collider dimensions and manual digging are unchanged.

Return navigation now follows compressed personal waypoints independently of pheromone, keeps border following on the same immediate objective, and detects movement without meaningful route progress. See the return-route reliability section in [AutonomousExcavation.md](AutonomousExcavation.md). Entrance blink and physical/grid parameters are unchanged.
