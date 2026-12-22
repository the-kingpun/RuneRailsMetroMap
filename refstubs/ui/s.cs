using UnityEngine;
namespace UnityEngine.EventSystems { public abstract class UIBehaviour : MonoBehaviour { } }
namespace UnityEngine.UI {
public class VertexHelper { public void Clear()=>throw null; public int currentVertCount=>throw null; public void AddVert(UIVertex v)=>throw null; public void AddTriangle(int a,int b,int c)=>throw null; }
public abstract class Graphic : EventSystems.UIBehaviour { public virtual Color color {get=>throw null;set=>throw null;} public virtual bool raycastTarget{get=>throw null;set=>throw null;} public RectTransform rectTransform=>throw null; public virtual void SetVerticesDirty()=>throw null; protected virtual void OnPopulateMesh(VertexHelper vh)=>throw null; }
public abstract class MaskableGraphic : Graphic { }
public class Image : MaskableGraphic { public Sprite sprite{get=>throw null;set=>throw null;} public bool preserveAspect{get=>throw null;set=>throw null;} }
public class RawImage : MaskableGraphic { public Rect uvRect{get=>throw null;set=>throw null;} }
public class Text : MaskableGraphic { public virtual string text{get=>throw null;set=>throw null;} public Font font{get=>throw null;set=>throw null;} public int fontSize{get=>throw null;set=>throw null;} public TextAnchor alignment{get=>throw null;set=>throw null;} public HorizontalWrapMode horizontalOverflow{get=>throw null;set=>throw null;} public VerticalWrapMode verticalOverflow{get=>throw null;set=>throw null;} public bool supportRichText{get=>throw null;set=>throw null;} public bool resizeTextForBestFit{get=>throw null;set=>throw null;} public int resizeTextMinSize{get=>throw null;set=>throw null;} public int resizeTextMaxSize{get=>throw null;set=>throw null;} }
public abstract class BaseMeshEffect : EventSystems.UIBehaviour { }
public class Shadow : BaseMeshEffect { public Color effectColor{get=>throw null;set=>throw null;} }
public class Outline : Shadow { } }
