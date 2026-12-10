using System;
using System.Text;
using UnityEngine;

public sealed partial class AntExcavation
{
    [Header("Excavation Stall Diagnostics")]
    [SerializeField] private bool logExcavationStalls;
    [SerializeField, Min(.1f)] private float stallDetectionDuration = 2f;
    [SerializeField, Min(.1f)] private float stallHistoryDuration = 5f;
    [SerializeField, Min(.1f)] private float stallRepeatCooldown = 10f;

    public float SuspectedStallDuration => logExcavationStalls ? stall?.Duration ?? 0f : 0f;
    public int TotalDetectedExcavationStalls { get; private set; }
    public string LastStallClassification { get; private set; } = "None";
    public ExcavationRejectionReason LastExcavationRejection { get; private set; }

    [Flags]
    private enum ProbeResult { Unavailable = 0, Clear = 1, Terrain = 2, Ant = 4, Other = 8 }
    private enum StallEvent { Stage, Search, FullProbe, TinyProbe, Rejections, Reserved, ReservationFailed, Released,
        HeadingReversed, RotationReversed, IntentionChanged, Stance, LateralRejected, SelectedStepRejected, Traffic,
        LateralCommitmentStarted, LateralCommitmentCompleted, LateralCommitmentEnded }
    private enum SearchKind { Waiting, Forward, Lateral }
    private struct StallHistoryEntry
    {
        public StallEvent Kind;
        public int Value, Count;
        public Vector2Int Cell;
        public string Detail;
        public float First, Last;
    }

    private sealed class StallObservation
    {
        public readonly StallHistoryEntry[] History = new StallHistoryEntry[256];
        public readonly int[] Rejections = new int[(int)ExcavationRejectionReason.ReservationLost + 1];
        public int Head, Count;
        public int Candidates, AccessibleFaces, Reserved, ReservationFailures, Released, SameCell, StanceLosses;
        public int HeadingReversals, RotationReversals, IntentionChanges, SearchTransitions, MovementAttempts;
        public int ReportedEvidence;
        public bool Reported, Active, NearWall, PeerBlocked, FaceKnown, HadRelease, TrafficInvolved;
        public float Clock, Duration, Traveled, LastReport, DeltaTime, BestAlignment;
        public Vector2 Origin, Before, PreviousPosition, PreviousHeading, HeadingAnchor, PreviousIntention, Executed, Face, FacePosition;
        public Vector2Int FaceCell, LastReleasedCell;
        public float FaceClearance, Alignment, FaceProgress;
        public int TurnSign, StepRejections;
        public bool FaceOwned;
        public bool? StanceValid;
        public ExcavationRejectionReason CurrentStanceRejection;
        public int? NearbyAnts;
        public ProbeResult FullProbe, TinyProbe;
        public ExcavationWorkStage? Stage;
        public SearchKind? Search, LastMovingSearch;
        public string LastRelease, TrafficMode;
    }

    private StallObservation stall;

    private static float DiagnosticSeconds(float value, float fallback) =>
        value >= .1f && !float.IsInfinity(value) ? value : fallback;

    private void BeginStallStep(float deltaTime)
    {
        stall ??= new StallObservation();
        stall.Clock += deltaTime;
        stall.DeltaTime = deltaTime;
        stall.Before = movement.ExcavationPosition;
        stall.StepRejections = 0;
        if (!stall.Active)
        {
            stall.Active = true;
            stall.Origin = stall.PreviousPosition = stall.Before;
            stall.PreviousHeading = stall.HeadingAnchor = movement.ExcavationCurrentHeading;
            stall.BestAlignment = -2f;
        }
    }

    private void EndStallObservation()
    {
        if (stall == null || (!stall.Active && stall.Count == 0)) return;
        ResetStallEpisode();
        stall.Count = stall.Head = 0;
        stall.Stage = null;
        stall.Search = null;
        stall.TrafficMode = null;
    }

    private void ResetStallEpisode()
    {
        stall.Active = stall.Reported = stall.NearWall = stall.PeerBlocked = stall.TrafficInvolved = false;
        stall.FaceKnown = stall.HadRelease = false;
        stall.StanceValid = null;
        stall.CurrentStanceRejection = ExcavationRejectionReason.None;
        stall.NearbyAnts = null;
        stall.FullProbe = stall.TinyProbe = ProbeResult.Unavailable;
        stall.LastMovingSearch = null;
        stall.LastRelease = null;
        stall.Duration = stall.Traveled = 0f;
        stall.Candidates = stall.AccessibleFaces = stall.Reserved = stall.ReservationFailures = stall.Released = stall.SameCell = stall.StanceLosses = 0;
        stall.HeadingReversals = stall.RotationReversals = stall.IntentionChanges = stall.SearchTransitions = stall.MovementAttempts = stall.TurnSign = 0;
        stall.PreviousIntention = Vector2.zero;
        Array.Clear(stall.Rejections, 0, stall.Rejections.Length);
    }

