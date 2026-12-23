using UnityEngine;
using UnityEngine.UI;

// Shade just the edges of the stage. The photograph and hidden-UI modes
// disable the canvas, so the actual render and character lighting stay intact.
internal sealed class AtelierShade : MaskableGraphic
{
    bool compact;
    public void SetCompact(bool value)
    {
        if(compact==value)return;
        compact=value; SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        var rect=rectTransform.rect;
        const int nx=24,ny=16;
        for(int j=0;j<=ny;j++)
        for(int i=0;i<=nx;i++)
        {
            float x=i/(float)nx,y=j/(float)ny;
            float side=compact?0:.81f*(1-Mathf.SmoothStep(0,1,x/.36f));
            float top=.46f*Mathf.Pow(y,7), low=.52f*Mathf.Pow(1-y,6);
            float shade=1-(1-top-low)*(1-side)*(1-.26f*Mathf.Pow(x,6));
            var pos=new Vector3(rect.xMin+rect.width*x,rect.yMin+rect.height*y);
            vh.AddVert(pos,(Color32)new Color(.07f,.045f,.06f,shade*.8f),Vector2.zero);
            if(i==0||j==0)continue;
            int k=j*(nx+1)+i;
            vh.AddTriangle(k-nx-2,k-1,k);
            vh.AddTriangle(k,k-nx-1,k-nx-2);
        }
    }
}

// A single shared material for discs, panels, strokes and texture masks.
// Distances are in canvas units, with a transparent guard band around each
// primitive. The pixel shader computes the final antialias width after scaling.
internal sealed class AtelierShape : Image
{
    float radius = 11, outline, style, interaction;
    bool selected;
    public void Shape(float curve, float line = 0, bool glass = false)
    {
        radius = curve;
        outline = line;
        style = glass ? 1 : 0;
        SetVerticesDirty();
    }

    public void Select(bool value)
    {
        if (value == selected) return;
        selected = value;
        SetVerticesDirty();
    }

    internal void Respond(float value)
    {
        if (Mathf.Abs(interaction-value)<.001f) return;
        interaction=value;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh) =>
        Quad(vh, rectTransform.rect, color, new Rect(0,0,1,1), radius, outline, sprite ? 2 : style, (selected?2:0)+interaction);

    internal static void Quad(VertexHelper vh, Rect rect, Color32 tint, Rect uv, float radius, float line, float mode, float state)
    {
        vh.Clear();
        if(rect.width<=0 || rect.height<=0)return;
        var half = rect.size * .5f;
        var vertex = UIVertex.simpleVert;
        vertex.color = tint;
        vertex.uv2 = new Vector4(Mathf.Min(radius, Mathf.Min(half.x,half.y)), line, mode, state);
        for(int i=0;i<4;i++)
        {
            float x = (i>=2 ? 1 : -1)*(half.x+2);
            float y = (i==0 || i==3 ? -1 : 1)*(half.y+2);
            vertex.position = rect.center+new Vector2(x,y);
            vertex.uv0 = new Vector2(uv.center.x + x*uv.width/rect.width, uv.center.y + y*uv.height/rect.height);
            vertex.uv1 = new Vector4(x,y,half.x,half.y);
            vh.AddVert(vertex);
        }
        vh.AddTriangle(0,1,2);
        vh.AddTriangle(2,3,0);
    }
}

internal sealed class AtelierPreview : RawImage
{
    protected override void OnPopulateMesh(VertexHelper vh) =>
        AtelierShape.Quad(vh,rectTransform.rect,color,uvRect,8,0,2,0);
}

internal sealed class WardrobeReveal : MonoBehaviour
{
    CanvasGroup group;
    RectTransform rect;
    bool entering,vertical;
    float elapsed,initial;
    Vector2 previous;

    public void Show(bool visible,bool drawer)
    {
        if(!visible&&(!gameObject.activeSelf||!entering))return;
        if(!group)
        {
            rect=(RectTransform)transform;
            group=gameObject.AddComponent<CanvasGroup>();
            group.alpha=0;
        }
        if(visible&&!gameObject.activeSelf)gameObject.SetActive(true);
        vertical=drawer;
        entering=visible;
        initial=visible?0:group.alpha;
        group.alpha=initial;
        group.blocksRaycasts=visible;
        elapsed=0;
        previous=Vector2.zero;
        enabled=true;
    }

    void Update()
    {
        elapsed+=Mathf.Min(Time.unscaledDeltaTime,.052f);
        float t=Mathf.Clamp01(elapsed/(entering?.26f:.15f));
        float ease=1-Mathf.Pow(1-t,3);
        group.alpha=Mathf.Lerp(initial,entering?1:0,ease);
        float offset=entering ? (1-t)*(1-t)*Mathf.Cos(3.65f*t) : t*t;
        Vector2 slide=(vertical?Vector2.down*30:Vector2.left*22)*offset;
        rect.anchoredPosition+=slide-previous;
        previous=slide;
        if(t<1)return;
        rect.anchoredPosition-=previous;
        previous=Vector2.zero;
        enabled=false;
        if(!entering)gameObject.SetActive(false);
    }

    void OnDisable()
    {
        if(!gameObject.activeInHierarchy && group && entering)
        {
            group.alpha=1;
            rect.anchoredPosition-=previous;
            previous=Vector2.zero;
        }
    }

    void Awake(){enabled=false;}
}

internal sealed class AtelierCheck : MonoBehaviour
{
    float phase;
    void OnEnable()
    {
        phase=0;
        transform.localScale=Vector3.one*.66f;
    }
    void Update()
    {
        if(phase>=1)return;
        phase=Mathf.Min(1,phase+Time.unscaledDeltaTime*4.7f);
        float k=1-phase;
        transform.localScale=Vector3.one*(1-.34f*k*k*Mathf.Cos(phase*5.5f));
    }
}
