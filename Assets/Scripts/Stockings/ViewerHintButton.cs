using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// A tap activates the control. Holding a touch reveals its name without
// activating it, including on the release frame of the new Input System.
internal sealed class ViewerHintButton : Button
{
    WardrobePanel panel;
    Func<string> caption;
    Graphic highlight;
    Coroutine hold;
    Coroutine motion;
    bool over,down;
    Vector3 velocity;
    float tint;

    // The root hit target keeps its layout position. Limit the effect to
    // controls with a top-left pivot, leaving portrait motion to its own spring.
    void Animate()
    {
        if (!isActiveAndEnabled || ((RectTransform)transform).pivot!=Vector2.up) return;
        if (motion != null) StopCoroutine(motion);
        motion=StartCoroutine(Spring(down?.979f:over?1.009f:1));
    }

    IEnumerator Spring(float scale)
    {
        var shape = targetGraphic as AtelierShape;
        float glow = down ? 1 : over ? .64f : 0;
        var target=Vector3.one*scale;
        while ((transform.localScale-target).sqrMagnitude>.000002f || Mathf.Abs(tint-glow)>.001f)
        {
            tint = Mathf.MoveTowards(tint, glow, Time.unscaledDeltaTime * 6.8f);
            if (shape) shape.Respond(tint);
            transform.localScale=Vector3.SmoothDamp(transform.localScale,target,ref velocity,
                down?.042f:.076f,3f,Time.unscaledDeltaTime);
            yield return null;
        }
        transform.localScale=target;
        if (shape) shape.Respond(tint=glow);
        motion=null;
    }

    internal void BindHighlight(Graphic graphic)
    {
        highlight = graphic;
        highlight.canvasRenderer.SetAlpha(0);
    }
    int? touch, consumed;

    public void BindHint(WardrobePanel owner, Func<string> text)
    {
        panel = owner;
        caption = text;
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern int SilkViewerTouchMouse();
#endif

    static bool IsTouch(PointerEventData e)
    {
        if (!(e is ExtendedPointerEventData device)) return e.pointerId >= 0;
        if (device.pointerType == UIPointerType.Touch) return true;
#if UNITY_WEBGL && !UNITY_EDITOR
        return device.pointerType == UIPointerType.MouseOrPen && SilkViewerTouchMouse() != 0;
#else
        return false;
#endif
    }

    public override void OnPointerEnter(PointerEventData e)
    {
        base.OnPointerEnter(e);
        over=!IsTouch(e);
        Animate();
        if (highlight) highlight.CrossFadeAlpha(1, .12f, true);
        if (panel != null && !IsTouch(e))
            panel.ShowHint((RectTransform)transform, caption());
    }

    public override void OnPointerExit(PointerEventData e)
    {
        base.OnPointerExit(e);
        over=false;
        Animate();
        if (highlight) highlight.CrossFadeAlpha(0, .16f, true);
        if (touch == e.pointerId) CancelHold();
        panel?.HideHint((RectTransform)transform);
    }

    public override void OnPointerDown(PointerEventData e)
    {
        base.OnPointerDown(e);
        if (e.button == PointerEventData.InputButton.Left) { down=true; Animate(); }
        if (e.button != PointerEventData.InputButton.Left || panel == null) return;
        CancelHold();
        consumed = null;
        if (!IsTouch(e)) return;
        touch = e.pointerId;
        hold = StartCoroutine(ShowAfterHold(e.pointerId));
    }

    IEnumerator ShowAfterHold(int pointer)
    {
        yield return new WaitForSecondsRealtime(.45f);
        hold = null;
        consumed = pointer;
        panel.ShowHint((RectTransform)transform, caption());
    }

    public override void OnPointerUp(PointerEventData e)
    {
        base.OnPointerUp(e);
        down=false;
        Animate();
        if (touch != e.pointerId) return;
        CancelHold();
        panel?.HideHint((RectTransform)transform);
    }

    public override void OnPointerClick(PointerEventData e)
    {
        if (consumed == e.pointerId)
        {
            consumed = null;
            return;
        }
        panel?.HideHint((RectTransform)transform);
        base.OnPointerClick(e);
    }

    void CancelHold()
    {
        if (hold != null) StopCoroutine(hold);
        hold = null;
        touch = null;
    }

    protected override void OnDisable()
    {
        CancelHold();
        consumed = null;
        panel?.HideHint((RectTransform)transform);
        if (highlight) highlight.CrossFadeAlpha(0, 0, true);
        if(motion!=null)StopCoroutine(motion);
        over=down=false;
        motion=null;
        velocity=Vector3.zero;
        if(targetGraphic is AtelierShape shape)shape.Respond(tint=0);
        if(((RectTransform)transform).pivot==Vector2.up)transform.localScale=Vector3.one;
        base.OnDisable();
    }
}