    private void StallHistory(StallEvent kind, int value = 0, Vector2Int cell = default, string detail = null)
    {
        int previous = (stall.Head + stall.History.Length - 1) % stall.History.Length;
        ref StallHistoryEntry entry = ref stall.History[previous];
        if (stall.Count > 0 && entry.Kind == kind && entry.Value == value && entry.Cell == cell && entry.Detail == detail &&
            stall.Clock - entry.Last <= .5f)
        {
            entry.Last = stall.Clock;
            entry.Count++;
            return;
        }
        stall.History[stall.Head] = new StallHistoryEntry
        {
            Kind = kind, Value = value, Cell = cell, Detail = detail, Count = 1, First = stall.Clock, Last = stall.Clock
        };
        stall.Head = (stall.Head + 1) % stall.History.Length;
        stall.Count = Mathf.Min(stall.Count + 1, stall.History.Length);
    }

    private bool RejectExcavation(ExcavationRejectionReason reason)
    {
        LastExcavationRejection = reason;
        if (stall != null)
        {
            stall.Rejections[(int)reason]++;
            stall.StepRejections |= 1 << (int)reason;
        }
        return false;
    }

    private bool CheckCurrentWorkingStance(Vector2 position)
    {
        bool valid = movement.ExcavationWorkPositionReachable(position);
        RecordWorkingStance(valid ? ExcavationRejectionReason.None : movement.ExcavationStanceRejection);
        return valid;
    }

    private void RecordWorkingStance(ExcavationRejectionReason reason)
    {
        bool valid = reason == ExcavationRejectionReason.None;
        if (!valid) RejectExcavation(reason);
        if (stall == null) return;
        if (stall.StanceValid != valid) StallHistory(StallEvent.Stance, (int)reason);
        if (stall.StanceValid == true && !valid) stall.StanceLosses++;
        stall.StanceValid = valid;
        stall.CurrentStanceRejection = reason;
        stall.PeerBlocked = reason == ExcavationRejectionReason.OtherAntBlocking ||
            reason == ExcavationRejectionReason.NearbyAntBufferFull;
        stall.NearWall |= reason == ExcavationRejectionReason.CurrentFootprintBlocked ||
            reason == ExcavationRejectionReason.WorkingPositionBlocked ||
            reason == ExcavationRejectionReason.CurrentCellNotExcavated;
    }

    private void RecordReservation(Vector2Int cell, bool success)
    {
        if (success)
        {
            stall.Reserved++;
            if (stall.HadRelease && stall.LastReleasedCell == cell) stall.SameCell++;
        }
        else stall.ReservationFailures++;
        StallHistory(success ? StallEvent.Reserved : StallEvent.ReservationFailed, cell: cell);
    }

    private void RecordStallRelease(string reason)
    {
        if (stall == null) return;
        stall.Released++;
        stall.HadRelease = true;
        stall.LastReleasedCell = target;
        stall.LastRelease = reason;
        if (stall.FaceKnown && stall.FaceCell == target)
            stall.FaceOwned = false;
        if (reason == "Reservation lost") RejectExcavation(ExcavationRejectionReason.ReservationLost);
        StallHistory(StallEvent.Released, cell: target, detail: reason);
        if (!carryingDirt) RecordStallStage(ExcavationWorkStage.SeekingSoil);
    }

    private void RecordStallFace(Vector2Int cell, Vector2Int open, Vector2 position, Vector2 face)
    {
        stall.FaceKnown = true;
        stall.FaceCell = cell;
        stall.Face = face;
        stall.FacePosition = position;
        stall.FaceClearance = Vector2.Dot(position - face, (Vector2)(open - cell));
        stall.Alignment = Vector2.Dot(movement.ExcavationCurrentHeading, (face - position).normalized);
        stall.FaceOwned = true;
        stall.FaceProgress = targetTerrain.Data.TryGetCell(cell.x, cell.y, out var soil)
            ? soil.ExcavationProgress / soil.RequiredExcavationWork : float.NaN;
    }

