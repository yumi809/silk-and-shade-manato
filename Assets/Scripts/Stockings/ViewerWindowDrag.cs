using System;
using UnityEngine;
using UnityEngine.EventSystems;

internal sealed class ViewerWindowDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    RectTransform sheet, parent;
    Action<RectTransform, Vector2> move;
    Vector2 offset;
    int? pointer;

    public void Bind(RectTransform window, RectTransform coordinateSpace, Action<RectTransform, Vector2> moveWindow)
    {
        sheet = window;
        parent = coordinateSpace;
        move = moveWindow;
    }

    public void OnBeginDrag(PointerEventData e)
    {
        if (e.button != PointerEventData.InputButton.Left ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.pressPosition, e.pressEventCamera, out var start))
            return;
        pointer = e.pointerId;
        offset = sheet.anchoredPosition - start;
    }

    public void OnDrag(PointerEventData e)
    {
        if (pointer == e.pointerId &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, e.pressEventCamera, out var local))
            move(sheet, local + offset);
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (pointer == e.pointerId) pointer = null;
    }

    void OnDisable() => pointer = null;
}
