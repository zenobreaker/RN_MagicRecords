using UnityEngine;

/// <summary>모래 아래로 숨는 몬스터의 몸체입니다. 숨은 동안 공격받지 않으며 지나간 자리에 모래 흔적만 보입니다.</summary>
[DisallowMultipleComponent]
public sealed class BurrowComponent : MonoBehaviour
{
    [SerializeField, Tooltip("잠복하면 지면 아래로 내려가는 몸체입니다.")]
    private Transform body;
    [SerializeField, Tooltip("잠복한 동안만 켜지는 모래 흔적입니다.")]
    private GameObject mound;
    [SerializeField, Min(0.1f)] private float hiddenDepth = 2.5f;
    [SerializeField, Min(0.1f), Tooltip("몸체가 드나드는 속도입니다.")]
    private float verticalSpeed = 12f;
    [SerializeField, Tooltip("머리를 따라 뱀처럼 이어지는 마디입니다.")]
    private Transform[] segments = System.Array.Empty<Transform>();
    [SerializeField, Min(0.1f)] private float segmentSpacing = 0.55f;
    [SerializeField, Min(0f)] private float waveHeight = 0.08f;
    [SerializeField, Min(0), Tooltip("전투 한 번에 잠복할 수 있는 횟수입니다.")]
    private int maximumBurrows = 3;
    [SerializeField, Tooltip("잠복 횟수를 모두 쓰면 끄는 AI 패턴 슬롯입니다.")]
    private string burrowSlot = "ambush";

    private Collider bodyCollider;
    private StateComponent state;
    private AIController controller;
    private Vector3[] trail;
    private int remaining;

    public bool IsBurrowed
    {
        get;
        private set;
    }

    private void Awake()
    {
        bodyCollider = GetComponent<Collider>();
        state = GetComponent<StateComponent>();
        controller = GetComponent<AIController>();
        trail = new Vector3[segments.Length];
    }

    private void OnEnable()
    {
        remaining = maximumBurrows;
        controller.SafeInvoke(value => value.SetPatternUsable(burrowSlot, remaining > 0));
        IsBurrowed = false;
        mound.SafeInvoke(value => value.SetActive(false));
        SetDepth(0f);
        for (int i = 0; i < trail.Length; i++)
        {
            trail[i] = transform.position - transform.forward * (segmentSpacing * (i + 1));
        }
    }

    /// <summary>풀로 돌아가거나 공격이 끊겨도 숨은 상태가 남지 않게 합니다.</summary>
    private void OnDisable()
    {
        Surface();
    }

    public void Burrow()
    {
        if (IsBurrowed)
        {
            return;
        }

        IsBurrowed = true;
        remaining--;
        if (remaining <= 0)
        {
            controller.SafeInvoke(value => value.SetPatternUsable(burrowSlot, false));
        }
        if (bodyCollider != null)
        {
            bodyCollider.enabled = false;
        }

        mound.SafeInvoke(value => value.SetActive(true));
    }

    public void Surface()
    {
        if (IsBurrowed == false)
        {
            return;
        }

        IsBurrowed = false;
        mound.SafeInvoke(value => value.SetActive(false));
        // 사망 처리로 꺼진 충돌체는 다시 켜지 않습니다.
        if (bodyCollider != null && state.SafeInvoke(value => value.DeadMode) == false)
        {
            bodyCollider.enabled = true;
        }
    }

    private void LateUpdate()
    {
        bool hidden = IsBurrowed || state.SafeInvoke(value => value.DeadMode);
        float depth = body != null ? -body.localPosition.y : 0f;
        // 쓰러지면 공격할 때보다 천천히 모래에 잠깁니다.
        float speed = hidden && IsBurrowed == false ? verticalSpeed * 0.15f : verticalSpeed;
        SetDepth(Mathf.MoveTowards(depth, hidden ? hiddenDepth : 0f, speed * Time.deltaTime));
        UpdateSegments();
    }

    private void SetDepth(float depth)
    {
        if (body != null)
        {
            body.localPosition = Vector3.down * depth;
        }
    }

    /// <summary>각 마디는 바로 앞 마디와 일정한 거리를 두고 따라갑니다.</summary>
    private void UpdateSegments()
    {
        Vector3 previous = transform.position;
        float scale = transform.lossyScale.x;
        for (int i = 0; i < segments.Length; i++)
        {
            Vector3 offset = trail[i] - previous;
            offset.y = 0f;
            if (offset.sqrMagnitude < 0.0001f)
            {
                offset = -transform.forward;
            }

            trail[i] = previous + offset.normalized * (segmentSpacing * scale);
            Transform segment = segments[i];
            if (segment != null)
            {
                float height = body != null ? body.position.y : transform.position.y;
                float wave = Mathf.Sin(Time.time * 6f - i * 0.9f) * waveHeight;
                segment.position = new Vector3(trail[i].x, height + (0.45f + wave) * scale, trail[i].z);
                segment.rotation = Quaternion.LookRotation(-offset.normalized);
            }

            previous = trail[i];
        }
    }
}