    private static ProbeResult GetProbeResult(bool clear, bool terrainBlocked, bool antBlocked)
    {
        if (clear) return ProbeResult.Clear;
        if (!terrainBlocked && !antBlocked) return ProbeResult.Other;
        return (terrainBlocked ? ProbeResult.Terrain : 0) | (antBlocked ? ProbeResult.Ant : 0);
    }

    private void RecordForwardProbe(ProbeResult full, ProbeResult tiny)
    {
        if (stall.FullProbe != full) StallHistory(StallEvent.FullProbe, (int)full);
        if (stall.TinyProbe != tiny) StallHistory(StallEvent.TinyProbe, (int)tiny);
        stall.FullProbe = full;
        stall.TinyProbe = tiny;
        stall.NearWall |= ((full | tiny) & ProbeResult.Terrain) != 0;
    }

    internal void ObserveExcavationSearchStance(ExcavationRejectionReason reason)
    {
        if (stall == null || !stall.Active || reason == ExcavationRejectionReason.None) return;
        RejectExcavation(reason);
        stall.NearWall |= reason == ExcavationRejectionReason.CurrentFootprintBlocked ||
            reason == ExcavationRejectionReason.WorkingPositionBlocked ||
            reason == ExcavationRejectionReason.ApproachSweepBlocked;
    }

    internal void ObserveExcavationPeerQuery(int? count)
    {
        if (stall == null || !stall.Active) return;
        stall.NearbyAnts = count;
        if (!count.HasValue) RejectExcavation(ExcavationRejectionReason.NearbyAntBufferFull);
    }

    private void RecordStallStage(ExcavationWorkStage stage)
    {
        if (stall.Stage != stage)
        {
            StallHistory(StallEvent.Stage, (int)stage);
            stall.Stage = stage;
        }
    }

