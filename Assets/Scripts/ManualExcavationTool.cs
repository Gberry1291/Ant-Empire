using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>Temporary click-to-excavate tool; absent from ordinary release gameplay.</summary>
[RequireComponent(typeof(UndergroundTerrain)), DisallowMultipleComponent]
public sealed class ManualExcavationTool : MonoBehaviour
{
    [SerializeField] private bool enableManualExcavation = true;
    [SerializeField] private WorldLayerManager layerManager;
    [SerializeField] private Camera viewCamera;
    private UndergroundTerrain terrain;
    private WorldLayerSelectorUI navbar;
    private EventSystem eventSystem;
    private PointerEventData pointer;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>(16);
    public bool DevelopmentToolAvailable => Application.isEditor || Debug.isDebugBuild;
    private void Awake() => terrain = GetComponent<UndergroundTerrain>();
    private void Start()
    {
        if(layerManager==null)layerManager=FindAnyObjectByType<WorldLayerManager>();
        if(viewCamera==null)viewCamera=Camera.main;
    }
    private void Update()
    {
        if(!DevelopmentToolAvailable||!enableManualExcavation)return;
#if ENABLE_INPUT_SYSTEM
        if(Mouse.current!=null&&Mouse.current.leftButton.wasPressedThisFrame)TryExcavateScreen(Mouse.current.position.ReadValue());
#elif ENABLE_LEGACY_INPUT_MANAGER
        if(Input.GetMouseButtonDown(0))TryExcavateScreen(Input.mousePosition);
#endif
    }
    public bool TryExcavateScreen(Vector2 screenPosition)
    {
        if(!DevelopmentToolAvailable||!enableManualExcavation||!isActiveAndEnabled||terrain==null||terrain.Data==null||
            layerManager==null||layerManager.SelectedLayer!=terrain.Layer||terrain.Layer.LevelId>=0||viewCamera==null||!viewCamera.pixelRect.Contains(screenPosition))return false;
        if(navbar==null)navbar=layerManager.GetComponent<WorldLayerSelectorUI>();
        if(navbar!=null&&navbar.BlocksWorldInput(screenPosition))return false;
        if(EventSystem.current!=null)
        {
            if(eventSystem!=EventSystem.current){eventSystem=EventSystem.current;pointer=new PointerEventData(eventSystem);}
            pointer.position=screenPosition;uiHits.Clear();eventSystem.RaycastAll(pointer,uiHits);
            for(int i=0;i<uiHits.Count;i++)if(uiHits[i].module is GraphicRaycaster)return false;
        }
        Ray ray=viewCamera.ScreenPointToRay(screenPosition);
        var plane=new Plane(Vector3.forward,terrain.Tilemap.transform.position);
        if(!plane.Raycast(ray,out float distance))return false;
        return terrain.TryExcavate(terrain.WorldToCell(ray.GetPoint(distance)));
    }
}
