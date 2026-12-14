using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class PiercingDrillProjectile
    : AbstractProjectile
{
    [Header("Piercing Drill Settings")]
    [Tooltip("관통 중일 때의 속도 배율 (0.2 = 평소 속도의 20%로 감속)")]
    [SerializeField] private float drillingSpeedRatio = 0.2f;
    [Tooltip("다단히트 데미지 간격 (초)")]
    [SerializeField] private float tickInterval = 0.2f;

    // --- 내부 변수 ---
    // 드릴 상태 추적
    private HashSet<Collider> currentTargets = new HashSet<Collider>();
    private float tickTimer = 0f;
    private bool isAttached;
    private GameObject attachedTarget;
    private bool drillDefaultsCached;
    private float defaultDrillingSpeedRatio;
    private float shotSpeed;
    private readonly List<Collider> tickTargets = new List<Collider>();
    private readonly HashSet<GameObject> damagedTargets = new();

    public bool IsAttached
    {
        get
        {
            return isAttached;
        }
    }
    public float MovementSpeed
    {
        get
        {
            currentTargets.RemoveWhere(HasLeftEnemy);
            return isAttached ? 0f :
                shotSpeed * (currentTargets.Count > 0 ? drillingSpeedRatio : 1f);
        }
    }

    protected override void Awake()
    {
        base.Awake();
        CacheDrillDefaults();
    }

    private void CacheDrillDefaults()
    {
        if (drillDefaultsCached)
        {
            return;
        }

        drillDefaultsCached = true;
        defaultDrillingSpeedRatio = drillingSpeedRatio;
    }


    protected override void OnProjectileSpawned()
    {
        // 총알이 깨어날 때 드릴 전용 변수만 초기화 (리지드바디 속도 등은 부모가 해줌)
        currentTargets.Clear();
        tickTimer = 0f;
        isAttached = false;
        attachedTarget = null;
        // 풀 재사용 횟수와 무관하게 매 발사의 기준 속도를 원본 값에서 확정합니다.
        shotSpeed = DefaultForce;
        rigid.linearVelocity = transform.forward * shotSpeed;
        rigid.angularVelocity = Vector3.zero;
    }

    protected override void OnProjectileDespawned()
    {
        // 풀로 돌아갈 때 리스트 청소
        currentTargets.Clear();
        tickTargets.Clear();
        damagedTargets.Clear();
        tickTimer = 0f;
        drillingSpeedRatio = defaultDrillingSpeedRatio;
        isAttached = false;
        attachedTarget = null;
        shotSpeed = 0f;
    }

    protected override void OnProjectileUpdate()
    {
        if (isAttached)
        {
            if (attachedTarget == null || attachedTarget.activeInHierarchy == false)
            {
                gameObject.SetActive(false);
                return;
            }

            // 부착 후에는 접촉 콜라이더 목록과 무관하게 해당 적에게만 지속 피해.
            tickTimer += Time.deltaTime;
            if (tickTimer >= tickInterval)
            {
                tickTimer = 0f;
                DealDamage(attachedTarget, attachedTarget.transform.InverseTransformPoint(transform.position));
            }
            return;
        }

        currentTargets.RemoveWhere(HasLeftEnemy);
        // 1. 다단 히트 (Tick) 로직 (수명 깎는 건 부모가 해줌)
        if (currentTargets.Count > 0)
        {
            tickTimer += Time.deltaTime;
            if (tickTimer >= tickInterval)
            {
                tickTimer = 0f;
                tickTargets.Clear();
                damagedTargets.Clear();
                tickTargets.AddRange(currentTargets);
                for (int i = 0; i < tickTargets.Count && isActiveAndEnabled; i++)
                {
                    Collider target = tickTargets[i];
                    if (HasLeftEnemy(target))
                    {
                        continue;
                    }

                    Enemy enemy = target.GetComponentInParent<Enemy>();
                    if (damagedTargets.Add(enemy.gameObject) == false)
                    {
                        continue;
                    }
                    DealDamage(enemy.gameObject, enemy.transform.InverseTransformPoint(transform.position));
                    if (isAttached)
                    {
                        break;
                    }
                }
            }
        }
        else
        {
            tickTimer = 0f;
        }
    }

    /// <summary>적 이외의 물체는 타격 이펙트와 감속 처리에서 제외합니다.</summary>
    protected override void OnTriggerEnter(Collider other)
    {
        if (isActiveAndEnabled == false || IsEnemyTarget(other) == false)
        {
            return;
        }
        base.OnTriggerEnter(other);
    }

    private bool IsEnemyTarget(Collider target)
    {
        if (target == null || target.enabled == false || target.gameObject.activeInHierarchy == false)
        {
            return false;
        }
        Enemy enemy = target.GetComponentInParent<Enemy>();
        return enemy != null && IsFriendlyFire(enemy.gameObject) == false &&
            enemy.GetComponent<HealthPointComponent>().SafeInvoke(health => health.Dead) == false;
    }

    /// <summary>Exit 누락이나 적 사망 후에도 실제 접촉이 끝나면 기본 탄속으로 복원합니다.</summary>
    private bool HasLeftEnemy(Collider target)
    {
        return IsEnemyTarget(target) == false || collider == null ||
            Physics.ComputePenetration(collider, transform.position, transform.rotation,
                target, target.transform.position, target.transform.rotation, out _, out _) == false;
    }

    protected override void ProcessHit(Collider other)
    {
        if (isAttached || IsEnemyTarget(other) == false)
        {
            return;
        }
        Enemy enemy = other.GetComponentInParent<Enemy>();
        bool alreadyTouchingEnemy = false;
        foreach (Collider target in currentTargets)
        {
            if (target != null && target.GetComponentInParent<Enemy>() == enemy)
            {
                alreadyTouchingEnemy = true;
                break;
            }
        }
        // 여러 콜라이더를 가진 적도 첫 접촉 피해는 한 번만 적용합니다.
        if (currentTargets.Add(other))
        {
            if (alreadyTouchingEnemy)
            {
                return;
            }
            Vector3 hitPoint = collider.ClosestPoint(other.transform.position);
            hitPoint = enemy.transform.InverseTransformPoint(hitPoint);

            DealDamage(enemy.gameObject, hitPoint);
        }
    }


    private void FixedUpdate()
    {
        if (rigid == null)
        {
            return;
        }

        // 부착 중에는 관통 속도 복원 로직이 다시 탄두를 밀어내지 않도록 합니다.
        if (isAttached)
        {
            rigid.linearVelocity = Vector3.zero;
            rigid.angularVelocity = Vector3.zero;
            return;
        }

        // 유도 방향은 유지하고, 이번 발사의 속도를 기준으로 감속합니다.
        Vector3 direction = rigid.linearVelocity.sqrMagnitude > 0f
            ? rigid.linearVelocity.normalized : transform.forward;
        rigid.linearVelocity = direction * MovementSpeed;
    }


    private void OnTriggerExit(Collider other)
    {
        if (isAttached)
        {
            return;
        }

        // 완전히 뚫고 지나가면 목록에서 제거 (속도 원상복구용)
        if (currentTargets.Contains(other))
        {
            currentTargets.Remove(other);
        }
    }

    public void SetDrilingSpeedRatio(float ratio)
    {
        CacheDrillDefaults();
        drillingSpeedRatio = Mathf.Clamp01(ratio);
    }

    public void AttachToTarget(GameObject target)
    {
        if (isAttached || target == null)
        {
            return;
        }

        isAttached = true;
        attachedTarget = target;
        tickTimer = 0f;
        if (rigid != null)
        {
            rigid.linearVelocity = Vector3.zero;
            rigid.angularVelocity = Vector3.zero;
        }
    }
}