    private void ObserveStallStep(bool excavating)
    {
        RecordStallStage(hasTarget ? workStage : ExcavationWorkStage.SeekingSoil);
        if (excavating)
        {
            ResetStallEpisode();
            return;
        }

        bool antObstruction = stall.PeerBlocked || (stall.FullProbe & ProbeResult.Ant) != 0;
        // Committed retreats are deliberate. A peer-only queue has no evidence of local wall interference.
        bool invalidTerrain = stall.Rejections[(int)ExcavationRejectionReason.CurrentFootprintBlocked] > 0 ||
            stall.Rejections[(int)ExcavationRejectionReason.CurrentCellNotExcavated] > 0 ||
            stall.CurrentStanceRejection == ExcavationRejectionReason.WorkingPositionBlocked;
        bool ordinaryQueue = !hasTarget && stall.Released == 0 && !invalidTerrain &&
            (antObstruction || movement.ExcavationWaitingForPeer) &&
            (!stall.NearWall || (!hasFrontWaypoint && stall.RotationReversals < 2 && stall.SearchTransitions < 2));
        if (movement.ExcavationCommittedRetreat || ordinaryQueue)
        {
            ResetStallEpisode();
            return;
        }

        string traffic = movement.ExcavationTrafficMode;
        if (stall.TrafficMode != traffic)
        {
            StallHistory(StallEvent.Traffic, detail: traffic);
            stall.TrafficMode = traffic;
        }
        stall.TrafficInvolved |= movement.ExcavationTrafficActive || antObstruction;
        if (stall.StepRejections != 0) StallHistory(StallEvent.Rejections, stall.StepRejections);

        Vector2 position = movement.ExcavationPosition;
        stall.Executed = position - stall.Before;
        stall.Traveled += Vector2.Distance(stall.PreviousPosition, stall.Before) + stall.Executed.magnitude;
        stall.PreviousPosition = position;
        Vector2 intention = movement.ExcavationIntendedDirection;
        if ((hasFrontWaypoint || hasTarget || movement.ExcavationTrafficActive) && intention != Vector2.zero)
            stall.MovementAttempts++;
        if (intention != Vector2.zero)
        {
            if (stall.PreviousIntention != Vector2.zero && Vector2.Dot(stall.PreviousIntention, intention) < .5f)
            {
                stall.IntentionChanges++;
                StallHistory(StallEvent.IntentionChanged);
            }
            stall.PreviousIntention = intention;
        }
        Vector2 heading = movement.ExcavationCurrentHeading;
        if (Vector2.Dot(stall.HeadingAnchor, heading) < -.25f)
        {
            stall.HeadingReversals++;
            StallHistory(StallEvent.HeadingReversed);
            stall.HeadingAnchor = heading;
        }
        float rotation = Vector2.SignedAngle(stall.PreviousHeading, heading);
        if (Mathf.Abs(rotation) >= .5f)
        {
            int sign = rotation > 0 ? 1 : -1;
            if (stall.TurnSign != 0 && stall.TurnSign != sign)
            {
                stall.RotationReversals++;
                StallHistory(StallEvent.RotationReversed);
            }
            stall.TurnSign = sign;
        }
        stall.PreviousHeading = heading;

        var search = !hasFrontWaypoint ? SearchKind.Waiting : frontWaypointLateral ? SearchKind.Lateral : SearchKind.Forward;
        if (!hasTarget && stall.Search != search)
        {
            StallHistory(StallEvent.Search, (int)search);
            stall.Search = search;
        }
        if (!hasTarget && search != SearchKind.Waiting)
        {
            if (stall.LastMovingSearch.HasValue && stall.LastMovingSearch != search) stall.SearchTransitions++;
            stall.LastMovingSearch = search;
        }

        float net = Vector2.Distance(stall.Origin, position);
        float tolerance = Mathf.Clamp(movement.ExcavationNavigationRadius * .5f, .025f, .1f);
        bool alignmentProgress = hasTarget && stall.Alignment > stall.BestAlignment + .08f;
        if (alignmentProgress) stall.BestAlignment = stall.Alignment;
        if (alignmentProgress && stall.Reserved <= 1 && stall.Released == 0 && stall.RotationReversals < 2)
            stall.Duration = 0f;
        if (net > tolerance && net >= stall.Traveled * .55f)
        {
            ResetStallEpisode();
            return;
        }

        stall.Duration += stall.DeltaTime;
        bool rotationOscillation = stall.RotationReversals >= 2 || stall.HeadingReversals >= 2;
        bool positionOscillation = stall.Traveled > tolerance && net < stall.Traveled * .35f;
        bool localEvidence = hasTarget || stall.NearWall || stall.Candidates > 0 || stall.Released > 0;
        if (stall.Duration < DiagnosticSeconds(stallDetectionDuration, 2f) || !localEvidence || net > tolerance * 2f) return;

        bool unstable = stall.Released >= 2 || stall.SameCell > 0;
        int evidence = (unstable ? 1 : 0) | (invalidTerrain ? 2 : 0) | (rotationOscillation ? 4 : 0) |
            (positionOscillation ? 8 : 0) | (stall.TrafficInvolved ? 16 : 0) | (hasTarget ? 32 : 0) |
            (stall.ReservationFailures > 0 ? 64 : 0) | (stall.StanceLosses >= 2 ? 128 : 0) |
            (stall.SearchTransitions >= 2 ? 256 : 0) | (stall.SameCell > 0 ? 512 : 0);
        if (stall.Reported && (stall.Clock - stall.LastReport < DiagnosticSeconds(stallRepeatCooldown, 10f) ||
            (evidence & ~stall.ReportedEvidence) == 0)) return;

        if (!stall.Reported)
        {
            TotalDetectedExcavationStalls++;
            stall.ReportedEvidence = 0;
        }
        stall.Reported = true;
        stall.LastReport = stall.Clock;
        stall.ReportedEvidence |= evidence;
        LastStallClassification = unstable ? "Reservation instability" : invalidTerrain ? "Terrain stance rejection" :
            hasTarget ? "Alignment instability" : rotationOscillation || positionOscillation ? "Movement oscillation" :
            stall.TrafficInvolved ? "Traffic-related interference" : stall.Candidates > 0 || stall.NearWall ?
            "Soil-face selection failure" : "Unclassified excavation stall";
        WriteStallReport(position, net, positionOscillation, rotationOscillation);
    }

