using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class WorldPortalEndpoint
{
    [SerializeField, Min(.05f)] private float radius = .7f;
    [SerializeField, Min(.04f)] private float interactionWidth = .13f;
    [SerializeField, Min(.02f)] private float transitSeconds = .3f;
    [SerializeField] private bool showPortalGizmos;
    private readonly Collider2D[] hits = new Collider2D[32];
    private readonly List<AntMovement> residents = new();
    private readonly List<Passage> incoming = new(), outgoing = new();
    public int Completed { get; private set; }
    public int Blocked { get; private set; }
    public int Reservations => incoming.Count;
    public int Departures => outgoing.Count;
    public Vector2 Center => transform.position;
    public bool Available => isActiveAndEnabled && connectedEndpoint != null &&
        connectedEndpoint.isActiveAndEnabled && Layer != null && TryGetDestination(out _, out _);

    internal sealed class Passage
    {
        internal AntMovement ant;
        internal WorldPortalEndpoint from, to;
        internal Vector2 point;
        internal float finish;
        internal CircleCollider2D claim;

        internal void Cancel()
        {
            Release();
            if (ant != null) ant.EndPassage(false);
        }

        internal void Release()
        {
            from.outgoing.Remove(this);
            to.incoming.Remove(this);
            if (claim == null) return;
            claim.enabled = false;
            Object.Destroy(claim.gameObject);
        }
    }

    private CircleCollider2D Solid(string label, Vector2 center, float size)
    {
        var obj = new GameObject(label) { layer = 6 };
        obj.transform.SetParent(transform, false);
        obj.transform.position = new Vector3(center.x, center.y, transform.position.z);
        var circle = obj.AddComponent<CircleCollider2D>();
        var scale = obj.transform.lossyScale;
        circle.radius = size / Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        return circle;
    }

    private void OnDisable()
    {
        while (incoming.Count > 0) incoming[0].Cancel();
        while (outgoing.Count > 0) outgoing[0].Cancel();
    }

    internal float Reach(AntMovement ant) => radius + ant.PortalRadius + ant.ExcavationClearance + interactionWidth;
    internal Vector2 Approach(AntMovement ant)
    {
        Vector2 outward = (ant.ExcavationPosition - Center).normalized;
        float distance = Reach(ant) - interactionWidth * .5f;
        Vector2 start = ant.ExcavationPosition;
        Vector2 direct = Center + outward * distance;
        if (ant.rimWaypoint.HasValue)
        {
            Vector2 waypoint = ant.rimWaypoint.Value;
            if (Vector2.Distance(start, waypoint) > .005f && Vector2.Distance(start, waypoint) < 1f &&
                ant.PortalSegmentClear(start, waypoint)) return waypoint;
            ant.rimWaypoint = null;
        }
        if (Vector2.Distance(start, Center) > distance + .85f ||
            ant.PortalSegmentClear(start, direct)) return direct;

        // A wall may cover just this arc. Probe nearby arcs, then a short
        // tangential step around the obstruction before relying on border following.
        var hit = ant.SenseExcavationObstacle(-outward, Vector2.Distance(start, direct));
        Vector2 normal = hit.collider != null ? hit.normal : outward;
        for (int i = 1; i <= 12; i++)
        {
            float angle = ((i + 1) / 2) * 12f * (i % 2 == 0 ? 1 : -1);
            Vector2 dir = Quaternion.Euler(0, 0, angle) * outward;
            Vector2 candidate = Center + dir * distance;
            if (ant.PortalSegmentClear(start, candidate)) return candidate;
            Vector2 tangent = new Vector2(-normal.y, normal.x) * Mathf.Sign(angle);
            Vector2 via = start + tangent * Mathf.Min(.85f, Mathf.Abs(angle) * .016f);
            for (int j = 0; j < 3; j++, via += outward * .065f)
            {
                if (!ant.PortalSegmentClear(start, via) ||
                    !ant.PortalSegmentClear(via, candidate)) continue;
                ant.rimWaypoint = via;
                return via;
            }
        }
        return direct;
    }

    internal bool AtRim(AntMovement ant)
    {
        Vector2 p = ant.ExcavationPosition;
        float distance = Vector2.Distance(p, Center);
        return distance >= radius + ant.PortalRadius && distance <= Reach(ant) &&
            ant.ExcavationInteractionClear(p, Center + (p - Center).normalized * (radius + .005f));
    }

    // Contact triggers can be smaller than a worker's navigation envelope.
    private bool Clear(AntMovement ant, Vector2 p, Collider2D own = null)
    {
        float r = ant.PortalRadius;
        var filter = new ContactFilter2D { useTriggers = false };
        int count = Layer.Physics.OverlapCircle(p, r + ant.ExcavationClearance, filter, hits);
        if (count == hits.Length) return false;
        for (int i = 0; i < count; ++i)
            if (hits[i] != own && hits[i].attachedRigidbody != ant.GetComponent<Rigidbody2D>()) return false;
        foreach (var peer in residents)
            if (peer != ant && Vector2.Distance(p, peer.ExcavationPosition) <
                r + peer.PortalRadius + Mathf.Max(ant.PortalGap, peer.PortalGap) - .001f) return false;
        return true;
    }

    internal Passage Request(AntMovement ant, int level)
    {
        if (!Available || connectedEndpoint.Layer.LevelId != level || !WorldContext.Same(this, ant) ||
            ant.InTransit || !AtRim(ant)) return null;
        Physics2D.SyncTransforms();
        Layer.GetComponentsInChildren<AntMovement>(residents);
        if (!Clear(ant, ant.ExcavationPosition)) return null;
        var dest = connectedEndpoint;
        dest.Layer.GetComponentsInChildren<AntMovement>(dest.residents);
        Vector2 radial = (ant.ExcavationPosition - Center).normalized;
        float distance = dest.Reach(ant) - dest.interactionWidth * .5f;
        var grid = WorldContext.Find<PheromoneGrid>(dest);
        int samples = Mathf.Clamp(Mathf.CeilToInt(2 * Mathf.PI * distance / ant.PortalRadius), 32, 128);
        for (int i = 0; i < samples; ++i)
        {
            int offset = (i + 1) / 2 * (i % 2 == 0 ? 1 : -1);
            Vector2 dir = Quaternion.Euler(0, 0, offset * 360f / samples) * radial;
            Vector2 point = dest.Center + dir * distance;
            if ((grid != null && !grid.IsInsideGrid(point)) || !dest.Clear(ant, point)) continue;
            var ticket = new Passage {
                ant = ant, from = this, to = dest, point = point, finish = Time.time + transitSeconds,
                claim = dest.Solid("Reserved arrival", point, ant.PortalRadius + ant.PortalGap)
            };
            outgoing.Add(ticket);
            dest.incoming.Add(ticket);
            Physics2D.SyncTransforms();
            return ticket;
        }
        Blocked++;
        return null;
    }

    internal void Advance(Passage ticket)
    {
        var dest = ticket.to;
        var ant = ticket.ant;
        if (!Available || dest != connectedEndpoint || !WorldContext.Same(this, ant) ||
            ticket.claim == null || !ticket.claim.enabled || !AtRim(ant))
        { ticket.Cancel(); return; }
        if (Time.time < ticket.finish) return;
        Physics2D.SyncTransforms();
        dest.Layer.GetComponentsInChildren<AntMovement>(dest.residents);
        Vector2 delta = ticket.point - dest.Center;
        var grid = WorldContext.Find<PheromoneGrid>(dest);
        if (delta.magnitude > dest.Reach(ant) || (grid != null && !grid.IsInsideGrid(ticket.point)) ||
            !dest.Clear(ant, ticket.point, ticket.claim))
        {
            Blocked++;
            ticket.Cancel();
            return;
        }

        // Hold the source footprint until commit, so cancellation is always safe.
        // Unity migrates scene roots only.
        ant.movingBetweenScenes = true;
        try
        {
            ant.transform.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(ant.gameObject, dest.gameObject.scene);
            ant.transform.SetParent(dest.Layer.transform, true);
            ant.GetComponent<WorldLayerMember>().RefreshMembership();
            ant.OccupyArrival(ticket.point, delta.normalized);
            Physics2D.SyncTransforms();
        }
        finally { ant.movingBetweenScenes = false; }
        ticket.Release();
        Completed++;
        ant.EndPassage(true);
    }
}
