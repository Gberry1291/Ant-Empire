using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class ExcavationEffort
{
    internal readonly Guid Id = Guid.NewGuid();
    internal readonly List<Vector2Int> MarkerCells = new List<Vector2Int>();
    internal readonly UndergroundTerrain Terrain;
    internal readonly Vector2 Origin;
    internal readonly Vector2 Direction;
    internal Vector2 Frontier { get; private set; }
    internal int Participants { get; private set; }
    internal bool Active => Participants > 0;

    internal ExcavationEffort(UndergroundTerrain terrain, Vector2 origin, Vector2 direction)
    {
        Terrain = terrain;
        Origin = Frontier = origin;
        Direction = direction.normalized;
    }

    internal float Progress(Vector2 position) => Vector2.Dot(position - Origin, Direction);
    internal void Join()
    {
        if (++Participants == 1) Terrain.RegisterExcavationEffort(this);
    }

    internal void Leave()
    {
        if (--Participants == 0 && Terrain != null) Terrain.UnregisterExcavationEffort(this);
    }

    internal void Advance(Vector2 position)
    {
        if (Progress(position) > Progress(Frontier)) Frontier = position;
    }
}

public sealed partial class UndergroundTerrain
{
    [SerializeField, Tooltip("Draw active excavation directions in the Scene view.")]
    private bool showDirectionalExcavationTrails;

    internal readonly struct ExcavationMarker
    {
        internal readonly ExcavationEffort Effort;
        internal readonly Vector2 Position;

        internal ExcavationMarker(ExcavationEffort effort, Vector2 position)
        {
            Effort = effort;
            Position = position;
        }
    }

    private readonly Dictionary<Vector2Int, List<ExcavationMarker>> excavationMarkers =
        new Dictionary<Vector2Int, List<ExcavationMarker>>();

    internal void MarkExcavation(ExcavationEffort effort, Vector2 position)
    {
        Vector2Int cell = WorldToCell(position);
        if (!IsExcavated(cell)) return;
        if (!excavationMarkers.TryGetValue(cell, out var markers))
            excavationMarkers.Add(cell, markers = new List<ExcavationMarker>());
        foreach (var marker in markers)
            if (marker.Effort == effort) return;
        markers.Add(new ExcavationMarker(effort, position));
        effort.MarkerCells.Add(cell);
    }

    // Membership is independent of marker visibility and local reachability.
    private readonly List<ExcavationEffort> activeEfforts = new List<ExcavationEffort>();
    internal ExcavationEffort ActiveExcavationEffort => activeEfforts.Count == 0 ? null : activeEfforts[0];
    internal void RegisterExcavationEffort(ExcavationEffort effort) => activeEfforts.Add(effort);

    internal void UnregisterExcavationEffort(ExcavationEffort effort)
    {
        activeEfforts.Remove(effort);
        foreach (var cell in effort.MarkerCells)
        {
            var markers = excavationMarkers[cell];
            for (int i = 0; i < markers.Count; i++)
            {
                if (markers[i].Effort != effort) continue;
                markers.RemoveAt(i);
                break;
            }
            if (markers.Count == 0) excavationMarkers.Remove(cell);
        }
        effort.MarkerCells.Clear();
    }

    internal void SenseExcavationMarkers(Vector2 position, float radius, List<ExcavationMarker> results)
    {
        results.Clear();
        if (excavationMarkers.Count == 0) return;
        Vector2 extent = Vector2.one * radius;
        Vector2Int min = WorldToCell(position - extent);
        Vector2Int max = WorldToCell(position + extent);
        float radiusSquared = radius * radius;
        for (int y = min.y; y <= max.y; y++)
        for (int x = min.x; x <= max.x; x++)
        {
            if (!excavationMarkers.TryGetValue(new Vector2Int(x, y), out var markers)) continue;
            foreach (var marker in markers)
                if (marker.Effort.Active && (marker.Position - position).sqrMagnitude <= radiusSquared)
                    results.Add(marker);
        }
    }

    private void OnDrawGizmos()
    {
        if (!showDirectionalExcavationTrails || Tilemap == null) return;
        foreach (var markers in excavationMarkers.Values)
        {
            int lane = 0;
            foreach (var marker in markers)
            {
                if (!marker.Effort.Active) continue;
                Vector2 direction = marker.Effort.Direction;
                Vector2 side = new Vector2(-direction.y, direction.x);
                Vector3 start = marker.Position + Vector2.up * (lane++ * CellSize * .2f);
                start.z = Tilemap.transform.position.z;
                Vector3 tip = start + (Vector3)(direction * CellSize * .8f);
                uint color = unchecked((uint)marker.Effort.Id.GetHashCode());
                Gizmos.color = Color.HSVToRGB(color % 1024 / 1024f, .8f, 1f);
                Gizmos.DrawLine(start, tip);
                Gizmos.DrawLine(tip, tip + (Vector3)((-direction + side) * CellSize * .25f));
                Gizmos.DrawLine(tip, tip + (Vector3)((-direction - side) * CellSize * .25f));
            }
        }
    }
}