    private void WriteStallReport(Vector2 position, float net, bool positional, bool rotational)
    {
        var report = new StringBuilder(2048);
        report.AppendLine("[ExcavationStall]")
            .AppendLine($"Ant ID: {GetEntityId()} | Simulation time: {Time.fixedTime:F2}s | Stall duration: {stall.Duration:F2}s")
            .AppendLine($"Work stage: {stall.Stage} ({DiggingStatus}) | Provisional classification: {LastStallClassification}")
            .AppendLine($"Excavation effort: {ExcavationEffortId?.ToString() ?? "unavailable"} | Persistent direction: {(effort == null ? "unavailable" : effort.Direction.ToString("F3"))}")
            .AppendLine("MOVEMENT")
            .AppendLine($"Start: {stall.Origin:F3} | Current: {position:F3} | Net displacement: {net:F4} | Total distance traveled: {stall.Traveled:F4}")
            .AppendLine($"Heading: {movement.ExcavationCurrentHeading:F3} | Intended: {movement.ExcavationIntendedDirection:F3} | Executed (observed step): {stall.Executed.normalized:F3}")
            .AppendLine($"Heading reversals: {stall.HeadingReversals} | Turn reversals: {stall.RotationReversals} | Intention changes: {stall.IntentionChanges} | Forward/lateral transitions: {stall.SearchTransitions} | Movement attempts: {stall.MovementAttempts}")
            .AppendLine($"Positional oscillation: {positional} | Rotational oscillation: {rotational} | Lateral commitment: {frontLateralCommitted} side={frontSearchSide} progress={frontLateralProgress:F3}")
            .AppendLine("LOCAL ENVIRONMENT")
            .AppendLine($"Full forward probe: {stall.FullProbe} | Tiny forward probe: {stall.TinyProbe} | Nearby ants (latest query): {stall.NearbyAnts?.ToString() ?? "unavailable"}")
            .AppendLine($"Traffic involvement observed: {stall.TrafficInvolved} | Steering override: {movement.ExcavationTrafficSteering}")
            .AppendLine(movement.TrafficStatus)
            .AppendLine("WORKING STANCE")
            .AppendLine($"Current validity (latest check): {stall.StanceValid?.ToString() ?? "unavailable"} | Current stance rejection: {(stall.StanceValid.HasValue ? stall.CurrentStanceRejection.ToString() : "unavailable")} | Stance losses: {stall.StanceLosses} | Last rejection: {LastExcavationRejection}")
            .AppendLine($"{movement.ExcavationColliderDiagnostic} interactionDistance={diggingInteractionDistance:F4}")
            .Append("Rejection counts:");
        bool any = false;
        for (int i = 1; i < stall.Rejections.Length; i++)
        {
            if (stall.Rejections[i] == 0) continue;
            report.Append($" {(ExcavationRejectionReason)i}={stall.Rejections[i]}");
            any = true;
        }
        if (!any) report.Append(" none");
        report.AppendLine().AppendLine("SOIL SELECTION")
            .AppendLine($"Solid candidates scanned: {stall.Candidates} | Accessible faces: {stall.AccessibleFaces}")
            .AppendLine($"Reservation attempts: {stall.Reserved + stall.ReservationFailures} | Successful: {stall.Reserved} | Failed: {stall.ReservationFailures} | Released: {stall.Released} | Same cell reacquired: {stall.SameCell} | Last release: {stall.LastRelease ?? "unavailable"}");
        if (stall.FaceKnown)
        {
            report.AppendLine($"Last identified face: cell={stall.FaceCell} point={stall.Face:F3} distance={Vector2.Distance(stall.FacePosition, stall.Face):F4} sideClearance={stall.FaceClearance:F4} alignmentDot={stall.Alignment:F3} ownedByAnt={stall.FaceOwned} progress={(float.IsNaN(stall.FaceProgress) ? "unavailable" : stall.FaceProgress.ToString("P1"))}");
        }
        else report.AppendLine("Identified face: unavailable");
        report.AppendLine("RECENT HISTORY");
        for (int i = 0; i < stall.Count; i++)
        {
            var entry = stall.History[(stall.Head - stall.Count + i + stall.History.Length) % stall.History.Length];
            if (stall.Clock - entry.Last > DiagnosticSeconds(stallHistoryDuration, 5f)) continue;
            report.Append($"{entry.First - stall.Clock:F2}s  {entry.Kind}");
            switch (entry.Kind)
            {
                case StallEvent.Stage: report.Append($" {((ExcavationWorkStage)entry.Value)}"); break;
                case StallEvent.Search: report.Append($" {((SearchKind)entry.Value)}"); break;
                case StallEvent.FullProbe:
                case StallEvent.TinyProbe: report.Append($" {((ProbeResult)entry.Value)}"); break;
                case StallEvent.Stance: report.Append($" {((ExcavationRejectionReason)entry.Value)}"); break;
                case StallEvent.Rejections:
                    for (int reason = 1; reason < stall.Rejections.Length; reason++)
                        if ((entry.Value & (1 << reason)) != 0) report.Append($" {(ExcavationRejectionReason)reason}");
                    break;
                case StallEvent.Reserved:
                case StallEvent.Released:
                case StallEvent.ReservationFailed: report.Append($" {entry.Cell}"); break;
            }
            if (entry.Detail != null) report.Append($" {entry.Detail}");
            if (entry.Count > 1) report.Append($" x{entry.Count} through {entry.Last - stall.Clock:F2}s");
            report.AppendLine();
        }
        Debug.LogWarning(report.ToString(), this);
    }
}
