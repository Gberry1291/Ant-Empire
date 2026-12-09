using UnityEngine;

public sealed partial class AntExcavation
{
    private bool TrySelectLocalTarget(bool forwardOnly, out Vector2 reservedContact)
    {
        reservedContact = default;
        Vector2 position = movement.ExcavationPosition;
        Vector2Int current = terrain.WorldToCell(position);
        if (!terrain.IsExcavated(current) || !movement.ExcavationWorkPositionReachable(position)) return false;

        float reach = movement.ExcavationRadius + diggingInteractionDistance;
        Vector2 extent = Vector2.one * reach;
        Vector2Int min = terrain.WorldToCell(position - extent);
        Vector2Int max = terrain.WorldToCell(position + extent);
        Vector2Int choice = default, openChoice = default;
        Vector2 contact = default;
        float bestDistance = float.PositiveInfinity;
        bool bestForward = false;
        for (int y = min.y; y <= max.y; y++)
        for (int x = min.x; x <= max.x; x++)
        {
            var cell = new Vector2Int(x, y);
            if (!terrain.IsSolid(cell) || terrain.Data.IsProtected(x, y) ||
                terrain.Data.ReservationOwner(x, y) != null) continue;

            int count = terrain.Data.GetNeighbors(x, y, neighbors);
            for (int i = 0; i < count; i++)
            {
                var open = new Vector2Int(neighbors[i].X, neighbors[i].Y);
                if (!TryExposedFace(cell, open, position, out Vector2 face)) continue;
                Vector2 towardSoil = new Vector2(cell.x - open.x, cell.y - open.y);
                bool forward = effort == null || Vector2.Dot(towardSoil, effort.Direction) >= .5f;
                float distance = (face - position).sqrMagnitude;
                if ((forwardOnly && !forward) || (bestForward && !forward) ||
                    (bestForward == forward && distance >= bestDistance)) continue;

                choice = cell;
                openChoice = open;
                contact = face;
                bestForward = forward;
                bestDistance = distance;
            }
        }

        if (float.IsPositiveInfinity(bestDistance)) return false;
        // The selection and reservation execute synchronously on Unity's main thread.
        // A failed reservation is naturally skipped when the next local scan reads ownership.
        if (!terrain.Data.TryReserve(choice.x, choice.y, this)) return false;

        reservedContact = contact;
        target = choice;
        exposedCell = openChoice;
        targetTerrain = terrain;
        hasTarget = true;
        targetTerrain.Data.CellChanged += TargetChanged;
        selectionReason = effort == null ? "First committed face" : bestForward ? "Forward face" : "Lateral face";
        if (effort == null)
        {
            localFrontier = position;
            var created = new ExcavationEffort(terrain, position, contact - position);
            terrain.MarkExcavation(created, position);
            SetExcavationEffort(created, false, seekIndependentEffort
                ? "Created an independent effort after participation patience expired"
                : "Created from the first reserved face");
            seekIndependentEffort = false;
        }

        EndLateralCommitment("immediately accessible excavation work found");
        ResetFrontSearch("Working space found");
        Report($"Immediately accessible soil {target} reserved from {position:F3}; {selectionReason}");
        return true;
    }

    private bool TryExposedFace(Vector2Int cell, Vector2Int open, Vector2 position, out Vector2 face)
    {
        face = default;
        if (!terrain.IsSolid(cell) || terrain.Data.IsProtected(cell.x, cell.y) || !terrain.IsExcavated(open))
            return false;

        Vector2 normal = new Vector2(open.x - cell.x, open.y - cell.y);
        Vector2 tangent = new Vector2(-normal.y, normal.x);
        float half = terrain.CellSize * .5f;
        Vector2 middle = (Vector2)terrain.CellToWorldCenter(cell) + normal * half;
        float lateral = Mathf.Clamp(Vector2.Dot(position - middle, tangent), -half + .0001f, half - .0001f);
        face = middle + tangent * lateral;
        float radius = movement.ExcavationRadius;
        float reach = radius + diggingInteractionDistance;
        return Vector2.Dot(position - face, normal) >= radius - .001f &&
            (face - position).sqrMagnitude <= reach * reach &&
            movement.ExcavationInteractionClear(position, face);
    }
}

