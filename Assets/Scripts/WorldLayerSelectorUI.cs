using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

/// <summary>Screen-space view controls; owns no simulation state.</summary>
public sealed class WorldLayerSelectorUI : MonoBehaviour
{
    private WorldLayerManager manager;
    private WorldLayer[] layers;
    private Image[] faces;
    private Text[] labels;
    private RectTransform navigationBar;
    /// <summary>World input handlers should return early for pointer positions covered by the bar.</summary>
    public bool BlocksWorldInput(Vector2 screenPosition) => navigationBar != null && navigationBar.gameObject.activeInHierarchy &&
        RectTransformUtility.RectangleContainsScreenPoint(navigationBar, screenPosition, null);
    public void Build(WorldLayerManager owner, WorldLayer[] environments)
    {
        manager = owner; layers = environments;
        var canvasObject = new GameObject("World Layer Selector", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.GetComponent<Canvas>();canvas.renderMode = RenderMode.ScreenSpaceOverlay;canvas.sortingOrder = 1000;
        var scaler = canvasObject.GetComponent<CanvasScaler>();scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution = new Vector2(1280,720);scaler.matchWidthOrHeight = .5f;
        var panel = Rect("Navigation Bar", canvasObject.transform);
        navigationBar = panel;
        panel.anchorMin = new Vector2(0,1);panel.anchorMax = Vector2.one;panel.pivot = new Vector2(.5f,1);
        panel.anchoredPosition = Vector2.zero;panel.sizeDelta = new Vector2(0,64);
        // A full-width raycast target consumes clicks even in the empty parts of the bar.
        var backdrop = panel.gameObject.AddComponent<Image>();backdrop.color = new Color(.055f,.065f,.085f,.98f);backdrop.raycastTarget = true;
        var shadow = panel.gameObject.AddComponent<Shadow>();shadow.effectColor = new Color(0,0,0,.35f);shadow.effectDistance = new Vector2(0,-2);
        var navigationLayout = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
        navigationLayout.padding = new RectOffset(20,20,12,12);navigationLayout.spacing = 20;
        navigationLayout.childAlignment = TextAnchor.MiddleLeft;navigationLayout.childControlWidth = navigationLayout.childControlHeight = true;
        navigationLayout.childForceExpandWidth = navigationLayout.childForceExpandHeight = false;
        var title = Label("Game Title",panel,"Ant Empire",18);title.alignment = TextAnchor.MiddleLeft;title.color = new Color(.94f,.87f,.72f);
        var titleSize = title.gameObject.AddComponent<LayoutElement>();titleSize.preferredWidth = 140;titleSize.preferredHeight = 40;
        var row = Rect("Layer Buttons",panel);
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();layout.spacing=8;layout.childControlWidth=layout.childControlHeight=true;layout.childForceExpandWidth=layout.childForceExpandHeight=true;
        var rowSize = row.gameObject.AddComponent<LayoutElement>();rowSize.preferredWidth = layers.Length*140+Mathf.Max(0,layers.Length-1)*8;rowSize.preferredHeight = 40;rowSize.flexibleWidth = 0;
        faces = new Image[layers.Length];labels = new Text[layers.Length];
        for(int i=0;i<layers.Length;i++)
        {
            var rect = Rect(layers[i].DisplayName,row);faces[i]=rect.gameObject.AddComponent<Image>();var button=rect.gameObject.AddComponent<Button>();button.targetGraphic=faces[i];
            var colors=button.colors;colors.highlightedColor=new Color(1,1,1,.88f);colors.pressedColor=new Color(.75f,.75f,.75f);button.colors=colors;
            int id=layers[i].LevelId;button.onClick.AddListener(()=>manager.SelectLevel(id));
            labels[i]=Label("Label",rect,layers[i].DisplayName,15);var textRect=(RectTransform)labels[i].transform;textRect.anchorMin=Vector2.zero;textRect.anchorMax=Vector2.one;textRect.offsetMin=textRect.offsetMax=Vector2.zero;
        }
        var spacer = Rect("Flexible Space",panel);spacer.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
        var controls = Rect("Additional Controls",panel);var controlsLayout = controls.gameObject.AddComponent<HorizontalLayoutGroup>();
        controlsLayout.spacing = 8;controlsLayout.childForceExpandWidth = controlsLayout.childForceExpandHeight = false;
        controlsLayout.childAlignment = TextAnchor.MiddleRight;
        if(EventSystem.current==null)
        {
            var events = new GameObject("World UI EventSystem",typeof(EventSystem));events.transform.SetParent(transform,false);
#if ENABLE_INPUT_SYSTEM
            events.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
#else
            events.AddComponent<StandaloneInputModule>();
#endif
        }
        manager.SelectionChanged+=Refresh;Refresh(manager.SelectedLayer);
    }
    private void Refresh(WorldLayer selected)
    {
        for(int i=0;i<layers.Length;i++)
        {
            bool active=layers[i]==selected;faces[i].color=active?new Color(1,.66f,.22f):new Color(.19f,.22f,.28f);
            labels[i].color=active?new Color(.12f,.075f,.02f):new Color(.88f,.9f,.94f);labels[i].text=layers[i].DisplayName;
        }
    }
    private static RectTransform Rect(string name,Transform parent)
    {var o=new GameObject(name,typeof(RectTransform));o.transform.SetParent(parent,false);return (RectTransform)o.transform;}
    private static Text Label(string name,Transform parent,string text,int size)
    {var o=Rect(name,parent);var label=o.gameObject.AddComponent<Text>();label.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");label.text=text;label.fontSize=size;label.fontStyle=FontStyle.Bold;label.alignment=TextAnchor.MiddleCenter;label.raycastTarget=false;return label;}
    private void OnDestroy(){if(manager!=null)manager.SelectionChanged-=Refresh;}
}
