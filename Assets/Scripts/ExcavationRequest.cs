using UnityEngine;

/// <summary>A suggested expansion front. It confers no ownership of the soil or approach.</summary>
public readonly struct ExcavationRequest
{
    public Vector2Int SoilCell { get; }
    public Vector2 Location { get; }
    public Vector2 Direction { get; }
    public Vector2 Approach { get; }
    public float Intensity { get; }

    public ExcavationRequest(Vector2Int soilCell, Vector2 location, Vector2 direction, Vector2 approach, float intensity)
    {
        SoilCell = soilCell;
        Location = location;
        Direction = direction;
        Approach = approach;
        Intensity = intensity;
    }
}
