using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WorldPortalEndpoint))]
public sealed class PortalEditor : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var p = (WorldPortalEndpoint)target;
        var other = p.ConnectedEndpoint;
        if (other == null || p.Layer == null || other.Layer == null) return;
        EditorGUILayout.HelpBox(
            $"{p.Layer.DisplayName} {p.Center} to {other.Layer.DisplayName} {other.Center}\n" +
            $"Departing {p.Departures}    Reserved here {p.Reservations}\n" +
            $"Completed outbound {p.Completed}    Inbound {other.Completed}\n" +
            $"Blocked outbound attempts {p.Blocked}", MessageType.Info);
    }
}

[CustomEditor(typeof(AntExcavation)), CanEditMultipleObjects]
public sealed class AntExcavationEditor : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        if (targets.Length != 1) return;

        var excavation = (AntExcavation)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Excavation Diagnostic Summary", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Digging status", excavation.DiggingStatus);
        EditorGUILayout.LabelField("Excavation behavior", excavation.QueenChamber ? "Queen Chamber" : "Tunnel");
        EditorGUILayout.LabelField("Reserved soil", excavation.HasDiggingTarget ? excavation.TargetCell.ToString() : "None");
        if (excavation.QueenChamber)
        {
            var queen = excavation.AssociatedQueen;
            EditorGUILayout.ObjectField("Associated queen", queen, typeof(QueenAnt), true);
            EditorGUILayout.LabelField("Queen demand", queen ? queen.ExcavationDemand.ToString("P2") : "Unavailable");
            EditorGUILayout.LabelField("Chamber phase", excavation.ChamberPhase);
            EditorGUILayout.LabelField("Distance from queen", excavation.QueenDistance.ToString("F2"));
            EditorGUILayout.LabelField("Within reference proximity", excavation.AtQueenReference.ToString());
            EditorGUILayout.LabelField("Exploration direction", excavation.ExplorationDirection.ToString("F3"));
            EditorGUILayout.LabelField("Exploring border", excavation.BorderExploring.ToString());
            EditorGUILayout.LabelField("Follow direction", excavation.BorderDirection);
            EditorGUILayout.LabelField("Border distance traveled", excavation.BorderDistance.ToString("F2"));
            EditorGUILayout.LabelField("Border distance remaining", excavation.BorderRemaining.ToString("F2"));
            EditorGUILayout.LabelField("Last exploration restart", excavation.LastExplorationRestart);
            EditorGUILayout.LabelField("Chamber status", excavation.ChamberStatus);
        }
        else
        {
            EditorGUILayout.LabelField("Joined existing effort", excavation.JoinedExistingEffort.ToString());
            EditorGUILayout.LabelField("Effort ID", excavation.ExcavationEffortId?.ToString() ?? "None");
            EditorGUILayout.LabelField("Established direction", excavation.ExcavationEffortId.HasValue
                ? excavation.ExcavationEffortDirection.ToString("F3") : "None");
        }
        EditorGUILayout.LabelField("Last rejection", excavation.LastExcavationRejection.ToString());
        EditorGUILayout.LabelField("Suspected stall duration", $"{excavation.SuspectedStallDuration:F2} s");
        EditorGUILayout.LabelField("Detected stalls", excavation.TotalDetectedExcavationStalls.ToString());
        EditorGUILayout.LabelField("Last classification", excavation.LastStallClassification);
    }
}

/// <summary>Selected-ant diagnostics only; excluded from player builds.</summary>
[CustomEditor(typeof(AntMovement))]
public sealed class AntMovementEditor : Editor
{
    private readonly LandmarkMapSnapshot map = new LandmarkMapSnapshot();
    private double nextRefresh;
    private bool showActual = true, showPI = true, showLandmark = true;
    private bool showSettings;
    private float mediumConfidence = 0.25f, highConfidence = 0.65f;
    private float vectorScale = 1f;
    private AntMovement Ant => (AntMovement)target;
    private bool Selected => Selection.activeGameObject == Ant.gameObject;

    private void OnEnable() => EditorApplication.update += Tick;
    private void OnDisable() => EditorApplication.update -= Tick;
    private void Tick()
    {
        if (!Application.isPlaying || target == null || !Selected || EditorApplication.timeSinceStartup < nextRefresh) return;
        nextRefresh = EditorApplication.timeSinceStartup + 0.1;
        map.Rebuild(Ant.LandmarkMemory);
        Repaint();
        SceneView.RepaintAll();
    }

