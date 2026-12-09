using System.Collections.Generic;
using UnityEngine;

public sealed partial class AntExcavation
{
    [SerializeField,Min(0f)] private float entranceBlinkDuration = .3f;
    private readonly List<Renderer> blinkRenderers=new List<Renderer>();
    private readonly List<bool> blinkRendererStates=new List<bool>();
    private bool entranceBlinkActive,entranceReentryArmed;
    private float entranceBlinkRemaining;
    private Vector2 arrivalHeading;
    public bool EntranceBlinkActive => entranceBlinkActive;
    public int CompletedEntranceBlinks { get; private set; }
    public Vector2 LastBlinkArrivalHeading => arrivalHeading;
    public Vector2 LastBlinkInwardHeading { get; private set; }
    private void BeginEntranceBlink()
    {
        if(entranceBlinkActive||!carryingDirt||!entranceReentryArmed)return;
        arrivalHeading=movement.ExcavationCurrentHeading;
        ChangeWorkStage(ExcavationWorkStage.DepositingDirt,"Entrance blink started");
        movement.PauseExcavationEntrance();
        GetComponentsInChildren<Renderer>(true,blinkRenderers);blinkRendererStates.Clear();
        for(int i=0;i<blinkRenderers.Count;i++){blinkRendererStates.Add(blinkRenderers[i].enabled);blinkRenderers[i].enabled=false;}
        entranceBlinkActive=true;entranceReentryArmed=false;
        entranceBlinkRemaining=Mathf.Max(0f,entranceBlinkDuration);
        carryingDirt=false;SuccessfulDirtDeposits++;
        Report($"Entrance blink hidden; deposited exactly one load; duration={entranceBlinkRemaining:F2}s site={rememberedWorkingPosition} memoryRevision={ExcavationMemoryRevision}");
    }
    private bool TickEntranceBlink(float deltaTime)
    {
        entranceBlinkRemaining-=deltaTime;
        if(entranceBlinkRemaining>0f)return true;
        Vector2 inward=movement.SafeExcavationInwardHeading(-arrivalHeading,rememberedWorkingPosition-movement.ExcavationPosition);
        if(inward.sqrMagnitude>.001f&&!movement.SynchronizeExcavationHeading(inward))inward=Vector2.zero;
        LastBlinkInwardHeading=inward;
        RestoreEntranceVisuals();CompletedEntranceBlinks++;
        ChangeWorkStage(ExcavationWorkStage.ReturningToDigSite,"Entrance blink completed; inward heading synchronized");
        Report($"Entrance blink completed={CompletedEntranceBlinks} arrivalHeading={arrivalHeading} inwardHeading={inward} site={rememberedWorkingPosition} memoryRevision={ExcavationMemoryRevision}");
        return true;
    }
    private void RestoreEntranceVisuals()
    {
        for(int i=0;i<blinkRenderers.Count;i++)if(blinkRenderers[i]!=null)blinkRenderers[i].enabled=blinkRendererStates[i];
        entranceBlinkActive=false;blinkRenderers.Clear();blinkRendererStates.Clear();
    }
    private void CancelEntranceBlink()
    {
        if(!entranceBlinkActive)return;
        RestoreEntranceVisuals();
        // Deposit already happened once. Resume the return, never create a new load.
        ChangeWorkStage(ExcavationWorkStage.ReturningToDigSite,"Entrance blink cancelled; deposited load retained as delivered");
        Report("Entrance blink cancelled; visuals restored and deposited load remains accounted for");
    }
}
