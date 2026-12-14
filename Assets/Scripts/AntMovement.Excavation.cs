using UnityEngine;

public partial class AntMovement
{
    private AntExcavation excavationController;
    private bool excavationTravelActive;
    private Vector2 excavationTravelGoal;
    internal bool ExcavationTurningToObjective { get; private set; }
    internal bool ExcavationTurnMadeProgress { get; private set; }
    internal float ExcavationNavigationRadius => AntFootprintRadius();
    internal float ExcavationMovementSpeed => Mathf.Max(0f,speed);
    internal Vector2 ExcavationIntendedDirection => desiredMovement;
    internal bool ExcavationCommittedRetreat => trafficRetreating;
    internal bool ExcavationWaitingForPeer => trafficYielding || trafficFollowingPeer != null;
    internal string ExcavationTrafficMode => TrafficMode;
    internal AntExcavation.ExcavationWorkStage? ExcavationTrafficPeerWorkStage => excavationController?.WorkStage;

    internal Vector2 ExcavationCurrentHeading => currentDirection;
    internal bool ExcavationFollowingBorder => isFollowingBorder;
    internal Vector2 ExcavationImmediateObjective => excavationTravelGoal;
    internal void MoveExcavationCycleGoal(Vector2 goal) => MoveExcavationCycleGuided(goal,(goal-Position).normalized);
    internal void SetExcavationImmediateObjective(Vector2 goal)
    {
        if(excavationTravelActive&&isFollowingBorder&&(goal-excavationTravelGoal).sqrMagnitude>.0001f)
        {
            borderGoalCheckTime=borderClearTime=0f;
        }
        excavationTravelActive=true;excavationTravelGoal=goal;
    }
    internal void MoveExcavationCycleGuided(Vector2 goal,Vector2 direction)
    {
        SetExcavationImmediateObjective(goal);
        Vector2 before=currentDirection;SteerTowards(direction);
        ExcavationTurningToObjective=!TrafficOwnsSteering&&!isFollowingBorder&&direction.sqrMagnitude>.001f&&Vector2.Dot(currentDirection,direction.normalized)<.985f;
        ExcavationTurnMadeProgress=ExcavationTurningToObjective&&(currentDirection-before).sqrMagnitude>.000001f;
        if(ExcavationTurningToObjective){desiredMovement=direction.normalized;executedMovement=Vector2.zero;return;}
        MoveWithObstacles(TrafficOwnsSteering ? direction : currentDirection);
    }
    internal bool ExcavationRouteHeadingClear(Vector2 direction)
    {
        float step=Mathf.Max(.1f,speed*Time.fixedDeltaTime*2f);
        return ObstacleFreeDistance(direction,step,out _)>=step&&MovementEndpointAllowed(Position+direction*step);
    }
    internal void PauseExcavationEntrance()
    {
        EndExcavationCycleNavigation();ClearTrafficManeuver("Entrance blink");
        breadcrumbCount = 0;
        desiredMovement=executedMovement=trafficActual=Vector2.zero;
    }
    internal Vector2 SafeExcavationInwardHeading(Vector2 reversed,Vector2 towardSite)
    {
        Vector2 reference=reversed.sqrMagnitude>.001f?reversed.normalized:towardSite.normalized;
        for(int i=0;i<9;i++)
        {
            float angle=i==0?0f:((i+1)/2)*45f*(i%2==1?1f:-1f);
            Vector2 candidate=Quaternion.Euler(0,0,angle)*reference;
            if(ExcavationRouteHeadingClear(candidate))return candidate;
        }
        return Vector2.zero;
    }
    internal bool SynchronizeExcavationHeading(Vector2 heading)
    {
        if(heading.sqrMagnitude<.001f)return false;
        heading.Normalize();float oldRotation=movementBody.rotation;
        // Sprite forward is local +Y. No collider/scale is changed; verify the
        // rotated origin-centered physical envelope before restoring visibility.
        float angle=Mathf.Atan2(heading.y,heading.x)*Mathf.Rad2Deg-90f;
        transform.rotation=Quaternion.Euler(0f,0f,angle);movementBody.rotation=angle;
        Physics2D.SyncTransforms();
        int count=WorldContext.Physics(this).OverlapCircle(Position,ExcavationRadius,ObstacleFilter(),antSidestepSolids);
        bool clear=count<antSidestepSolids.Length;
        for(int i=0;i<count;i++)if(antSidestepSolids[i].attachedRigidbody!=movementBody&&antSidestepSolids[i].GetComponentInParent<AntMovement>()==null)clear=false;
        if(!clear){transform.rotation=Quaternion.Euler(0f,0f,oldRotation);movementBody.rotation=oldRotation;Physics2D.SyncTransforms();return false;}
        currentDirection=desiredMovement=trafficIntention=heading;executedMovement=trafficActual=Vector2.zero;
        generalDirection=currentState==AntState.FollowingScent||currentState==AntState.FollowingNestScent?(Vector2)transform.InverseTransformDirection(heading):heading;
        avoidanceActive=false;return true;
    }
    internal void EndExcavationCycleNavigation()
    {
        if(excavationTravelActive&&isFollowingBorder)EndBorder("Dirt cycle navigation paused or goal changed");
        excavationTravelActive=false;ExcavationTurningToObjective=ExcavationTurnMadeProgress=false;
    }
    internal void StepExcavationRecovery(Vector2 direction,float distance)
    { desiredMovement=direction;SteerTowards(direction);CommitAntAwareMovement(direction,Mathf.Max(0f,distance)); }
    internal ExcavationRejectionReason ExcavationStanceRejection { get; private set; }
    internal string ExcavationColliderDiagnostic
    {
        get
        {
            bool available = TryExcavationColliderGeometry(out float radius, out float offset);
            string shape = available ? $"colliderLocalRadius={antFootprintCollider.radius:F4} colliderWorldRadius={radius:F4} colliderWorldOffset={offset:F4}" : "colliderWorldRadius=unavailable fallback=navigationFootprint";
            return $"{shape} navigationFootprintRadius={AntFootprintRadius():F4} excavationFootprintRadius={ExcavationRadius:F4} excavationSafetyMargin={ExcavationSafetyMargin:F4}";
        }
    }
    internal string ExcavationStanceFailure { get; private set; } = "None";
    internal string ExcavationNavigationSnapshot => $"behavior={currentState} controller={(excavationController != null && excavationController.ControlsMovement ? "DigMode" : visualNavigationActive ? "Visual" : investigationActive ? "ScentInvestigation" : isFollowingBorder ? "FollowingBorder" : "Normal behavior steering")} border={isFollowingBorder} trafficPassing={trafficPassing} trafficYielding={trafficYielding} homeEstimate={homeVector.magnitude:F2} explorationDistance={Vector2.Distance(Position,nestPosition):F2}/{maxExplorationDistance:F2} returningFrustrated={returningFrustrated} searchFailures={failures} persistentDistance={searchDistance:F2}/{persistentDistanceLimit:F2}";
    private void RecordDigNavigationTrigger(string reason, bool returningHome)
    { if (excavationController != null) excavationController.NavigationTriggered(reason, returningHome); }
    internal void RegisterExcavation(AntExcavation controller) => excavationController=controller;
    internal void UnregisterExcavation(AntExcavation controller) { if(excavationController==controller)excavationController=null; }
    internal bool CanEnterDigMode => carriedFoodAmount<=0f && visualTargetKind==VisualTargetKind.None && !investigationActive &&
        (currentState==AntState.Exploring || currentState==AntState.SearchingForUnexplored || currentState==AntState.PersistentSearch);
    internal Vector2 ExcavationPosition => Position;
    // An origin-centered bound containing the complete world-space circle and offset.
    // Largest singular scale also remains conservative under transformed parent axes.
    private bool TryExcavationColliderGeometry(out float worldRadius, out float worldOffset)
    {
        worldRadius = worldOffset = 0f;
        if (antFootprintCollider == null) TryGetComponent(out antFootprintCollider);
        if (antFootprintCollider == null || !antFootprintCollider.enabled) return false;
        Transform shape = antFootprintCollider.transform;
        Vector2 x = shape.TransformVector(Vector3.right), y = shape.TransformVector(Vector3.up);
        float a = Vector2.Dot(x,x), c = Vector2.Dot(y,y), b = Vector2.Dot(x,y);
        float scale = Mathf.Sqrt(Mathf.Max(0f, .5f * (a+c+Mathf.Sqrt((a-c)*(a-c)+4f*b*b))));
        Vector3 lossy = shape.lossyScale;
        scale = Mathf.Max(scale, Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y)));
        worldRadius = antFootprintCollider.radius * scale;
        worldOffset = ((Vector2)shape.TransformVector(antFootprintCollider.offset)).magnitude;
        return worldRadius > 0f && !float.IsInfinity(worldRadius) && !float.IsNaN(worldRadius) && !float.IsInfinity(worldOffset) && !float.IsNaN(worldOffset);
    }
    internal float ExcavationSafetyMargin => excavationController != null ? excavationController.ExcavationSafetyMargin : .005f;
    internal float AntExcavationFootprintRadius()
    {
        if (TryExcavationColliderGeometry(out float radius, out float offset))
            return radius + offset + ExcavationSafetyMargin;
        return AntFootprintRadius() + ExcavationSafetyMargin;
    }
    internal float ExcavationRadius => AntExcavationFootprintRadius();
    internal float ExcavationClearance => Mathf.Max(.001f,obstacleClearance);
    internal void BeginExcavationAction()
    {
        if(isFollowingBorder)EndBorder("Excavation started");
        ClearTrafficManeuver("Excavation started");
    }
    internal void EndExcavationAction() => ClearTrafficManeuver("Dig Mode ended");
    internal void StepExcavationSearchTraffic(Vector2 direction, float deltaTime,
        float searchDistance, bool lateralSearch)
    {
        taskNavigationDirection = desiredMovement = direction;
        float budget = ExcavationMovementSpeed * deltaTime;
        if (!TrafficOwnsSteering && searchDistance > 0f) SteerTowards(direction);
        CommitAntAwareMovementWithTrafficBudget(direction, Mathf.Min(budget, searchDistance), budget, lateralSearch);
    }

    internal bool ExcavationFollowingFrontSearcher => previousFollowingPeer != null &&
        !IsLoaded && !previousFollowingPeer.IsLoaded && previousFollowingPeer.excavationController != null &&
        previousFollowingPeer.excavationController.SearchingExcavationFront;

    internal bool ExcavationSearchRetreatRequested
    {
        get
        {
            if (!GatherNearbyAnts(0f, ExcavationRadius)) return true;
            for (int i = 0; i < nearbyAntCount; i++)
                if (CanAcceptRetreatRequest(nearbyAntOwners[i])) return true;
            return false;
        }
    }

    internal bool FaceExcavation(Vector2 direction)
    {
        desiredMovement=direction;SteerTowards(direction);
        return Vector2.Dot(currentDirection,direction)>.8f;
    }
    internal bool ExcavationStanceReachable(Vector2 point) => CheckExcavationStance(point, false);

    bool CheckExcavationStance(Vector2 point, bool checkClaimedStances, bool terrainOnly = false)
    {
        float radius=ExcavationRadius;
        ExcavationStanceRejection = ExcavationRejectionReason.None;
        ExcavationStanceFailure = "Solid overlap at current footprint or saturated overlap buffer";
        int solids=WorldContext.Physics(this).OverlapCircle(Position,radius,ObstacleFilter(),antSidestepSolids);
        if(solids==antSidestepSolids.Length) { ExcavationStanceRejection = ExcavationRejectionReason.CurrentOverlapBufferFull; return false; }
        for(int i=0;i<solids;i++)if(antSidestepSolids[i].attachedRigidbody!=movementBody&&antSidestepSolids[i].GetComponentInParent<AntMovement>()==null) { ExcavationStanceRejection = ExcavationRejectionReason.CurrentFootprintBlocked; return false; }
        ExcavationStanceFailure = "Nearby-ant query saturated";
        if(!terrainOnly && !GatherNearbyAnts(Vector2.Distance(Position,point),radius)) { ExcavationStanceRejection = ExcavationRejectionReason.NearbyAntBufferFull; return false; }
        bool staying = (point - Position).sqrMagnitude < .00000001f;
        float occupiedRadius = staying ? radius - ExcavationSafetyMargin : radius;
        ExcavationStanceFailure = "Insufficient separation from another ant";
        for(int i=0;!terrainOnly && i<nearbyAntCount;i++)
            if(Vector2.Distance(Position,nearbyAntPositions[i])<occupiedRadius+nearbyAntRadii[i]+antSeparationClearance-.001f) { ExcavationStanceRejection = ExcavationRejectionReason.OtherAntBlocking; return false; }
        ExcavationStanceFailure = "Working position footprint overlaps solid soil";
        int endpointSolids=WorldContext.Physics(this).OverlapCircle(point,radius,ObstacleFilter(),antSidestepSolids);
        if(endpointSolids==antSidestepSolids.Length) { ExcavationStanceRejection=ExcavationRejectionReason.WorkingOverlapBufferFull; return false; }
        for(int i=0;i<endpointSolids;i++)
            if(antSidestepSolids[i].attachedRigidbody!=movementBody&&antSidestepSolids[i].GetComponentInParent<AntMovement>()==null) { ExcavationStanceRejection=ExcavationRejectionReason.WorkingPositionBlocked; return false; }
        if (checkClaimedStances && !staying)
        {
            for (int i = 0; i < nearbyAntCount; i++)
            {
                var peer = nearbyAntOwners[i].excavationController;
                if (peer == null || !peer.TryGetClaimedExcavationStance(out Vector2 stance)) continue;
                float separation = radius + nearbyAntRadii[i] + antSeparationClearance - .001f;
                if ((stance - point).sqrMagnitude >= separation * separation) continue;
                ExcavationStanceRejection = ExcavationRejectionReason.OtherAntBlocking;
                ExcavationStanceFailure = "Working position overlaps another reserved excavation stance";
                return false;
            }
        }
        Vector2 delta=point-Position;float distance=delta.magnitude;if(distance<.0001f)return true;
        ExcavationStanceFailure = "Solid blocks direct footprint sweep to exposed stance (or cast buffer saturated)";
        int count=WorldContext.Physics(this).CircleCast(Position,radius,delta/distance,distance+ExcavationClearance,ObstacleFilter(),obstacleHits);
        if(count==obstacleHits.Length) { ExcavationStanceRejection = ExcavationRejectionReason.ApproachSweepBufferFull; return false; }
        for(int i=0;i<count;i++)
        {
            var hit=obstacleHits[i];
            if(hit.collider!=null&&hit.collider.attachedRigidbody!=movementBody&&hit.collider.GetComponentInParent<AntMovement>()==null&&hit.distance<distance+ExcavationClearance) { ExcavationStanceRejection = ExcavationRejectionReason.ApproachSweepBlocked; return false; }
        }
        Vector2 direction = delta / distance;
        for (int i = 0; !terrainOnly && i < nearbyAntCount; i++)
        {
            Vector2 offset = nearbyAntPositions[i] - Position;
            float along = Mathf.Clamp(Vector2.Dot(offset, direction), 0f, distance);
            float separation = radius + nearbyAntRadii[i] + antSeparationClearance - .001f;
            if ((offset - direction * along).sqrMagnitude >= separation * separation) continue;
            ExcavationStanceRejection = ExcavationRejectionReason.OtherAntBlocking;
            ExcavationStanceFailure = along == distance ? "Another ant occupies the working position" : "Another ant blocks the working approach";
            return false;
        }
        return true;
    }
    internal bool ExcavationWorkPositionReachable(Vector2 point) => CheckExcavationStance(point, true);

    internal RaycastHit2D SenseExcavationObstacle(Vector2 direction, float range)
    {
        SenseObstacle(direction, range, out var hit);
        return hit;
    }

    internal bool ExcavationSearchStepClear(Vector2 point, out bool terrainBlocked, out bool antBlocked)
    {
        Vector2 delta = point - Position;
        float distance = delta.magnitude;
        float radius = ExcavationRadius;
        terrainBlocked = !CheckExcavationStance(point, false, terrainOnly: true);
        excavationController?.ObserveExcavationSearchStance(ExcavationStanceRejection);
        antBlocked = !GatherNearbyAnts(distance, radius);
        if (antBlocked || distance < .00001f) return !antBlocked && !terrainBlocked;

        // Check peers independently so soil cannot mask a peer obstruction.
        Vector2 direction = delta / distance;
        antBlocked = SafeAntTravel(direction, distance, radius, out _) < distance - .0001f;
        for (int i = 0; !antBlocked && i < nearbyAntCount; i++)
        {
            var peer = nearbyAntOwners[i].excavationController;
            if (peer == null || !peer.TryGetClaimedExcavationStance(out Vector2 stance)) continue;
            float separation = radius + nearbyAntRadii[i] + antSeparationClearance;
            Vector2 offset = stance - Position;
            float along = Mathf.Clamp(Vector2.Dot(offset, direction), 0f, distance);
            antBlocked = along > .00001f && (offset - direction * along).sqrMagnitude < separation * separation;
        }
        float travel = EvaluateLocalTravel(direction, distance, AntFootprintRadius(),
            out MovementRestriction restriction, out _);
        terrainBlocked |= (restriction & (MovementRestriction.Terrain | MovementRestriction.Navigation)) != 0;
        antBlocked |= (restriction & MovementRestriction.Ant) != 0;
        return !terrainBlocked && !antBlocked && travel >= distance - .0001f;
    }

    internal bool? ExcavationAntBlocks(Vector2 goal, out AntMovement blocker)
    {
        blocker = null;
        Vector2 delta = goal - Position;
        float distance = delta.magnitude;
        float radius = AntFootprintRadius();
        if (distance < .0001f) return false;
        if (!GatherNearbyAnts(distance, radius)) return null;
        Vector2 direction = delta / distance;
        for (int i = 0; i < nearbyAntCount; i++)
        {
            Vector2 offset = nearbyAntPositions[i] - Position;
            float along = Vector2.Dot(offset, direction);
            if (along < 0f) continue;
            float separation = radius + nearbyAntRadii[i] + antSeparationClearance;
            if ((offset - direction * Mathf.Min(along, distance)).sqrMagnitude < separation * separation)
            {
                blocker = nearbyAntOwners[i];
                return true;
            }
        }
        return false;
    }

    internal bool ExcavationInteractionClear(Vector2 origin, Vector2 face)
    {
        Vector2 delta=face-origin;float distance=delta.magnitude;
        if(distance<.0001f) return true;
        // Stop just short of the selected face: its target soil is expected there.
        int count=WorldContext.Physics(this).Raycast(origin,delta/distance,Mathf.Max(0f,distance-.001f),ObstacleFilter(),obstacleHits);
        if(count==obstacleHits.Length) { ExcavationStanceRejection=ExcavationRejectionReason.InteractionBufferFull; ExcavationStanceFailure="Interaction ray buffer saturated"; return false; }
        for(int i=0;i<count;i++)
            if(obstacleHits[i].collider!=null&&obstacleHits[i].collider.attachedRigidbody!=movementBody&&obstacleHits[i].collider.GetComponentInParent<AntMovement>()==null)
            { ExcavationStanceRejection=ExcavationRejectionReason.InteractionBlocked; ExcavationStanceFailure="Intervening soil blocks digging interaction"; return false; }
        return true;
    }

    internal bool ExcavationNavigationSegmentClear(Vector2 from,Vector2 to) =>
        NavigationSegmentClear(from, to, AntFootprintRadius());

    internal bool PortalSegmentClear(Vector2 from, Vector2 to) =>
        NavigationSegmentClear(from, to, PortalRadius + ExcavationClearance);

    private bool NavigationSegmentClear(Vector2 from, Vector2 to, float radius)
    {
        for(int endpoint=0;endpoint<2;endpoint++)
        {
            Vector2 position=endpoint==0?from:to;
            int count=WorldContext.Physics(this).OverlapCircle(position,radius,ObstacleFilter(),antSidestepSolids);
            if(count==antSidestepSolids.Length)return false;
            for(int i=0;i<count;i++)if(antSidestepSolids[i].attachedRigidbody!=movementBody&&antSidestepSolids[i].GetComponentInParent<AntMovement>()==null)return false;
        }
        Vector2 delta=to-from;float length=delta.magnitude;if(length<.0001f)return true;
        int hits=WorldContext.Physics(this).CircleCast(from,radius,delta/length,length,ObstacleFilter(),obstacleHits);
        if(hits==obstacleHits.Length)return false;
        for(int i=0;i<hits;i++)if(obstacleHits[i].collider!=null&&obstacleHits[i].collider.attachedRigidbody!=movementBody&&obstacleHits[i].collider.GetComponentInParent<AntMovement>()==null)return false;
        return true;
    }

}


