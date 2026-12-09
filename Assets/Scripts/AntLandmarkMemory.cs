using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>One ant's observational network. Never reads or writes navigation state.</summary>
public sealed class AntLandmarkMemory
{
    private readonly Dictionary<Landmark, LandmarkMemoryNode> landmarks = new Dictionary<Landmark, LandmarkMemoryNode>();
    private readonly Dictionary<ConnectionKey, LandmarkConnection> connections = new Dictionary<ConnectionKey, LandmarkConnection>();
    private readonly List<Landmark> destroyedLandmarks = new List<Landmark>();
    private readonly List<ConnectionKey> destroyedConnections = new List<ConnectionKey>();
    private int nextNodeIndex = 1;

    public LandmarkMemoryNode Nest { get; } = new LandmarkMemoryNode(0, LandmarkMemoryNodeKind.Nest);
    public IReadOnlyCollection<LandmarkMemoryNode> Landmarks => landmarks.Values;
    public int KnownLandmarkCount => landmarks.Count;
    public IReadOnlyCollection<LandmarkConnection> Connections => connections.Values;

    private readonly struct ConnectionKey : IEquatable<ConnectionKey>
    {
        private readonly int from, to;
        public ConnectionKey(LandmarkMemoryNode a, LandmarkMemoryNode b) { from = a.Index; to = b.Index; }
        public bool Equals(ConnectionKey other) => from == other.from && to == other.to;
        public override bool Equals(object obj) => obj is ConnectionKey other && Equals(other);
        public override int GetHashCode() => unchecked(from * 397 ^ to);
    }

    public LandmarkMemoryNode Remember(Landmark landmark)
    {
        if (!landmarks.TryGetValue(landmark, out LandmarkMemoryNode node))
        {
            node = new LandmarkMemoryNode(nextNodeIndex++, LandmarkMemoryNodeKind.Landmark, landmark);
            landmarks.Add(landmark, node);
        }
        return node;
    }

    public bool TryGetConnection(LandmarkMemoryNode a, LandmarkMemoryNode b, out LandmarkConnection connection)
    {
        if (a.Index > b.Index) { LandmarkMemoryNode swap = a; a = b; b = swap; }
        if (connections.TryGetValue(new ConnectionKey(a, b), out connection) &&
            connection.From == a && connection.To == b)
            return true;
        connection = null;
        return false;
    }

    public void Clear()
    {
        landmarks.Clear();
        connections.Clear();
        destroyedLandmarks.Clear();
        destroyedConnections.Clear();
        nextNodeIndex = 1;
    }

    public void Observe(IReadOnlyList<LandmarkObservation> observations, LandmarkObservation? nestObservation,
        LandmarkObservationFrame frame, float minimumBaseline, float maximumUncertainty)
    {
        RemoveDestroyedLandmarks();
        bool reliableNest = nestObservation.HasValue && nestObservation.Value.Node == Nest &&
            nestObservation.Value.SampleSequence == frame.sampleSequence &&
            nestObservation.Value.Uncertainty <= maximumUncertainty;
        for (int i = 0; i < observations.Count; i++)
        {
            LandmarkObservation a = observations[i];
            if (a.Node == null || !Owns(a.Node) || a.SampleSequence != frame.sampleSequence ||
                a.Uncertainty > maximumUncertainty)
                continue;

            if (reliableNest)
            {
                ConnectObservations(nestObservation.Value, a, frame,
                    frame.confirmedNest ? LandmarkConnectionSource.ConfirmedNest : LandmarkConnectionSource.NestObservation,
                    minimumBaseline);
            }
            else if (!TryGetConnection(Nest, a.Node, out _))
            {
                // Tentative placement from path integration. Re-encounters alone
                // never reinforce this shared, unverified nest-relative estimate.
                float variance = a.Uncertainty * a.Uncertainty +
                    frame.navigationUncertainty * frame.navigationUncertainty + 4f;
                OfferConnection(Nest, a.Node, frame.estimatedObserverPosition + a.EstimatedVector,
                    variance, LandmarkConnectionSource.PathIntegration, frame, minimumBaseline,
                    a.SharedBearingVariance * a.EstimatedVector.sqrMagnitude);
            }

            for (int j = i + 1; j < observations.Count; j++)
            {
                LandmarkObservation b = observations[j];
                if (b.Node != null && Owns(b.Node) && b.SampleSequence == frame.sampleSequence &&
                    b.Uncertainty <= maximumUncertainty)
                    ConnectObservations(a, b, frame, LandmarkConnectionSource.SimultaneousObservation,
                        minimumBaseline);
            }
        }
    }

    private bool Owns(LandmarkMemoryNode node)
    {
        return node == Nest || (node.Landmark != null &&
            landmarks.TryGetValue(node.Landmark, out LandmarkMemoryNode known) && known == node);
    }

