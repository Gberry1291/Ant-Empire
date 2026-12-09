# Persistent navigation bar

WorldLayerSelectorUI.cs now builds a full-width, 64-reference-unit top navigation bar using the existing runtime Canvas. It contains a small Ant Empire title and generated world-layer buttons. Surface is selected by default through the existing WorldLayerManager; active buttons are amber, inactive buttons are dark. Button clicks still call SelectLevel, and selection events update the colors.

The Canvas remains Screen Space Overlay with a Canvas Scaler set to Scale With Screen Size (1280 x 720 reference, 0.5 width/height match). The navbar stretches horizontally along the top edge. Horizontal Layout Groups arrange both its main content and generated layer buttons. A flexible spacer leaves room for the Additional Controls container on the right. Camera pan, zoom and world-depth changes do not affect its placement.

The existing GraphicRaycaster and Input System-compatible EventSystem handle UI clicks. The full navbar background is a raycast target, including empty spaces. There are no current world mouse-interaction scripts to modify. Future world handlers that poll raw input must check WorldLayerSelectorUI.BlocksWorldInput(screenPosition) and/or the EventSystem before acting; UI raycasts alone do not suppress independent raw-input polling.

No Editor setup is needed in SampleScene: the existing World Layer Manager creates the bar at startup. Keep Show Layer Selector enabled. To add a level button, register another WorldLayer in the manager's Layers list. Future controls can be added under World Layer Selector / Navigation Bar / Additional Controls after creation. No cross-scene DontDestroyOnLoad singleton was added; the bar persists across views in the existing world session.

Only the UI builder changed at runtime. Ant behavior, navigation, pheromones, physics, portals and underground simulation were not modified. The existing world validation suite gained checks for top-edge/full-width geometry, overlay mode, title, pointer shield bounds and camera-independent placement. All seven world/navbar groups passed; compilation passed and the rendered result was inspected. The previously observed internal Unity Editor search-index exception remains unrelated to the runtime checks.

Run Tools/Validation/Run-BorderValidation.ps1 -RenderWorldLayers to reproduce the UI/world checks and save Temp/WorldLayers-Basement.png. Physical hardware clicks in the normal Editor remain a useful final manual check; automated tests exercise the actual button pointer-click callbacks.
