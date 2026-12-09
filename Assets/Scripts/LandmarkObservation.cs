using UnityEngine;

/// <summary>
/// A noisy vector to a consistent feature (the landmark transform), never its
/// collider's moving nearest point. Long objects may later need multiple features.
/// Vectors use the same imperfect directional reference as movement estimation.
/// </summary>
public readonly struct LandmarkObservation
{
    public LandmarkMemoryNode Node { get; }
    public Landmark Landmark => Node.Landmark;
    public Vector2 EstimatedVector { get; }
    public float MeasurementVariance { get; }
    public float SharedBearingVariance { get; }
    public int SampleSequence { get; }
    public float Uncertainty => Mathf.Sqrt(MeasurementVariance + SharedBearingVariance * EstimatedVector.sqrMagnitude);

    public LandmarkObservation(LandmarkMemoryNode node, Vector2 estimatedVector,
        float measurementVariance, float sharedBearingVariance, int sampleSequence)
    {
        Node = node;
        EstimatedVector = estimatedVector;
        MeasurementVariance = Mathf.Max(0.0001f, measurementVariance);
        SharedBearingVariance = Mathf.Max(0f, sharedBearingVariance);
        SampleSequence = sampleSequence;
    }
}

public struct LandmarkObservationFrame
{
    public int sampleSequence;
    public int journey;
    public int orientationEpoch;
    public Vector2 estimatedObserverPosition;
    public float navigationUncertainty;
    public bool confirmedNest;
}