    private void ConnectObservations(LandmarkObservation a, LandmarkObservation b,
        LandmarkObservationFrame frame, LandmarkConnectionSource source, float minimumBaseline)
    {
        // Only vectors from the same sampling batch share a valid relative observation.
        if (a.SampleSequence != frame.sampleSequence || b.SampleSequence != frame.sampleSequence)
            return;
        Vector2 offset = b.EstimatedVector - a.EstimatedVector;
        float sharedBearingVariance = Mathf.Max(a.SharedBearingVariance, b.SharedBearingVariance);
        // Shared orientation error rotates the separation vector. It is not two
        // independent position errors that can be averaged away within this frame.
        float variance = a.MeasurementVariance + b.MeasurementVariance + sharedBearingVariance * offset.sqrMagnitude;
        OfferConnection(a.Node, b.Node, offset, variance, source, frame,
            minimumBaseline, sharedBearingVariance * offset.sqrMagnitude);
    }

    private void OfferConnection(LandmarkMemoryNode from, LandmarkMemoryNode to, Vector2 offset,
        float variance, LandmarkConnectionSource source, LandmarkObservationFrame frame,
        float minimumBaseline, float sharedOrientationVariance)
    {
        if (from == to)
            return;
        if (from.Index > to.Index)
        {
            LandmarkMemoryNode swap = from; from = to; to = swap;
            offset = -offset;
        }
        variance = Mathf.Max(0.0001f, variance);
        ConnectionKey key = new ConnectionKey(from, to);
        if (!connections.TryGetValue(key, out LandmarkConnection connection))
        {
            connection = new LandmarkConnection(from, to, offset, variance, source, frame);
            connection.SharedOrientationVariance = sharedOrientationVariance;
            connections.Add(key, connection);
            return;
        }

        if (source == LandmarkConnectionSource.PathIntegration || connection.LastSampleSequence == frame.sampleSequence)
            return;

        bool replacingTentativeAnchor = connection.Source == LandmarkConnectionSource.PathIntegration;
        if (!replacingTentativeAnchor)
        {
            foreach (LandmarkConnection.EvidenceViewpoint view in connection.Viewpoints)
            {
                float requiredBaseline = Mathf.Max(0.1f, minimumBaseline) +
                    frame.navigationUncertainty + view.uncertainty;
                if (Vector2.Distance(view.position, frame.estimatedObserverPosition) < requiredBaseline ||
                    (sharedOrientationVariance > 0f && view.orientationEpoch == frame.orientationEpoch))
                    return;
            }
        }

        float innovationSquared = (offset - connection.estimatedOffset).sqrMagnitude;
        bool disagreement = innovationSquared > 4f * (connection.Variance + variance);
        float gain = Mathf.Min(0.5f, connection.Variance / (connection.Variance + variance));
        if (disagreement)
            gain *= 0.25f;
        connection.estimatedOffset = Vector2.Lerp(connection.estimatedOffset, offset, gain);
        connection.Variance = disagreement
            ? Mathf.Max(connection.Variance, variance) + 0.25f * innovationSquared
            : (1f - gain) * (1f - gain) * connection.Variance + gain * gain * variance +
                gain * (1f - gain) * innovationSquared;
        // A new nest anchor can improve a tentative placement without providing
        // a new compass reading. Preserve that correlated part of the uncertainty.
        bool correlatedAnchorUpgrade = replacingTentativeAnchor && sharedOrientationVariance > 0f &&
            connection.SharedOrientationVariance > 0f && connection.Viewpoints[0].orientationEpoch == frame.orientationEpoch;
        if (correlatedAnchorUpgrade)
            connection.Variance = Mathf.Max(connection.Variance,
                Mathf.Min(connection.SharedOrientationVariance, sharedOrientationVariance));
        connection.SharedOrientationVariance = sharedOrientationVariance;
        connection.Source = source;
        if (!correlatedAnchorUpgrade)
            connection.independentObservations++;
        if (replacingTentativeAnchor)
            connection.Viewpoints.Clear();
        connection.RememberViewpoint(frame);
        connection.RefreshConfidence();

    }

    private void RemoveDestroyedLandmarks()
    {
        destroyedLandmarks.Clear();
        foreach (KeyValuePair<Landmark, LandmarkMemoryNode> pair in landmarks)
            if (pair.Key == null) destroyedLandmarks.Add(pair.Key);
        if (destroyedLandmarks.Count == 0)
            return;

        destroyedConnections.Clear();
        foreach (KeyValuePair<ConnectionKey, LandmarkConnection> pair in connections)
        {
            LandmarkMemoryNode a = pair.Value.From, b = pair.Value.To;
            if ((a.Kind == LandmarkMemoryNodeKind.Landmark && a.Landmark == null) ||
                (b.Kind == LandmarkMemoryNodeKind.Landmark && b.Landmark == null))
                destroyedConnections.Add(pair.Key);
        }
        foreach (ConnectionKey key in destroyedConnections) connections.Remove(key);
        foreach (Landmark landmark in destroyedLandmarks) landmarks.Remove(landmark);
    }

}
