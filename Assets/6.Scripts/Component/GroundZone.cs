using System.Collections.Generic;
using UnityEngine;

/// <summary>바닥에 남아 밟은 플레이어를 늦추거나 미끄러뜨리는 장판입니다. 주인이 켜면 밟은 플레이어를 끌어당깁니다.</summary>
[DisallowMultipleComponent]
public sealed class GroundZone : MonoBehaviour
{
    private const float PullStopDistance = 1.5f;
    private static readonly List<GroundZone> activeZones = new();

    [SerializeField, Tooltip("지름 1을 기준으로 크기를 바꾸는 원판입니다.")]
    private Transform visual;
    [SerializeField] private LayerMask targetLayer = 1 << 3;
    [SerializeField, Range(0.1f, 1f), Tooltip("장판 위의 이동속도 비율입니다.")]
    private float speedRatio = 1f;
    [SerializeField, Min(0f), Tooltip("미끄러운 바닥의 가속도입니다. 낮을수록 더 미끄럽고, 0이면 미끄러지지 않습니다.")]
    private float slideAcceleration;
    [SerializeField, Tooltip("장판을 만든 몬스터가 쓰러지면 함께 사라집니다.")]
    private bool endWithOwner;
    [SerializeField, Min(0.05f)] private float fadeTime = 0.6f;
    [SerializeField, Min(0f), Tooltip("밟고 있는 플레이어에게 주기마다 주는 피해입니다. 0이면 피해가 없습니다.")]
    private float tickDamage;
    [SerializeField, Min(0.1f)] private float tickInterval = 0.5f;

    // 여러 장판이 겹친 자리에서도 피해는 한 주기에 한 번만 들어갑니다.
    private static float nextTickTime;
    private readonly Collider[] hits = new Collider[8];
    private Character owner;
    private StateComponent ownerState;
    private Transform pullTarget;
    private float pullSpeed;
    private float startRadius;
    private float endRadius;
    private float growTime;
    private float age;
    private float endAge;

    public float Radius
    {
        get;
        private set;
    }

    /// <summary>풀에서 꺼낸 뒤 활성화하기 전에 이번 장판의 크기와 수명을 지정합니다.</summary>
    public void Setup(Character zoneOwner, float fromRadius, float toRadius, float growDuration, float lifetime)
    {
        owner = zoneOwner;
        ownerState = zoneOwner.SafeInvoke(value => value.GetComponent<StateComponent>());
        startRadius = fromRadius;
        endRadius = toRadius;
        growTime = growDuration;
        endAge = Mathf.Max(fadeTime, lifetime);
        age = 0f;
        pullTarget = null;
        UpdateRadius();
    }

    private void OnEnable()
    {
        activeZones.Add(this);
    }

    private void OnDisable()
    {
        activeZones.Remove(this);
        owner = null;
        ownerState = null;
        pullTarget = null;
        ObjectPooler.ReturnToPool(gameObject);
    }

    /// <summary>남은 시간을 사라지는 시간까지 줄여 자연스럽게 없앱니다.</summary>
    public void FadeOut()
    {
        endAge = Mathf.Min(endAge, age + fadeTime);
    }

    /// <summary>주인이 만든 장판만 끌어당기게 합니다. speed가 0이면 멈춥니다.</summary>
    public static void SetPull(Character zoneOwner, float speed)
    {
        foreach (GroundZone zone in activeZones)
        {
            if (zone.owner == zoneOwner)
            {
                zone.pullTarget = speed > 0f ? zoneOwner.transform : null;
                zone.pullSpeed = speed;
            }
        }
    }

    /// <summary>새 장판을 놓기 전에 가장 오래된 장판부터 없애 개수를 제한합니다.</summary>
    public static void LimitCount(Character zoneOwner, int maximum)
    {
        int count = 0;
        for (int i = activeZones.Count - 1; i >= 0; i--)
        {
            if (activeZones[i].owner != zoneOwner)
            {
                continue;
            }

            count++;
            if (count > maximum)
            {
                activeZones[i].FadeOut();
            }
        }
    }

    private void Update()
    {
        if (endWithOwner && (owner == null || owner.isActiveAndEnabled == false ||
            ownerState.SafeInvoke(value => value.DeadMode)))
        {
            FadeOut();
        }

        age += Time.deltaTime;
        if (age >= endAge)
        {
            gameObject.SetActive(false);
            return;
        }

        UpdateRadius();
    }

    private void UpdateRadius()
    {
        float growth = growTime > 0f ? Mathf.Clamp01(age / growTime) : 1f;
        float fade = Mathf.Clamp01((endAge - age) / fadeTime);
        Radius = Mathf.Lerp(startRadius, endRadius, growth) * fade;
        if (visual != null)
        {
            visual.localScale = new Vector3(Radius * 2f, visual.localScale.y, Radius * 2f);
        }
    }

    private void FixedUpdate()
    {
        int count = Physics.OverlapSphereNonAlloc(
            transform.position, Radius, hits, targetLayer, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Player player = hits[i].GetComponentInParent<Player>();
            if (player == null || player.TryGetComponent<MovementComponent>(out var movement) == false)
            {
                continue;
            }

            Vector3 offset = player.transform.position - transform.position;
            offset.y = 0f;
            if (offset.magnitude <= Radius)
            {
                movement.ApplyGroundEffect(GetPull(player.transform.position), speedRatio, slideAcceleration);
                ApplyTickDamage(player);
            }
        }
    }

    private void ApplyTickDamage(Player player)
    {
        // 플레이를 다시 시작해 시간이 되감겼으면 이전 기록을 무시합니다.
        bool isWaiting = Time.time < nextTickTime && nextTickTime - Time.time <= tickInterval;
        if (tickDamage <= 0f || owner == null || isWaiting)
        {
            return;
        }

        nextTickTime = Time.time + tickInterval;
        var damageEvent = new DamageEvent(tickDamage, false, false, new HitData
        {
            DisableHitShake = true,
        })
        {
            IsStatusEffectDamage = true,
        };
        CombatHelper.ApplyDamage(owner, damageEvent, player.gameObject, player.transform.position);
    }

    private Vector3 GetPull(Vector3 position)
    {
        if (pullTarget == null)
        {
            return Vector3.zero;
        }

        Vector3 direction = pullTarget.position - position;
        direction.y = 0f;
        return direction.magnitude > PullStopDistance ? direction.normalized * pullSpeed : Vector3.zero;
    }
}
