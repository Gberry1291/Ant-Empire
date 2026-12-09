# Basement ant visibility correction

## Cause

World selection moves the orthographic camera between render depths. Surface is at Z=0; Basement 1 is at Z=2048. It does not hide renderers, disable actors/worlds or change the camera culling mask per level. Separate PhysicsScene2D contexts isolate simulation; depth separates the rendered views.

The saved ant beneath Basement 1 World had local Z=-2048, leaving its world Z at zero. Unity's normal hierarchy drag preserves world position, so moving a surface ant beneath an elevated world container does not automatically move its render plane. The ant could therefore belong to basement physics/sensing while still being clipped into the surface camera view. The saved scene calls the actor ant (1); the user's Basement Test Ant rename may be an unsaved Editor change. No names were changed by this fix.

The inspected ant is on Unity's Ant layer (3), with SpriteRenderer sorting layer Default and sorting order 100. The camera mask includes all layers. Soil renders at order -20. These settings were not the cause and were not changed. Ant initialization binds sources by the parent WorldLayer; it does not explicitly assign every ant to Surface. Rigidbody2D XY movement preserves transform Z, so it also did not correct the bad depth.

## Small fix

WorldLayerMember is an ExecuteAlways component that derives membership from the nearest parent WorldLayer. On enable and direct reparenting it changes only the actor root's world Z to the owning world's render depth. XY, renderer sorting/material, Unity GameObject layer, child sprite offsets, inventory and persistent memory are not changed. Unlayered objects retain their existing transforms. It does not run a per-frame hierarchy scan.

AntMovement requires this component. Its Awake adds a fallback for older serialized ants that predate the dependency. The saved basement ant has the component attached and its local Z corrected to zero, preserving its saved XY=(0.7,-0.95). Existing removed/moved surface actors were not recreated. No navigation, pheromone, excavation, avoidance or world-manager logic was changed.

## Editor use

For the saved SampleScene, restart Play Mode and select Basement 1. No SpriteRenderer sorting or camera-mask changes are needed.

New or duplicated ants inherit/receive WorldLayerMember. Reparent them under the desired world container; the component aligns render depth automatically. For an already existing unsaved ant that lacks the component, the runtime fallback adds it on the next Play/start; add WorldLayerMember manually if immediate Edit Mode synchronization is desired. Keep this component enabled. World assignment is the hierarchy parent, not a separate conflicting Surface/Basement field.

Moving an entire nested group rather than the ant root may not send OnTransformParentChanged to each descendant. A future transfer/spawn operation can call each member's public RefreshMembership after moving such a hierarchy. Child SpriteRenderers retain their local offsets; they need no manual layer-specific settings.

This fixes render membership, not complete gameplay transfer. Portals remain inactive. A later live transfer service must still handle cached world-local grid/nest references and PI/landmark coordinate policy explicitly; RefreshMembership intentionally does not reset or reinitialize ant navigation to invent that policy.

## Tests

Native Unity Play Mode checks cover preserved-world-position reparenting, reverse reparenting, camera-frustum inclusion/exclusion in both views, unchanged XY/sorting/Unity layers, private physics-scene ownership, retained memory and child sprite offsets, subsequent kinematic XY movement, unlayered legacy transforms, and the actual saved basement ant. The test uses camera geometry to verify visibility; it does not claim a complete URP sprite-lighting screenshot or a hardware click replay.

Run Tools/Validation/Run-BorderValidation.ps1 -WorldMembership. Logs are Temp/WorldMembershipValidation.log and Temp/MembershipFix-*.log. The isolated editor can emit its previously documented internal SearchDatabase indexing exception independently of the runtime checks.
