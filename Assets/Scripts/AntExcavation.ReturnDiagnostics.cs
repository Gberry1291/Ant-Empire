using System.Text;
using UnityEngine;

public sealed partial class AntExcavation
{
    private void BeginReturnStallStep(float deltaTime)
    {
        if (stall?.Returning != true)
        {
            EndStallObservation();
            BeginStallStep(deltaTime);
            stall.Returning = true;
            stall.ReturnStarted = stall.Clock - deltaTime;
            stall.InitialReturnDistance = stall.BestReturnDistance =
                Vector2.Distance(stall.Before, rememberedWorkingPosition);
            stall.TrafficStarts = stall.TrafficEnds = stall.RepeatedPeerEncounters = 0;
            RecordStallStage(ExcavationWorkStage.ReturningToDigSite);
        }
        else BeginStallStep(deltaTime);
    }

    private void RecordReturnArrival(bool ordinary, bool? occupied, bool? clear, AntMovement blocker)
    {
        bool available = ordinary || occupied == true;
        if (stall.OrdinaryArrival != ordinary || stall.OccupiedArrival != occupied ||
            stall.ReturnClearance != clear || stall.ReturnBlocker != blocker)
        {
            string result = available ? "Handover available" : clear == false
                ? "Terrain obstructed remembered approach" : clear == null
                    ? "Outside arrival ranges" : "No valid arrival";
            StallHistory(StallEvent.ReturnArrival, detail: result, peer: blocker);
        }
        stall.OrdinaryArrival = ordinary;
        stall.OccupiedArrival = occupied;
        stall.ReturnClearance = clear;
        stall.ReturnBlocker = blocker;
        stall.ArrivalAvailable = available;
    }

    internal void RecordReturnTrafficEvent(bool started, AntMovement peer, string reason)
    {
        if (stall?.Returning != true) return;
        if (started)
        {
            stall.TrafficStarts++;
            if (reason == "Passing started" && peer != null)
            {
                // Match recent starts even when a different peer intervened.
                for (int i = 1; i <= stall.Count; i++)
                {
                    var entry = stall.History[(stall.Head + stall.History.Length - i) % stall.History.Length];
                    if (stall.Clock - entry.Last > DiagnosticSeconds(stallHistoryDuration, 5f)) break;
                    if (entry.Kind != StallEvent.TrafficStarted || entry.Detail != reason || entry.Peer != peer) continue;
                    stall.RepeatedPeerEncounters++;
                    break;
                }
            }
        }
        else stall.TrafficEnds++;
        StallHistory(started ? StallEvent.TrafficStarted : StallEvent.TrafficEnded, detail: reason, peer: peer);
    }

    private void ObserveReturnStallStep()
    {
        if (workStage != ExcavationWorkStage.ReturningToDigSite)
        {
            StallHistory(StallEvent.ReturnArrival, detail: "Handover completed");
            RecordStallStage(workStage);
            ResetStallEpisode();
            stall.Returning = false;
            return;
        }

        Vector2 position = movement.ExcavationPosition;
        ObserveStallMovement(position, !routeObjectiveWaiting || movement.ExcavationTrafficSteering);
        string trafficMode = movement.ExcavationTrafficMode;
        if (trafficMode != stall.TrafficMode)
        {
            StallHistory(StallEvent.Traffic, detail: trafficMode);
            stall.TrafficMode = trafficMode;
        }
        stall.TrafficInvolved |= movement.ExcavationTrafficActive || movement.ExcavationTrafficSteering;
        float distance = Vector2.Distance(position, rememberedWorkingPosition);
        float net = Vector2.Distance(stall.Origin, position);
        float tolerance = Mathf.Clamp(movement.ExcavationNavigationRadius * .5f, .025f, .1f);
        bool advancing = distance < stall.BestReturnDistance - tolerance;
        if (advancing) stall.BestReturnDistance = distance;
        // Coherent motion can be progress on a detour even when the destination is getting farther away.
        if (advancing || (net > tolerance && net >= stall.Traveled * .55f) ||
            movement.ExcavationCommittedRetreat || movement.ExcavationWaitingForPeer)
        {
            ResetStallEpisode();
            return;
        }

        stall.Duration += stall.DeltaTime;
        if (stall.Duration < DiagnosticSeconds(stallDetectionDuration, 2f) || net > tolerance * 2f) return;
        if (stall.Reported && (stall.Clock - stall.LastReport < DiagnosticSeconds(stallRepeatCooldown, 10f) ||
            stall.ReportedEvidence == totalRecoveries + stall.RepeatedPeerEncounters))
            return;
        if (!stall.Reported) TotalDetectedExcavationStalls++;
        stall.Reported = true;
        stall.LastReport = stall.Clock;
        stall.ReportedEvidence = totalRecoveries + stall.RepeatedPeerEncounters;
        LastStallClassification = stall.TrafficInvolved ? "Return navigation stalled with traffic" : "Return navigation stalled";
        WriteStallReport(position, net, stall.Traveled > tolerance && net < stall.Traveled * .35f,
            stall.RotationReversals >= 2 || stall.HeadingReversals >= 2);
    }

    private void ObserveStallMovement(Vector2 position, bool attemptingMovement)
    {
        stall.Executed = position - stall.Before;
        stall.Traveled += Vector2.Distance(stall.PreviousPosition, stall.Before) + stall.Executed.magnitude;
        stall.PreviousPosition = position;
        Vector2 intention = movement.ExcavationIntendedDirection;
        if (attemptingMovement && intention != Vector2.zero) stall.MovementAttempts++;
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
    }

    private void AppendReturnStallDetails(StringBuilder report, Vector2 position)
    {
        float distance = Vector2.Distance(position, rememberedWorkingPosition);
        string blocker = stall.ReturnBlocker == null ? "unavailable" :
            $"{stall.ReturnBlocker.GetEntityId()} ({stall.ReturnBlocker.ExcavationTrafficPeerWorkStage?.ToString() ?? "no excavation controller"})";
        report.AppendLine("RETURN NAVIGATION")
            .AppendLine($"Returning for: {stall.Clock - stall.ReturnStarted:F2}s | Remembered position: {rememberedWorkingPosition:F3} | Distance: {distance:F3} | Immediate objective: {immediateNavigationObjective:F3}")
            .AppendLine($"Progress toward site: {stall.InitialReturnDistance - distance:F3} | Best distance: {stall.BestReturnDistance:F3} | Recovery attempts: {recoveryAttempts} | Lifetime recoveries: {totalRecoveries}")
            .AppendLine($"Ordinary arrival: {stall.OrdinaryArrival?.ToString() ?? "unavailable"} | Occupied-front arrival: {stall.OccupiedArrival == true} | Terrain interaction clear: {stall.ReturnClearance?.ToString() ?? "unavailable"} | Ant blocks approach: {stall.OccupiedArrival?.ToString() ?? "unavailable"} | Blocking ant: {blocker}")
            .AppendLine($"Handover available: {stall.ArrivalAvailable} | Handover completed: {workStage != ExcavationWorkStage.ReturningToDigSite} | Traffic starts: {stall.TrafficStarts} | Traffic endings: {stall.TrafficEnds} | Repeated encounters with same peer: {stall.RepeatedPeerEncounters}");
    }
}
