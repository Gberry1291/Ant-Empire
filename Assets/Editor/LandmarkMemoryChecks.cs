using System;
using UnityEditor;
using UnityEngine;

/// <summary>Deterministic fixtures using the production observation/graph APIs; no scene changes.</summary>
public static class LandmarkMemoryChecks
{
    [MenuItem("Tools/Ant Empire/Run Landmark Memory Checks")]
    public static void Run()
    {
        GameObject treeObject = new GameObject("Memory check tree");
        GameObject rockObject = new GameObject("Memory check rock");
        GameObject isolatedObject = new GameObject("Memory check isolated");
        try
        {
            var memory = new AntLandmarkMemory();
            // Reverse insertion order exercises negated canonical edge offsets.
            var rock = memory.Remember(rockObject.AddComponent<Landmark>());
            var tree = memory.Remember(treeObject.AddComponent<Landmark>());
            var isolated = memory.Remember(isolatedObject.AddComponent<Landmark>());
            var frame = new LandmarkObservationFrame { sampleSequence = 1, navigationUncertainty = 10f };
            memory.Observe(new[] { Reading(tree, new Vector2(-30, 20), 1) },
                Reading(memory.Nest, Vector2.zero, 1), frame, 2f, 3f);
            var map = new LandmarkMapSnapshot();
            map.Rebuild(memory);
            Require(map.TryGetPlacement(tree, out var first) && Near(first.Position, new Vector2(-30, 20)), "A: nest-tree position");
            frame.sampleSequence = 2;
            memory.Observe(new[] { Reading(tree, new Vector2(1, 2), 2), Reading(rock, new Vector2(6, -43), 2) },
                null, frame, 2f, 3f);
            Require(memory.TryGetConnection(memory.Nest, rock, out var direct), "C: competing direct route exists");
            map.Rebuild(memory);
            Require(map.TryGetPlacement(rock, out var placement) && Near(placement.Position, new Vector2(-25, -25)), "B/C: two-edge offset and reliable route");
            Require(placement.Previous == tree && placement.Uncertainty < direct.Uncertainty, "C: uncertainty beats hop count");
            Require(!map.TryGetPlacement(isolated, out _), "D: isolated landmark stays unanchored");
            Require(map.TryEstimateHome(new[] { Reading(rock, new Vector2(-28, -29), 3) }, 3, 3f, out var home)
                && Near(home.Vector, new Vector2(-3, -4)), "E: home vector convention");
            Require(!map.TryEstimateHome(Array.Empty<LandmarkObservation>(), 3, 3f, out _), "E: no observation unavailable");
            Require(!map.TryEstimateHome(new[] { Reading(rock, Vector2.one, 2) }, 3, 3f, out _), "E: stale batch unavailable");
            Require(!map.TryEstimateHome(new[] { Reading(isolated, Vector2.one, 3) }, 3, 3f, out _), "D/E: unanchored observation unavailable");
            treeObject.transform.position = new Vector3(900, 900);
            rockObject.transform.position = new Vector3(-900, -900);
            map.Rebuild(memory);
            Require(map.TryGetPlacement(rock, out var moved) && Near(moved.Position, placement.Position), "Actual transforms cannot affect reconstruction");
            var otherMemory = new AntLandmarkMemory();
            otherMemory.Remember(tree.Landmark);
            map.Rebuild(otherMemory);
            Require(map.AnchoredLandmarkCount == 0 && !map.TryGetPlacement(tree, out _), "F: personal networks remain independent");
            Debug.Log("Landmark memory checks passed: A-F inference fixtures, reverse offsets, stale observations, and actual-position isolation. Scene selection and gameplay require Play Mode checks.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(treeObject);
            UnityEngine.Object.DestroyImmediate(rockObject);
            UnityEngine.Object.DestroyImmediate(isolatedObject);
        }
    }

    private static LandmarkObservation Reading(LandmarkMemoryNode node, Vector2 vector, int sequence)
        => new LandmarkObservation(node, vector, 0.01f, 0f, sequence);
    private static bool Near(Vector2 a, Vector2 b) => (a - b).sqrMagnitude < 0.00001f;
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Landmark check failed: " + message);
    }
}
