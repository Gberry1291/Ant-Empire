using UnityEngine;

/// <summary>Local visibility queries only; callers decide which targets matter.</summary>
public sealed class ShortRangeVision
{
    private readonly Collider2D[] candidates = new Collider2D[64];
    private readonly RaycastHit2D[] blockers = new RaycastHit2D[32];

    public int GatherCandidates(Vector2 observer, float radius, int layerMask = Physics2D.AllLayers, Rigidbody2D observerBody = null)
    {
        var filter = new ContactFilter2D();
        filter.SetLayerMask(layerMask);
        filter.useTriggers = true;
        return WorldContext.Physics(observerBody).OverlapCircle(observer, Mathf.Max(0f, radius), filter, candidates);
    }

    public Collider2D GetCandidate(int index) => candidates[index];

    public bool TryObserve(Component target, Collider2D shape, Vector2 observer, float radius,
        ContactFilter2D obstacleFilter, Rigidbody2D observerBody, out Vector2 visiblePoint)
    {
        visiblePoint = Vector2.zero;
        if (target == null || !target.gameObject.activeInHierarchy || radius <= 0f || !WorldContext.Same(observerBody, target)) return false;
        if (shape == null)
            return TryPoint(target, null, observer, target.transform.position, radius,
                obstacleFilter, observerBody, out visiblePoint);
        if (!shape.isActiveAndEnabled) return false;

        Bounds bounds = shape.bounds;
        // Nearest surface first, then a fixed set of alternate parts for partial
        // occlusion. ClosestPoint projects samples onto the actual collider shape.
        for (int i = 0; i < 10; i++)
        {
            Vector2 point;
            if (i == 0) point = shape.ClosestPoint(observer);
            else if (i == 1) point = shape.ClosestPoint(bounds.center);
            else
            {
                float angle = (i - 2) * Mathf.PI * .25f;
                Vector2 sample = (Vector2)bounds.center + new Vector2(
                    Mathf.Cos(angle) * bounds.extents.x, Mathf.Sin(angle) * bounds.extents.y);
                point = shape.ClosestPoint(sample);
            }
            if (TryPoint(target, shape, observer, point, radius, obstacleFilter, observerBody, out visiblePoint))
                return true;
        }
        return false;
    }

    private bool TryPoint(Component target, Collider2D targetShape, Vector2 observer, Vector2 point,
        float radius, ContactFilter2D obstacleFilter, Rigidbody2D observerBody, out Vector2 visiblePoint)
    {
        visiblePoint = Vector2.zero;
        if ((point - observer).sqrMagnitude > radius * radius) return false;
        obstacleFilter.useTriggers = false;
        int count = WorldContext.Physics(observerBody).Linecast(observer, point, obstacleFilter, blockers);
        if (count == blockers.Length) return false;
        for (int i = 0; i < count; i++)
        {
            Collider2D blocker = blockers[i].collider;
            if (blocker == null || blocker == targetShape || blocker.gameObject == target.gameObject ||
                blocker.attachedRigidbody == observerBody || blocker.GetComponentInParent<AntMovement>() != null)
                continue;
            return false;
        }
        visiblePoint = point;
        return true;
    }
}
