using System.Collections.Generic;
using UnityEngine;

/// <summary>Reusable, read-only reconstruction of one existing graph. No world coordinates enter inference.</summary>
public sealed class LandmarkMapSnapshot
{
    public readonly struct Placement
    {
        public readonly Vector2 Position;
        public readonly float Uncertainty;
        public readonly float Confidence;
        public readonly LandmarkMemoryNode Previous;

        public Placement(Vector2 position, float uncertainty, float confidence, LandmarkMemoryNode previous)
        {
            Position = position;
            Uncertainty = uncertainty;
            Confidence = confidence;
            Previous = previous;
        }
    }

    private readonly Dictionary<LandmarkMemoryNode, Placement> placements = new Dictionary<LandmarkMemoryNode, Placement>();
    private readonly HashSet<LandmarkMemoryNode> settled = new HashSet<LandmarkMemoryNode>();
    public int AnchoredLandmarkCount => Mathf.Max(0, placements.Count - 1);
    public bool TryGetPlacement(LandmarkMemoryNode node, out Placement placement) => placements.TryGetValue(node, out placement);

    public void Rebuild(AntLandmarkMemory memory)
    {
        placements.Clear();
        settled.Clear();
        placements.Add(memory.Nest, new Placement(Vector2.zero, 0f, 1f, null));
        // Dijkstra for small networks. Sum standard deviations conservatively:
        // edges may share evidence, so adding independent variances would overstate precision.
        while (true)
        {
            LandmarkMemoryNode current = null;
            float lowest = float.PositiveInfinity;
            foreach (var pair in placements)
                if (!settled.Contains(pair.Key) && pair.Value.Uncertainty < lowest)
                {
                    current = pair.Key;
                    lowest = pair.Value.Uncertainty;
                }
            if (current == null) break;
            settled.Add(current);
            Placement origin = placements[current];
            foreach (LandmarkConnection edge in memory.Connections)
            {
                if (!edge.TryGetOffsetFrom(current, out Vector2 offset)) continue;
                LandmarkMemoryNode next = edge.From == current ? edge.To : edge.From;
                if (settled.Contains(next) ||
                    (next.Kind == LandmarkMemoryNodeKind.Landmark && next.Landmark == null) ||
                    !Finite(offset.x) || !Finite(offset.y) || !Finite(edge.Uncertainty) ||
                    !Finite(edge.confidence) || edge.confidence <= 0f) continue;
                float uncertainty = origin.Uncertainty + edge.Uncertainty;
                if (!placements.TryGetValue(next, out Placement old) || uncertainty < old.Uncertainty)
                    placements[next] = new Placement(origin.Position + offset, uncertainty,
                        Mathf.Min(origin.Confidence, Mathf.Min(edge.confidence, 1f / (1f + uncertainty * uncertainty))), current);
            }
        }
    }

    public bool TryEstimateHome(IReadOnlyList<LandmarkObservation> observations, int sequence,
        float maximumObservationUncertainty, out LandmarkHomeEstimate estimate)
    {
        estimate = default;
        bool available = false;
        float best = float.PositiveInfinity;
        foreach (LandmarkObservation observation in observations)
        {
            if (observation.Node == null || observation.Node.Kind != LandmarkMemoryNodeKind.Landmark ||
                observation.Landmark == null || !observation.Landmark.isActiveAndEnabled ||
                observation.SampleSequence != sequence || !Finite(observation.Uncertainty) ||
                observation.Uncertainty > maximumObservationUncertainty ||
                !Finite(observation.EstimatedVector.x) || !Finite(observation.EstimatedVector.y) ||
                !placements.TryGetValue(observation.Node, out Placement placement)) continue;
            // No averaging: the current reading may also have contributed to the graph.
            float uncertainty = placement.Uncertainty + observation.Uncertainty;
            if (uncertainty >= best) continue;
            best = uncertainty;
            available = true;
            estimate = new LandmarkHomeEstimate(observation.EstimatedVector - placement.Position,
                uncertainty, placement.Confidence, observation.Node);
        }
        return available;
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}

public readonly struct LandmarkHomeEstimate
{
    public readonly Vector2 Vector;
    public readonly float Uncertainty;
    public readonly float RouteConfidence;
    public readonly LandmarkMemoryNode ObservedLandmark;

    public LandmarkHomeEstimate(Vector2 vector, float uncertainty, float routeConfidence, LandmarkMemoryNode landmark)
    {
        Vector = vector;
        Uncertainty = uncertainty;
        RouteConfidence = routeConfidence;
        ObservedLandmark = landmark;
    }
}
