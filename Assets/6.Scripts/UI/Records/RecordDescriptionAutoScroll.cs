using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Scrolls overflowing record details while leaving manual reading uninterrupted.</summary>
public class RecordDescriptionAutoScroll : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerClickHandler, IBeginDragHandler, IEndDragHandler, IScrollHandler
{
    [SerializeField] private ScrollRect scroll;
    [SerializeField, Min(0f)] private float pixelsPerSecond = 18f;
    [SerializeField, Min(0f)] private float pauseSeconds = 3f;
    [SerializeField] private bool hoverOnly = true;
    [SerializeField] private bool stopUntilReopened = true;

    private float waitRemaining;
    private bool pointerInside;
    private bool dragging;
    private bool reachedBottom;
    private bool manuallyStopped;

    private void OnEnable()
    {
        pointerInside = false;
        dragging = false;
        ResetScroll();
        if (scroll != null && scroll.verticalScrollbar != null)
        {
            scroll.verticalScrollbar.onValueChanged.AddListener(OnScrollbarChanged);
        }
    }

    private void OnDisable()
    {
        if (scroll != null && scroll.verticalScrollbar != null)
        {
            scroll.verticalScrollbar.onValueChanged.RemoveListener(OnScrollbarChanged);
        }
    }

    /// <summary>Starts each newly selected record at the beginning with a reading pause.</summary>
    public void ResetScroll()
    {
        waitRemaining = pauseSeconds;
        reachedBottom = false;
        manuallyStopped = false;
        if (scroll != null)
        {
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
        }
    }

    private void Update()
    {
        AdvanceScroll(Time.unscaledDeltaTime);
    }

    /// <summary>UI 전용 시간으로 넘치는 설명만 이동합니다.</summary>
    private void AdvanceScroll(float deltaTime)
    {
        if (scroll == null || scroll.content == null || scroll.viewport == null || dragging ||
            manuallyStopped || (hoverOnly && pointerInside == false))
        {
            return;
        }

        float overflow = scroll.content.rect.height - scroll.viewport.rect.height;
        if (overflow <= 0f)
        {
            return;
        }

        waitRemaining -= deltaTime;
        if (waitRemaining > 0f)
        {
            return;
        }

        if (reachedBottom)
        {
            ResetScroll();
            return;
        }

        scroll.StopMovement();
        scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition
            - pixelsPerSecond * deltaTime / overflow);
        if (scroll.verticalNormalizedPosition <= 0f)
        {
            reachedBottom = true;
            waitRemaining = pauseSeconds;
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        pointerInside = true;
        waitRemaining = pauseSeconds;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        pointerInside = false;
        waitRemaining = pauseSeconds;
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        dragging = true;
        StopForManualInput();
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        dragging = false;
        waitRemaining = pauseSeconds;
    }

    public void OnScroll(PointerEventData eventData)
    {
        StopForManualInput();
        if (scroll != null && scroll.content != null && scroll.viewport != null &&
            scroll.content.rect.height <= scroll.viewport.rect.height && transform.parent != null)
        {
            ExecuteEvents.ExecuteHierarchy(transform.parent.gameObject, eventData, ExecuteEvents.scrollHandler);
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        StopForManualInput();
    }

    /// <summary>설명 영역의 클릭도 기존 카드 선택 및 상세창 열기에 전달합니다.</summary>
    public void OnPointerClick(PointerEventData eventData)
    {
        if (transform.parent != null)
        {
            ExecuteEvents.ExecuteHierarchy(transform.parent.gameObject, eventData, ExecuteEvents.pointerClickHandler);
        }
    }

    private void OnScrollbarChanged(float value)
    {
        StopForManualInput();
    }

    /// <summary>수동 조작 이후 상세창이 다시 열릴 때까지 자동 이동을 멈춥니다.</summary>
    private void StopForManualInput()
    {
        manuallyStopped = stopUntilReopened;
        reachedBottom = false;
        waitRemaining = pauseSeconds;
    }
}