    public override void OnInspectorGUI()
    {
        if (Application.isPlaying) EditorGUILayout.HelpBox(Ant.PortalStatus, MessageType.Info);
        showSettings = EditorGUILayout.Foldout(showSettings, "Ant simulation settings", true);
        if (showSettings) DrawDefaultInspector();
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("ANT LANDMARK MEMORY", EditorStyles.boldLabel);
        showActual = EditorGUILayout.Toggle("Show Actual Landmark Positions", showActual);
        showPI = EditorGUILayout.Toggle("Show Path Integration Vector", showPI);
        showLandmark = EditorGUILayout.Toggle("Show Landmark Home Vector", showLandmark);
        vectorScale = Mathf.Max(0.01f, EditorGUILayout.FloatField("Both vector display scale", vectorScale));
        mediumConfidence = EditorGUILayout.Slider("Yellow confidence threshold", mediumConfidence, 0f, 1f);
        highConfidence = EditorGUILayout.Slider("Green confidence threshold", highConfidence, mediumConfidence, 1f);
        if (!Application.isPlaying || !Selected)
        {
            EditorGUILayout.HelpBox("Select this ant in the Hierarchy during Play Mode. Enable Scene view Gizmos to see its map.", MessageType.Info);
            return;
        }
        EditorGUILayout.LabelField("EXPLORATION STATUS", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(Ant.ExplorationStatus, MessageType.None);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("NAVIGATION STATUS", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(Ant.NavigationStatus, MessageType.None);
        if (Ant.TryGetComponent<AntExcavation>(out var excavation)) EditorGUILayout.HelpBox(excavation.ExcavationDiagnosticStatus, MessageType.None);
        EditorGUILayout.HelpBox(Ant.VisualNavigationStatus, MessageType.None);
        EditorGUILayout.HelpBox(Ant.ActiveSensingStatus, MessageType.None);
        EditorGUILayout.HelpBox(Ant.TrafficStatus, MessageType.None);
        if (Ant.TrySenseQueen(out var queen))
            EditorGUILayout.LabelField("Queen scent", $"{queen.Queen.name} ({queen.PresenceStrength:P0} presence, {queen.ExcavationDemand:P0} demand)");
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("FOOD TRAIL DETECTION", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(Ant.FoodTrailDetectionStatus, MessageType.None);
        EditorGUILayout.HelpBox(Ant.FoodTrailFollowingStatus, MessageType.None);
        EditorGUILayout.Space();
        AntLandmarkMemory memory = Ant.LandmarkMemory;
        EditorGUILayout.LabelField($"Known landmarks: {memory.KnownLandmarkCount}    Connections: {memory.Connections.Count}");
        EditorGUILayout.LabelField($"Nest-connected: {map.AnchoredLandmarkCount}    Unanchored: {memory.KnownLandmarkCount - map.AnchoredLandmarkCount}");
        EditorGUILayout.LabelField("LANDMARKS (nest-relative XY)", EditorStyles.boldLabel);
        foreach (LandmarkMemoryNode node in memory.Landmarks)
        {
            EditorGUILayout.LabelField(node.Label, EditorStyles.boldLabel);
            if (!map.TryGetPlacement(node, out var placement))
            {
                EditorGUILayout.LabelField("Unanchored", EditorStyles.miniLabel);
                continue;
            }
            EditorGUILayout.LabelField($"Estimated: {placement.Position.ToString("F2")}");
            EditorGUILayout.LabelField($"Route confidence: {placement.Confidence:F2}    Uncertainty: {placement.Uncertainty:F2}");
            EditorGUILayout.LabelField($"Via: {placement.Previous.Label}", EditorStyles.miniLabel);
            if (showActual && node.Landmark != null)
            {
                Vector2 actual = (Vector2)node.Landmark.transform.position - Ant.DiagnosticNestPosition;
                EditorGUILayout.LabelField($"Actual: {actual.ToString("F2")}    Error: {Vector2.Distance(actual, placement.Position):F2}");
            }
        }
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("CONNECTIONS", EditorStyles.boldLabel);
        foreach (LandmarkConnection edge in memory.Connections)
        {
            bool anchored = map.TryGetPlacement(edge.From, out _) && map.TryGetPlacement(edge.To, out _);
            EditorGUILayout.LabelField($"{edge.From.Label} -> {edge.To.Label}{(anchored ? "" : " (unanchored)")}", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Offset: {edge.estimatedOffset.ToString("F2")}    Confidence: {edge.confidence:F2}");
            EditorGUILayout.LabelField($"Uncertainty: {edge.Uncertainty:F2}    Independent observations: {edge.independentObservations}");
            EditorGUILayout.LabelField($"Source: {edge.Source}", EditorStyles.miniLabel);
        }
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("NAVIGATION COMPARISON", EditorStyles.boldLabel);
        Vector2 actualHome = Ant.DiagnosticNestPosition - (Vector2)Ant.transform.position;
        Comparison("Path Integration", Ant.PathIntegrationHomeVector, actualHome);
        if (Ant.TryGetLandmarkHomeEstimate(map, out var estimate))
        {
            Comparison("Landmark Network", estimate.Vector, actualHome);
            EditorGUILayout.LabelField($"Observed: {estimate.ObservedLandmark.Label}    Uncertainty: {estimate.Uncertainty:F2}");
        }
        else EditorGUILayout.LabelField("Landmark home estimate unavailable");
    }

    private static void Comparison(string label, Vector2 estimate, Vector2 actual)
    {
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
        string angle = estimate.sqrMagnitude > 0.000001f && actual.sqrMagnitude > 0.000001f
            ? $"{Vector2.Angle(estimate, actual):F1} degrees" : "N/A";
        EditorGUILayout.LabelField($"Angular error: {angle}    Endpoint error: {Vector2.Distance(estimate, actual):F2} units");
    }

    private Color ConfidenceColor(float confidence) => confidence >= highConfidence ? Color.green
        : confidence >= mediumConfidence ? Color.yellow : Color.red;

    private void OnSceneGUI()
    {
        if (!Application.isPlaying || !Selected) return;
        Color saved = Handles.color;
        try
        {
            Vector3 nest = Ant.DiagnosticNestPosition;
            Handles.color = Color.white;
            Marker(nest, "Nest (map origin)", true);
            Marker(Ant.transform.position, "Ant", false);
            foreach (LandmarkConnection edge in Ant.LandmarkMemory.Connections)
                if (map.TryGetPlacement(edge.From, out var from) && map.TryGetPlacement(edge.To, out var to))
                {
                    Handles.color = ConfidenceColor(edge.confidence);
                    Handles.DrawLine(nest + (Vector3)from.Position, nest + (Vector3)to.Position);
                }
            foreach (LandmarkMemoryNode node in Ant.LandmarkMemory.Landmarks)
            {
                if (!map.TryGetPlacement(node, out var placement)) continue;
                Vector3 remembered = nest + (Vector3)placement.Position;
                Handles.color = ConfidenceColor(placement.Confidence);
                Marker(remembered, $"{node.Label}\nRoute confidence: {placement.Confidence:F2}\nUncertainty: {placement.Uncertainty:F2}", true);
                if (!showActual || node.Landmark == null) continue;
                Vector3 actual = node.Landmark.transform.position;
                actual.z = nest.z;
                Handles.color = new Color(0.7f, 0.5f, 1f);
                Marker(actual, $"Actual {node.Label}\nError: {Vector2.Distance(remembered, actual):F2}", false);
                Handles.DrawDottedLine(remembered, actual, 3f);
            }
            if (showPI) Arrow(Ant.PathIntegrationHomeVector, new Color(1f, 0.5f, 0f), "Path Integration Home Vector");
            if (showLandmark && Ant.TryGetLandmarkHomeEstimate(map, out var estimate))
                Arrow(estimate.Vector, Color.cyan, "Landmark Home Vector");
        }
        finally { Handles.color = saved; }
    }

    private static void Marker(Vector3 position, string label, bool filled)
    {
        float radius = HandleUtility.GetHandleSize(position) * (filled ? 0.055f : 0.035f);
        if (filled) Handles.DrawSolidDisc(position, Vector3.forward, radius);
        else Handles.DrawWireDisc(position, Vector3.forward, radius);
        Handles.Label(position + Vector3.up * radius, label);
    }

    private void Arrow(Vector2 vector, Color color, string label)
    {
        Vector3 start = Ant.transform.position;
        Vector3 end = start + (Vector3)(vector * vectorScale);
        Handles.color = color;
        Handles.DrawLine(start, end);
        if (vector.sqrMagnitude > 0.000001f)
        {
            Vector3 direction = ((Vector3)vector).normalized;
            Vector3 side = Vector3.Cross(direction, Vector3.forward);
            float size = Mathf.Min(HandleUtility.GetHandleSize(end) * 0.18f, vector.magnitude * vectorScale * 0.3f);
            Handles.DrawLine(end, end - direction * size + side * size * 0.45f);
            Handles.DrawLine(end, end - direction * size - side * size * 0.45f);
        }
        Handles.Label(end, label);
    }
}
