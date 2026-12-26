using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 불릿레인 좌표 표식. URP DecalProjector로 바닥에 조준 표식을 투영하고, 천천히 회전하며 밝기가 맥동한다.
/// 좌표 지정 중(Module_BulletRainAim)과 탄환이 떨어지는 동안(BulletRainZone)의 범위 표시에 함께 사용한다.
/// </summary>
[RequireComponent(typeof(DecalProjector))]
public class BulletRainTargetMarker : MonoBehaviour
{
    [Header("Projection")]
    [Tooltip("바닥 위아래로 투영할 두께. 너무 크면 범위 안의 캐릭터에도 표식이 그려진다")]
    [SerializeField] private float projectionDepth = 1.6f;

    [Header("Animation")]
    [SerializeField] private float spinSpeed = 40f;               // 초당 회전 각도
    [SerializeField] private float pulseSpeed = 6f;
    [SerializeField, Range(0f, 1f)] private float pulseAmount = 0.25f;
    [SerializeField, Range(0f, 1f)] private float opacity = 1f;
    [Tooltip("나타날 때 크게 시작해서 줄어드는 시간")]
    [SerializeField] private float appearTime = 0.15f;
    [SerializeField] private float appearScale = 1.4f;

    private DecalProjector projector;
    private float radius = 3.5f;
    private float spin;
    private float shownTime;
    private float fade = 1f;

    /// <summary>외부에서 추가로 곱하는 투명도 (사라질 때 페이드)</summary>
    public float Fade
    {
        get
        {
            return fade;
        }
        set
        {
            fade = Mathf.Clamp01(value);
        }
    }

    private void Awake()
    {
        projector = GetComponent<DecalProjector>();
    }

    public void Show(Vector3 position, float markerRadius)
    {
        radius = Mathf.Max(0.1f, markerRadius);
        shownTime = 0f;
        fade = 1f;
        spin = Random.Range(0f, 360f);
        transform.position = position;
        gameObject.SetActive(true);
        Apply();
    }

    public void SetPosition(Vector3 position)
    {
        transform.position = position;
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    private void Update()
    {
        shownTime += Time.deltaTime;
        spin += spinSpeed * Time.deltaTime;
        Apply();
    }

    private void Apply()
    {
        if (projector == null)
        {
            projector = GetComponent<DecalProjector>();
            if (projector == null)
            {
                return;
            }
        }

        float appear = appearTime > 0f ? Mathf.Clamp01(shownTime / appearTime) : 1f;
        float ease = 1f - (1f - appear) * (1f - appear);
        float scale = Mathf.Lerp(appearScale, 1f, ease);
        float diameter = radius * 2f * scale;

        // 투영 방향(로컬 +Z)을 아래로 향하게 하고, 월드 Y축으로 회전시킨다
        transform.rotation = Quaternion.Euler(90f, spin, 0f);
        projector.size = new Vector3(diameter, diameter, projectionDepth);
        projector.pivot = Vector3.zero;

        float pulse = 1f - pulseAmount * (0.5f + 0.5f * Mathf.Sin(shownTime * pulseSpeed));
        projector.fadeFactor = Mathf.Clamp01(opacity * pulse * fade * ease);
    }
}
