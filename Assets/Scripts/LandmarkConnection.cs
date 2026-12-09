using System.Collections.Generic;
using UnityEngine;

public enum LandmarkMemoryNodeKind { Nest, Landmark }
public enum LandmarkConnectionSource { PathIntegration, SimultaneousObservation, NestObservation, ConfirmedNest }

public sealed class LandmarkMemoryNode
{
    public LandmarkMemoryNodeKind Kind { get; }
    public Landmark Landmark { get; }
    public string Label => Kind == LandmarkMemoryNodeKind.Nest ? "Nest"
        : Landmark != null ? Landmark.gameObject.name : "Destroyed landmark";
    internal int Index { get; }

    internal LandmarkMemoryNode(int index, LandmarkMemoryNodeKind kind, Landmark landmark = null)
    {
        Index = index;
        Kind = kind;
        Landmark = landmark;
    }
}

public sealed class LandmarkConnection
{
    public LandmarkMemoryNode From { get; }
    public LandmarkMemoryNode To { get; }
    public Vector2 estimatedOffset;
    public float confidence;
    public int independentObservations;
    public float Uncertainty => Mathf.Sqrt(Variance);
    public LandmarkConnectionSource Source { get; internal set; }
    public int FirstJourney { get; }

    internal float Variance;
    internal float SharedOrientationVariance;
    internal int LastSampleSequence;
    // Sparse evidence metadata, not a movement path: only accepted independent views.
    internal readonly List<EvidenceViewpoint> Viewpoints = new List<EvidenceViewpoint>();

    internal struct EvidenceViewpoint
    {
        public Vector2 position;
        public float uncertainty;
        public int orientationEpoch;
        public int journey;
    }

    internal LandmarkConnection(LandmarkMemoryNode from, LandmarkMemoryNode to,
        Vector2 offset, float variance, LandmarkConnectionSource source, LandmarkObservationFrame frame)
    {
        From = from;
        To = to;
        estimatedOffset = offset;
        Variance = variance;
        Source = source;
        FirstJourney = frame.journey;
        independentObservations = 1;
        RememberViewpoint(frame);
        RefreshConfidence();
    }

    public bool TryGetOffsetFrom(LandmarkMemoryNode endpoint, out Vector2 offset)
    {
        offset = endpoint == From ? estimatedOffset : endpoint == To ? -estimatedOffset : Vector2.zero;
        return endpoint == From || endpoint == To;
    }

    internal void RememberViewpoint(LandmarkObservationFrame frame)
    {
        LastSampleSequence = frame.sampleSequence;
        Viewpoints.Add(new EvidenceViewpoint
        {
            position = frame.estimatedObserverPosition,
            uncertainty = frame.navigationUncertainty,
            orientationEpoch = frame.orientationEpoch,
            journey = frame.journey
        });
    }

    internal void RefreshConfidence()
    {
        // A one-unit variance scale: a heuristic reliability, not a biological probability.
        confidence = 1f / (1f + Variance);
        if (Source == LandmarkConnectionSource.PathIntegration)
            confidence = Mathf.Min(0.25f, confidence);
    }
}
