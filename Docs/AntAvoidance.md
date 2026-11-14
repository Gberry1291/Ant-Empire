> Later behavior: [Phases 5.2, 5.3 and 6](AdvancedSensingAndTraffic.md) supersede the original trail priorities, inbound eligibility, and reactive avoidance described below. This document records the earlier phase.

# Local ant avoidance

AntMovement keeps its kinematic Rigidbody2D controller. Normal movement and ExecuteBorderStep now share CommitAntAwareMovement. Permanent-obstacle sensing continues excluding ants, so another ant cannot supply a BeginBorder hit.

A reused 64-collider OverlapCircle buffer gathers nearby ant colliders, including trigger colliders and disabled/stationary AntMovement components. Duplicate colliders from the same ant are merged into reused owner/position/radius buffers. Logical Rigidbody2D positions account for earlier movements within the physics tick. Circle sizes include world scale and offsets; the effective personal-space radius is at least each ant's physicalRadius. Other collider shapes use conservative enclosing bounds.

Steering combines the current executed heading, distance-weighted separation and a consistent keep-right preference. The response grows as separation shrinks. If smooth steering is too late, a fixed local fan tries safe sidesteps or retreat. A continuous segment-versus-peer-radius check clips travel before contact, including high-speed steps. Existing overlaps may move outward/tangentially but may not deepen; coincident pairs use opposite deterministic separation directions. No random samples, new state, target selection or position-history collection is added.

Every final commit rechecks peer safety, solid collision clearance and grid/radius bounds. Peer-induced sidesteps also receive an endpoint closest-point check against solids to reject numerical grazing penetration. If nothing is safe, the ant yields for that tick. Another ant never enters the permanent obstacle system. Waiting on peers does not advance the border-stall failure timer. A temporary ant adjustment does not replace the stored border heading, home vector, general scent/exploration goal or remembered destination. All navigation integration and pheromone deposition still use actual displacement.

## Unity setup

- Enable **Project Settings > Physics 2D > Queries Hit Triggers** so local queries include the existing trigger footprints.
- Keep each ant on the **Ant** layer, including collider children. Each ant needs its existing enabled CircleCollider2D and simulated kinematic Rigidbody2D. Trigger circles are supported; there is no need to switch to dynamic bodies or add a second collider.
- Keep **Ant Layer** configured to Ant (the sample scene already uses mask 8). The named Ant layer is included automatically even when that mask is empty. Add custom ant collider layers to this mask if used.
- Keep Ant excluded from **Obstacle Layer Mask**. Food/nest triggers stay on their existing layers.
- Use the actual physical body circle for ant contacts. Oversized sensor circles on ant objects also enlarge conservative separation; put separate nonphysical sensors on a layer outside the ant query mask.
- Keep collider scale/offset consistent with the visible body. The effective personal footprint is the larger of physicalRadius and the scaled body collider radius; it may be larger than the food-contact trigger alone.

## Tuning

The existing Ant Detection Radius (0.8) controls the short-range response, and Ant Avoidance Strength (1.5) controls separation steering. New Ant Separation Clearance defaults to 0.02 world units. Existing Exploration Turn Speed controls smooth turning. No new avoidance behavior state or timers are exposed.

## Validation and limits

Run `Tools/Validation/Run-BorderValidation.ps1 -AntAvoidance` for isolated Unity checks of head-on traffic, high-speed passage past a stationary larger collider, initial coincident overlap recovery, opposite border steps passing beside a solid stick, six-ant crossing, all six moving behavior states, goal preservation and sequential high-speed movement before physics synchronization. The existing ReturnHomeExit and FoodScentRecovery checks cover unchanged obstacle exits.

This is local avoidance, not crowd pathfinding. An immobile enclosing crowd or a gap too narrow for both footprints may require yielding until space becomes available. Initial overlapping neighbors separate gradually rather than teleport. If the fixed query buffer fills, movement conservatively yields instead of ignoring unreported neighbors. Non-circular footprints are conservative circles and may need more clearance than their exact geometry. Validation invokes movement deterministically during Play Mode; full-colony visual tuning and performance profiling remain useful.
