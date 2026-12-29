using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UIElements;
using static UnityEngine.Rendering.DebugUI;

public class DamageText : MonoBehaviour
{

    TextMeshProUGUI text;
    private float elapsed;
    private Vector3 startPosition;
    [SerializeField] Color critColor;

    [Header("Rise")]
    [Tooltip("빠르게 솟아오르는 높이(월드 단위)와 시간(초)")]
    [SerializeField, Min(0f)] private float riseDistance = 2.2f;
    [SerializeField, Min(0.01f)] private float riseDuration = 0.35f;
    [Tooltip("솟아오르는 동안의 진행도. 점점 빨라지다가 최대 높이 근처에서 느려집니다.")]
    [SerializeField] private AnimationCurve riseCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 0f),
        new Keyframe(0.65f, 0.62f, 1.9f, 1.9f),
        new Keyframe(1f, 1f, 0.15f, 0.15f));

    [Header("Drift and fade")]
    [Tooltip("최대 높이에 닿은 뒤 천천히 더 떠오르는 높이(월드 단위)와 시간(초). 이 시간이 끝나면 사라집니다.")]
    [SerializeField, Min(0f)] private float driftDistance = 0.3f;
    [SerializeField, Min(0.01f)] private float driftDuration = 0.65f;
    [Tooltip("사라지기 직전 투명해지는 시간(초)")]
    [SerializeField, Min(0.01f)] private float fadeDuration = 0.4f;

    private void Awake()
    {
        text = GetComponent<TextMeshProUGUI>();
    }



    private void LateUpdate()
    {
        elapsed += Time.deltaTime;
        if (elapsed >= riseDuration + driftDuration)
        {
            gameObject.SetActive(false);
            return;
        }

        RefreshVisual();
    }

    /// <summary>경과 시간에 맞는 높이와 투명도를 적용합니다.</summary>
    private void RefreshVisual()
    {
        float height = riseDistance * riseCurve.Evaluate(Mathf.Clamp01(elapsed / riseDuration));
        float drift = Mathf.Clamp01((elapsed - riseDuration) / driftDuration);
        // 떠오르는 속도가 점점 줄어 멈추듯 사라집니다.
        height += driftDistance * (1f - (1f - drift) * (1f - drift));
        transform.position = Camera.main.WorldToScreenPoint(startPosition + Vector3.up * height);

        float remaining = riseDuration + driftDuration - elapsed;
        text.canvasRenderer.SetAlpha(Mathf.Clamp01(remaining / fadeDuration));
    }

    /// <summary>풀에서 다시 꺼낸 숫자도 처음부터 떠오르도록 연출 상태를 초기화합니다.</summary>
    private void Play(Vector3 position)
    {
        elapsed = 0f;
        startPosition = position;
        gameObject.SetActive(true);
        // 가장 앞에 그려지게 하기 위해 사용
        transform.SetAsLastSibling();
        RefreshVisual();
    }

    public void DrawDamage(Vector3 position, DamageEvent damageEvent)
    {
        DrawDamage(position, damageEvent.BaseDamage, damageEvent.isCrit);
    }

    public void DrawDamage(Vector3 position, float value, bool isCrit = false)
    {
        if (text == null)
        {
            return;
        }

        int finalValue = Mathf.RoundToInt(value);

        string colorTag = "FFFFFF";
        if (isCrit && finalValue > 0)
        {
            colorTag = ColorUtility.ToHtmlStringRGB(critColor);
            Debug.Log("is Critical");
        }

        text.text = $"<color=#{colorTag}>{finalValue}</color>";

        Play(position);
    }

    public void DrawDamage(Vector3 position, float value, DamageEvent evt, string colorOverride = null)
    {
        if (text == null)
        {
            return;
        }

        int finalValue = Mathf.RoundToInt(value);
        bool isCrit = evt.isCrit && finalValue > 0;

        string colorTag = "FFFFFF";
        if (isCrit)
        {
            colorTag = ColorUtility.ToHtmlStringRGB(critColor);
        }

        if (evt.hitData.DamageType == DamageType.DOT_BLEED)
        {
            colorTag = Constants.BLEED_DMG_COLOR;
        }
        else if (evt.hitData.DamageType == DamageType.DOT_BURN)
        {
            colorTag = Constants.BURN_DMG_COLOR;
        }
        else if (evt.hitData.DamageType == DamageType.DOT_POISON)
        {
            colorTag = Constants.POISON_DMG_COLOR;
        }
        else if (evt.hitData.DamageType == DamageType.DOT_HATERD)
        {
            colorTag = Constants.HATRED_DMG_COLOR;
        }

        // 추가 피해처럼 따로 표시하는 숫자는 지정한 색을 우선합니다.
        if (string.IsNullOrEmpty(colorOverride) == false)
        {
            colorTag = colorOverride;
        }

        text.text = $"<color=#{colorTag}>{finalValue}</color>";

        Play(position);
    }
}
