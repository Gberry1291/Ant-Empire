# Layered 2D world foundation

## Ready-to-use scene

Open Assets/Scenes/SampleScene.unity and enter Play Mode. Surface is selected initially. The full-width top navbar shows Ant Empire and Surface / Basement 1 buttons; the selected button is amber. Basement 1 has a dark soil background and an amber entrance marker. Return to Surface to restore its camera pan/zoom and original environment.

The existing six ants, food, nest, obstacles, surface pheromone grid, object coordinates, physics layers and tuning values were preserved. They are grouped under Surface World. Main Camera and Global Light 2D remain global scene roots. The new Basement 1 World has its own empty pheromone grid and inactive entrance placeholder. No basement ants, tunnels, terrain, chambers, nurseries, storage or excavation were added.

No additional Editor configuration is required for SampleScene. UI is generated at runtime from World Layer Manager's registered layer list. It uses the already installed uGUI and Input System packages; the project's Input System-only setting is unchanged. A compatible EventSystem is created if none exists. Existing compatible EventSystems are reused.

## Architecture and isolation

Both environments are authored as containers in one scene. Unity attaches independent PhysicsScene2D contexts to scenes, rather than arbitrary Transform containers. Therefore an underground container moves once at startup into a runtime additive scene created with LocalPhysicsMode.Physics2D. This is an implementation detail of its simulation context; no separate underground scene asset or duplicate ant is required.

Surface keeps the existing default physics simulation. Each private underground physics scene is stepped by WorldLayerSimulation after movement controllers in FixedUpdate, regardless of camera selection. It is also disposed when its author scene unloads. No view switch changes Time.timeScale, enables/disables world objects, unloads a world, resets a grid, or alters an ant's task. All levels share the existing Unity fixed timestep and global Physics2D settings; contacts and queries are isolated in their separate physics scenes.

WorldContext routes obstacle sweeps, peer queries, sidestep checks, visibility and active-sniff raycasts through the observer's physics scene. Startup grid/nest discovery is scoped to the actor's world container. Food and landmark registries remain reusable but candidate reads filter by the observer's scene and container. Ants bind their own grid; a view switch never changes this binding. Unlayered test/scenes retain the prior single-scene behavior. Selected player view is deliberately not used to choose an ant's simulation context.

All layers may use the same XY coordinates and the existing Ant/Obstacle Unity layers. Their Z positions separate rendering only; Z is not relied upon for physics isolation. SampleScene uses Z=0 for Surface and Z=2048 for Basement 1. Moving the existing orthographic camera to the selected depth excludes the others through its normal clipping range. No SpriteRenderer, Collider2D, Rigidbody2D or MonoBehaviour is disabled to hide a world. Debug lines/radii retain the actor's world depth too.

Background is configurable per WorldLayer. Camera view center and orthographic size are retained per level. Global 2D lighting remains shared; specialized per-world lighting/render pipelines are future work. The baseline scene uses a single main camera facing the usual +Z direction.

## Scripts

| Script | Responsibility |
|---|---|
| WorldLayer.cs | Unique level ID, display name, configurable background, world container and private physics-scene lifetime |
| WorldLayerSimulation.cs | Fixed-step simulation for private physics contexts after controller movement |
| WorldContext.cs | Observer-based query/source context and scoped component lookup |
| WorldLayerManager.cs | Registered level validation, default selection, view position/zoom and selection events |
| WorldLayerSelectorUI.cs | Generated uGUI buttons, selected-state styling and Input System-compatible events |
| WorldPortalEndpoint.cs | Reciprocal connection metadata and an optional rendered entrance placeholder; no transfer behavior |
| Assets/Editor/WorldLayerSetup.cs | Optional setup menu for another scene |

AntMovement.cs, AntMovement.Sensing.cs and ShortRangeVision.cs were changed only to scope existing queries/bindings to their owning world. AntMovement.cs and AntMovement.Traffic.cs debug drawings also use the proper display depth. Navigation decisions, movement states, scent attenuation, food handling, traffic rules, path integration and pheromone decay/deposition formulas are unchanged by this foundation.

SampleScene contains the registered containers, manager, basement grid and reciprocal portal references. Existing script assets, packages, project input settings and surface renderer materials were not replaced.

## Adding a level

For another existing scene, use Ant Empire > World Layers > Configure Surface and Basement. The menu leaves a scene with existing world containers alone. It groups gameplay objects under a surface container and creates the initial basement/selector setup. Save the scene afterward.

To add Basement 2 or another environment:

