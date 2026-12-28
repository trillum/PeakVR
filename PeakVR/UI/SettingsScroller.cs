using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PeakVR.UI;

/// <summary>
/// Makes PEAK's settings list scroll. Its own tabs all fit on the screen, so it never needed to, but the VR tab is longer.
/// </summary>
public sealed class SettingsScroller : MonoBehaviour
{
    private const float WheelSpeed = 15f;

    private ScrollRect scroll;
    private GameObject lastSelected;

    public static void AddTo(RectTransform list)
    {
        if (list.parent.GetComponent<SettingsScroller>())
            return;

        // A window exactly where the list was, which the list then slides around behind.
        var window = new GameObject("PeakVR Scroll", typeof(RectTransform), typeof(RectMask2D), typeof(Image)) { layer = list.gameObject.layer };
        var rect = (RectTransform)window.transform;
        rect.SetParent(list.parent, false);
        rect.SetSiblingIndex(list.GetSiblingIndex());
        rect.anchorMin = list.anchorMin;
        rect.anchorMax = list.anchorMax;
        rect.pivot = list.pivot;
        rect.anchoredPosition = list.anchoredPosition;
        rect.sizeDelta = list.sizeDelta;
        // Only there to notice scrolling over the gaps between rows.
        window.GetComponent<Image>().color = Color.clear;

        list.SetParent(rect, false);
        list.anchorMin = new Vector2(0f, 1f);
        list.anchorMax = Vector2.one;
        list.pivot = new Vector2(0.5f, 1f);
        list.anchoredPosition = list.sizeDelta = Vector2.zero;
        list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = window.AddComponent<ScrollRect>();
        scroll.content = list;
        scroll.viewport = rect;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = WheelSpeed;
        window.AddComponent<SettingsScroller>().scroll = scroll;
    }

    public void ToTop()
    {
        scroll.StopMovement();
        scroll.content.anchoredPosition = Vector2.zero;
        lastSelected = null;
    }

    /// <summary>Keeps up with someone moving through the list with a gamepad or the arrow keys.</summary>
    private void Update()
    {
        GameObject selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        if (selected == lastSelected)
            return;
        lastSelected = selected;
        if (!selected || !selected.transform.IsChildOf(scroll.content))
            return;

        Transform row = selected.transform;
        while (row.parent != scroll.content)
            row = row.parent;
        Rect rect = ((RectTransform)row).rect;
        Rect view = scroll.viewport.rect;
        float top = scroll.viewport.InverseTransformPoint(row.TransformPoint(new Vector3(0f, rect.yMax))).y;
        float bottom = scroll.viewport.InverseTransformPoint(row.TransformPoint(new Vector3(0f, rect.yMin))).y;
        if (top > view.yMax)
            scroll.content.anchoredPosition -= new Vector2(0f, top - view.yMax);
        else if (bottom < view.yMin)
            scroll.content.anchoredPosition += new Vector2(0f, view.yMin - bottom);
    }
}
