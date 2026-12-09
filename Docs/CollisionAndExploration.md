# Collision and exploration setup

AntMovement now runs on FixedUpdate. Existing kinematic Rigidbody2D and trigger colliders are retained. All movement goes through MoveWithObstacles: a world-space circle sweep clips the complete movement segment before writing Rigidbody2D.position. This is an explicit swept controller, not solver-driven MovePosition motion. Navigation immediately measures the resulting body displacement. No additional solid ant collider is needed; the food/contact trigger stays independent of the swept footprint.

## Unity setup

- Layer 6 is now SolidObstacle. The SampleScene object named Square (BoxCollider2D) is assigned to it and Is Trigger is disabled.
- Assign each additional physical obstacle's collider GameObject to SolidObstacle and disable Is Trigger. Box, Circle, Polygon, Capsule and other Unity 2D collider shapes can be used. For landmark objects, only assign a solid collider if physical obstruction is wanted; landmark recognition does not assign collision behavior.
- Keep ants on Ant; food and nest detection volumes must remain triggers on other layers. Keep the existing ant Rigidbody2D simulated and its contact trigger enabled. Awake configures the body as kinematic with no gravity or rotation.
- Expand Ant simulation settings in the existing custom Inspector. Under Physical Obstacles, set Obstacle Layer Mask to SolidObstacle (default), Physical Radius to the desired world-space footprint (default 0.15), Detection Distance to 0.8 and Clearance to 0.025. Radius is independent of transform scale and the existing food-contact trigger radius.
- Enable Show Obstacle Debug and Scene Gizmos for a selected ant: white footprint, yellow desired cast, cyan executed heading, red hit point, and avoidance side/blocked text. Landmark visualization is unchanged.
- Minimum relocation uses Relocation Distance (8); Maximum Relocation Distance defaults to 15. Previously customized serialized values are preserved. Persistent Distance Limit (24) still bounds the overall unsuccessful relocation effort.

## Behavior

Avoidance samples local directions, retains a side briefly, and clips the final smoothed heading with a separate full-step sweep. It changes currentDirection (execution), not generalDirection (goal), homeVector or the remembered food destination. A detour does not reset the persistent-search leg. A fully blocked explorer incurs a failure at most once per Obstacle Failure Interval (3 seconds); carrying and homing ants retain their delivery/return goal.

Exploration deposition is centralized after actual movement. Empty-handed homing, scent following, return-to-food and exploration all qualify. Carrying ants do not. Both moving time and a minimum traveled distance are required before a drop; waiting and fully blocked movement contribute neither. Grid strength/spread are unchanged. There is no food-trail deposition implementation in this checkout to modify.

## Verification

Runtime and Editor assemblies compile with existing Unity API deprecation warnings. Play Mode behavior has not been executed by the coding agent. Run these scene checks:

| Check | Setup | Expected |
|---|---|---|
| Solid stick | Put a thin SolidObstacle box across a route; repeat at speed 20 | Swept footprint never crosses the solid; local detour or pause |
| Collider shapes | Repeat with circle and polygon obstacles | Actual collider geometry blocks movement |
| Food delivery | Obstacle between carrying ant and nest | Load and homing goal retained; no exploration deposits |
| Empty return | Trigger frustration return | Exploration deposits continue only during movement; normal nest arrival/rest |
| Persistent relocation | Familiar open territory, enough radius; select ant | 8–15 actual units before next sniff unless food, discoveries, boundary or total budget interrupt |
| Ordinary detour | Rock across a persistent-search leg | Leg distance continues from actual movement; commitment direction retained |
| Fully blocked | Enclose ant without overlap at spawn | No penetration or stationary deposition; bounded exploration failure events |
| Multiple ants | Six ants, shared obstacle | Independent sides, frustration and commitment; no physical pushing |
| Trigger access | Food/nest triggers, non-solid landmark | Food accessible and landmarks recognized; triggers do not obstruct |
| Navigation | Disable estimation errors, take detour then return | Home vector follows actual detour displacement |

Known limits: local steering cannot solve long barriers, U-shaped traps or global routes. Spawn ants outside solids; initial overlap conservatively stops motion rather than teleporting them out. Moving obstacles that sweep through an ant between ticks are outside this static-obstacle phase. High-speed food/nest trigger crossing still depends on the existing trigger mechanism. Very small exploration radii can interrupt an 8–15 unit leg early. Existing ShouldBeHome behavior remains unchanged if path integration exhausts beyond nest scent range.