1. Create a scene-root container and add WorldLayer. Give it a unique ID (for example -2), display name and background. Enable Independent Physics for additional environments.
2. Put it at a distinct Z depth. With the sample camera, Z=4096 is suitable for Basement 2. Every pair of registered depths must be separated by more than the camera's far clip distance; the manager validates this at startup.
3. Parent that world's objects beneath its container, using local Z=0. Give it an independent PheromoneGrid if it will host ants/trails. Do not assign a surface grid or nest to another world.
4. Add the WorldLayer reference to the manager's Layers array. Its button is generated automatically; no two-layer conditional needs changing.
5. Spawn future objects under the appropriate container before their Start methods run. For example, instantiate a prefab with the world's Transform as parent, then set its local XY and Z=0. New query code should use WorldContext with the observing component, or explicitly use the selected WorldLayer.Physics for player interaction tools. Do not use global Physics2D queries for multi-world sensing.

World roots should not be nested inside one another. The manager validates unique IDs, different physics contexts and adequate rendering-depth spacing. The scene reload option remains enabled in the current project. Disabling scene reload has not been tested for the runtime container migration; ordinary play/stop and scene-owned context cleanup are supported.

## Portals and persistent information

The surface nest and basement entrance have WorldPortalEndpoint components with the same descriptive portal ID and reciprocal references. TryGetDestination reports the connected world and local entrance position. AutomaticTransferEnabled is always false. There are no trigger handlers, teleport calls or task-state changes in the portal component. Existing surface nest arrival, sugar delivery and departure therefore remain unchanged.

Actual ant transfer is intentionally deferred. A later system can move the existing GameObject/body between contexts instead of destroying/recreating it, retaining AntLandmarkMemory, inventory and other persistent data. It must explicitly rebind world-local grid/nest references and define how PI and landmark coordinate frames behave across a portal. Connection data alone does not pretend that this future rebasing policy is already implemented. No underground food storage or NestStorage gameplay component is installed by this foundation.

## Validation and results

All 92 native Unity Play Mode test groups passed: six world-foundation groups and 86 existing navigation/sensing/traffic/trail regressions. World tests exercise:

- Objects at identical XY in different worlds: separate obstacle/peer queries, food tracking, active smell, visibility, landmark detection, nest binding and pheromone values.
- Default surface selection, actual uGUI pointer-click events, Input System UI module compatibility, selected background/camera frustum, restoration of pan/zoom, and an additional third registered level.
- Reciprocal portal destination lookup without transfer, actor recreation or persistent-memory replacement.
- Both default and private physics advancing while Basement 1 is displayed; hidden surface ants continue movement and food-trail deposition, and trails continue evaporating. View switching preserves actor/grid references and current positions.
- Unloading an author scene cleans up its owned underground physics context.
- Loading the configured SampleScene: all six original ants remain, the surface grid retains its original position, Basement 1 is independent, and surface ants continue moving while it is displayed.

An additional timing assertion checks the live default/private physics probes advance at the same rate. The basement and generated selector were rendered to an offscreen Direct3D texture and visually inspected. Preview: Temp/WorldLayers-Basement.png. That capture includes the uGUI selector and entrance marker; the runtime text annotation is an IMGUI overlay and is not captured by the offscreen camera.

Compilation passed with zero errors and two existing obsolete landmark-lookup warnings. The isolated editor emits a UnityEditor.Search.SearchDatabase indexing exception during delayed editor initialization; its stack is internal to the editor, the runtime tests continue, and all test processes exit successfully. Its minimal scene test also logs missing URP-specific editor components because the complete rendering pipeline/assets are not copied into the simulation test project. The main project retains those assets and references. The original surface's full URP rendering and physical hardware clicks should still be visually checked in the normal Editor; automated UI coverage dispatches pointer-click handlers with the new Input System module installed.

Commands:

    powershell -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -WorldLayers
    powershell -ExecutionPolicy Bypass -File Tools/Validation/Run-BorderValidation.ps1 -RenderWorldLayers

The runner uses the project's cached uGUI/Input System packages when available, copies the current input configuration, and runs in Temp/BorderValidation rather than the user's open project. Older regression flags remain available. Run suites sequentially because the isolated project is shared. Logs are Temp/LayerFix-*.log and Temp/WorldLayerValidation.log.

## Remaining limits

This is a view/isolation/connection foundation, not underground gameplay. There is no automatic or manual ant-transfer operation, excavation, chamber placement, brood simulation, portal interaction UI, streaming or save/load migration. Arbitrary camera rotations, very crowded layer-selector layouts, specialized layer lighting, scene reload disabled, player-platform builds and colony-scale multi-layer performance were not tested. Private layers share the existing fixed clock; independent per-layer clocks are not implemented. New code must honor ownership when adding queries or spawners.

Recommended manual checks: start SampleScene, confirm the amber Surface button, switch to Basement 1 and inspect the soil background/entrance, wait while viewing it, then return to Surface and verify the same ants and accumulated trails continue. Repeat switches during collection, nest arrival and a stick detour. Add a third empty layer to the manager and verify its generated button. Keep portals inactive until the later transfer phase.
