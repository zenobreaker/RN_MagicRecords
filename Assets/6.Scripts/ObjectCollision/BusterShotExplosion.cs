using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 마탄 : 극악무도(버스터샷) 폭발. 바닥에서 소용돌이 반구가 빠르게 커지며 범위 안의 적에게 큰 첫 피해를 주고,
/// 유지되는 동안 범위 안의 적에게 작은 지속 피해를 준 뒤 줄어들며 사라진다.
/// 데미지 정보는 BusterShotProjectile이 SetDamageInfo로 넘겨준다.
/// </summary>
public class BusterShotExplosion
    : BaseProjectile
{
    [Header("Shape")]
    [Tooltip("폭발(피해) 반경. 탄환 반경(약 0.25)의 수십 배")]
    [SerializeField] private float radius = 7f;
    [SerializeField] private float expandTime = 0.22f;
    [SerializeField] private float holdTime = 1.0f;
    [SerializeField] private float fadeTime = 0.3f;

    [Header("Hit")]
    [SerializeField] private LayerMask hitLayer = (1 << 3) | (1 << 8);
    [Tooltip("확장 중 첫 피해 판정 간격 (대상마다 한 번만 맞음)")]
    [SerializeField] private float initialCheckInterval = 0.04f;
    [Tooltip("첫 피해 배율 (스킬 데미지 x 이 값)")]
    [SerializeField] private float initialDamageMultiplier = 1.0f;
    [Tooltip("유지 중 지속 피해 간격")]
    [SerializeField] private float tickInterval = 0.25f;
    [Tooltip("지속 피해 1회 배율 (스킬 데미지 x 이 값)")]
    [SerializeField] private float tickDamageMultiplier = 0.15f;
    [Tooltip("반구 바닥보다 이만큼 아래에 있는 대상은 맞지 않는다")]
    [SerializeField] private float belowGroundTolerance = 1.5f;
    [SerializeField, Min(0f)] private float initialPushDistance = 1f;

    private float pullSpeed;

    /// <summary>이번 폭발에만 블랙홀의 흡인 속도를 적용합니다.</summary>
    public void SetBlackHole(float speed)
    {
        pullSpeed = Mathf.Max(0f, speed);
    }

    [Header("Feedback")]
    [SerializeField] private bool useCameraShake = true;
    [Tooltip("폭발 전용 카메라 셰이크. 비워 두면 공용 강한 진동을 사용한다.")]
    [SerializeField] private SO_CameraShakePreset explosionShake;
    [SerializeField] private string explosionSoundName = "";

    private readonly HashSet<GameObject> initialHitTargets = new HashSet<GameObject>();
    private readonly HashSet<GameObject> hitThisTick = new HashSet<GameObject>();
    private readonly Collider[] overlapBuffer = new Collider[128];
    private float elapsed;
    private float initialCheckTimer;
    private float tickTimer;
    private bool hasPlayedFeedback;

    /// <summary>최대 반경 (연출용)</summary>
    public float Radius
    {
        get
        {
            return radius;
        }
    }

    /// <summary>현재 반경 (확장 중에는 0 → radius)</summary>
    public float CurrentRadius
    {
        get
        {
            return radius * GetExpandProgress();
        }
    }

    public float Elapsed
    {
        get
        {
            return elapsed;
        }
    }

    public float ExpandTime
    {
        get
        {
            return expandTime;
        }
    }

    public float HoldTime
    {
        get
        {
            return holdTime;
        }
    }

    public float FadeTime
    {
        get
        {
            return fadeTime;
        }
    }

    public float TotalTime
    {
        get
        {
            return expandTime + holdTime + fadeTime;
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        elapsed = 0f;
        initialCheckTimer = 0f;
        tickTimer = 0f;
        hasPlayedFeedback = false;
        initialHitTargets.Clear();
    }

    protected override void OnDisable()
    {
        base.OnDisable();

        initialHitTargets.Clear();
        hitThisTick.Clear();
        pullSpeed = 0f;
        ObjectPooler.ReturnToPool(gameObject);
    }

    protected override void Update()
    {
        base.Update();
        if (isActiveAndEnabled == false)
        {
            return;
        }

        if (hasPlayedFeedback == false)
        {
            hasPlayedFeedback = true;
            PlayFeedback();
        }

        elapsed += Time.deltaTime;
        if (pullSpeed > 0f && elapsed <= expandTime + holdTime)
        {
            PullTargets();
        }

        if (elapsed <= expandTime)
        {
            // 확장 중: 범위에 들어온 대상마다 큰 첫 피해를 한 번
            initialCheckTimer -= Time.deltaTime;
            if (initialCheckTimer <= 0f)
            {
                initialCheckTimer = Mathf.Max(0.01f, initialCheckInterval);
                CheckHit(true);
            }
        }
        else if (elapsed <= expandTime + holdTime)
        {
            // 확장 마지막 순간의 첫 피해 판정을 놓치지 않도록 한 번 더 확인한 뒤 지속 피해로 넘어간다
            if (initialCheckTimer > -1f)
            {
                initialCheckTimer = -2f;
                CheckHit(true);
                tickTimer = Mathf.Max(0.02f, tickInterval);
            }

            tickTimer -= Time.deltaTime;
            if (tickTimer <= 0f)
            {
                tickTimer = Mathf.Max(0.02f, tickInterval);
                CheckHit(false);
            }
        }

        if (elapsed >= TotalTime)
        {
            gameObject.SetActive(false);
        }
    }

    private float GetExpandProgress()
    {
        if (expandTime <= 0f)
        {
            return 1f;
        }

        float t = Mathf.Clamp01(elapsed / expandTime);
        float inverse = 1f - t;
        return 1f - inverse * inverse * inverse;
    }

    /// <summary>
    /// isInitial이 true면 아직 첫 피해를 받지 않은 대상에게만 큰 피해, false면 범위 안 모든 대상에게 지속 피해.
    /// </summary>
    private void CheckHit(bool isInitial)
    {
        if (cachedDamageData != null)
        {
            cachedDamageData.hitData.Reaction = isInitial && pullSpeed <= 0f
                ? HitReactionType.Knockback : HitReactionType.Light;
            cachedDamageData.hitData.PushDistance = isInitial && pullSpeed <= 0f ? initialPushDistance : 0f;
            cachedDamageData.hitData.Distance = 0f;
        }
        Vector3 center = transform.position;
        float currentRadius = Mathf.Max(CurrentRadius, radius * 0.3f);
        int count = Physics.OverlapSphereNonAlloc(center, currentRadius, overlapBuffer, hitLayer, QueryTriggerInteraction.UseGlobal);
        hitThisTick.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider hit = overlapBuffer[i];
            if (hit == null)
            {
                continue;
            }

            // 콜라이더가 여러 개인 대상도 실제로 피해를 받는 오브젝트 기준으로 틱당 한 번만 때린다
            Component damagable = hit.GetComponentInParent<IDamagable>() as Component;
            if (damagable == null)
            {
                continue;
            }

            GameObject target = damagable.gameObject;
            if (hitThisTick.Add(target) == false)
            {
                continue;
            }
            if (ownerObject != null && target == ownerObject)
            {
                continue;
            }

            if (IsFriendlyFire(target))
            {
                continue;
            }

            if (hit.bounds.max.y < center.y - belowGroundTolerance)
            {
                continue;
            }

            if (isInitial)
            {
                if (initialHitTargets.Add(target) == false)
                {
                    continue;
                }

                DealDamage(target, hit.ClosestPoint(center), initialDamageMultiplier);
            }
            else
            {
                DealDamage(target, hit.ClosestPoint(center), tickDamageMultiplier);
            }
        }
    }

    private void PlayFeedback()
    {
        if (useCameraShake && MovableCameraShaker.Instance != null)
        {
            if (explosionShake != null)
            {
                MovableCameraShaker.Instance.PlayPreset(explosionShake);
            }
            else
            {
                MovableCameraShaker.Instance.PlayHitImpulse(true);
            }
        }

        if (string.IsNullOrEmpty(explosionSoundName) == false)
        {
            SoundManager.Instance.SafeInvoke(v => v.PlaySFX(explosionSoundName));
        }
    }

    /// <summary>넉백 저항과 벽 판정을 유지하는 기존 이동 경로로 중심을 향해 당깁니다.</summary>
    private void PullTargets()
    {
        int count = Physics.OverlapSphereNonAlloc(transform.position, CurrentRadius, overlapBuffer, hitLayer);
        hitThisTick.Clear();
        for (int i = 0; i < count; i++)
        {
            Character target = overlapBuffer[i].GetComponentInParent<Character>();
            if (target == null || hitThisTick.Add(target.gameObject) == false || IsFriendlyFire(target.gameObject))
            {
                continue;
            }
            StateComponent state = target.GetComponent<StateComponent>();
            if (state != null && (state.EffectiveReactionResistance & HitReactionResistance.Knockback) != 0)
            {
                continue;
            }
            Vector3 offset = target.transform.position - transform.position;
            offset.y = 0f;
            float distance = Mathf.Min(Mathf.Max(0f, offset.magnitude - 0.3f), pullSpeed * Time.deltaTime);
            target.GetComponent<LaunchComponent>().SafeInvoke(launch => launch.ApplyHitPush(
                null, target.transform.position + offset, distance, Mathf.Max(Time.deltaTime, Time.fixedDeltaTime)));
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.7f, 1f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, radius);
    }
#endif
}
