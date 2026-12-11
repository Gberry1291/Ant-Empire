using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(QueenAnt)), CanEditMultipleObjects]
public sealed class QueenAntEditor : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        if (targets.Length != 1) return;
        var queen = (QueenAnt)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Living Space Assessment", EditorStyles.boldLabel);
        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Place the full footprint inside an excavated area under an underground WorldLayer. Assessment runs in Play Mode.", MessageType.Info);
            return;
        }

        EditorGUILayout.LabelField("Status", queen.Status);
        EditorGUILayout.LabelField("Assessed area", $"{queen.AssessedArea:F2} square units");
        EditorGUILayout.LabelField("Excavated area", $"{queen.ExcavatedArea:F2} square units");
        EditorGUILayout.LabelField("Solid soil", $"{queen.SolidArea:F2} square units");
        EditorGUILayout.LabelField("Accessible area", $"{queen.AccessibleArea:F2} square units ({queen.AccessibleSpacePercentage:F1}%)");
        EditorGUILayout.LabelField("Directional availability", $"{queen.DirectionalSpaceAvailability:P0}");
        EditorGUILayout.LabelField("Clearance N / NE / E / SE",
            $"{queen.GetDirectionalClearance(2):F2} / {queen.GetDirectionalClearance(1):F2} / {queen.GetDirectionalClearance(0):F2} / {queen.GetDirectionalClearance(7):F2}");
        EditorGUILayout.LabelField("Clearance S / SW / W / NW",
            $"{queen.GetDirectionalClearance(6):F2} / {queen.GetDirectionalClearance(5):F2} / {queen.GetDirectionalClearance(4):F2} / {queen.GetDirectionalClearance(3):F2}");
        EditorGUILayout.LabelField("Space satisfaction", $"{queen.SpaceSatisfaction:P0}");
        EditorGUILayout.LabelField("Excavation demand", $"{queen.ExcavationDemand:P0}");
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Excavation Request", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Active", queen.Request.HasValue ? "Yes" : "No");
        if (queen.Request is not ExcavationRequest request) return;
        EditorGUILayout.LabelField("Soil cell", request.SoilCell.ToString());
        EditorGUILayout.LabelField("Requested location", request.Location.ToString("F2"));
        EditorGUILayout.LabelField("Accessible approach", request.Approach.ToString("F2"));
        EditorGUILayout.LabelField("Preferred direction", request.Direction.ToString("F2"));
    }
}
