using System.Collections.Generic;
using UnityEngine;

public class RadialAoEProjectile : BaseProjectile
{
    [Header("Radial Settings")]
    [SerializeField] private int shardCount = 8;

    [Tooltip("각 얼음 파편이 차지하는 각도")]
    [Range(0f, 90f)]
    [SerializeField] private float shardAngle = 20f;

    [Tooltip("판정이 시작되는 중심 거리")]
    [SerializeField] private float innerRadius = 0f;

    [Tooltip("판정 최대 거리")]
    [SerializeField] private float maxRadius = 7f;

    [Tooltip("공격 방향 전체 회전")]
    [SerializeField] private float rotationOffset = 0f;

    [Header("Expansion")]
    [SerializeField] private float expandDuration = 0.5f;
    [SerializeField, Min(0f), Tooltip("피해 확장이 끝나도 남아 있는 파티클을 표시하는 오브젝트 수명입니다.")]
    private float lifeTime = 2f;

    [SerializeField]
    private AnimationCurve expandCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Hit")]
    [SerializeField] private LayerMask hitLayer;

    [SerializeField] private bool multiHit = false;
    [Tooltip("지속 장판의 데미지 간격")]
    [SerializeField] private float tickRate = 0.2f;
    [Tooltip("확장 중 적을 검사하는 간격")]
    [SerializeField] private float hitCheckRate = 0.05f;


    private float currentRadius;
    private float expandTimer;
    private float tickTimer;
    private float hitCheckTimer;
    private float lifeTimer;
    private bool damageFinished;

    private readonly HashSet<GameObject> hitTargets = new();

    protected override void OnEnable()
    {
        base.OnEnable();

        currentRadius = 0f;
        expandTimer = 0f;
        tickTimer = 0f;
        hitCheckTimer = 0;
        lifeTimer = Mathf.Max(lifeTime, expandDuration);
        damageFinished = false;

        hitTargets.Clear();
    }

    protected override void OnDisable()
    {
        base.OnDisable();

        ObjectPooler.ReturnToPool(this.gameObject);
    }

    protected override void Update()
    {
        base.Update();
        if (isActiveAndEnabled == false)
        {
            return;
        }

        if (damageFinished == false)
        {
            UpdateExpansion();
            hitCheckTimer -= Time.deltaTime;
            bool reachedMaxRadius = expandTimer >= expandDuration;
            if (hitCheckTimer <= 0f || reachedMaxRadius)
            {
                hitCheckTimer = hitCheckRate;
                CheckRadialHit();
            }

            if (multiHit)
            {
                tickTimer -= Time.deltaTime;
                if (tickTimer <= 0f)
                {
                    tickTimer = tickRate;
                    hitTargets.Clear();
                }
            }
            damageFinished = reachedMaxRadius;
        }

        // 확장 마지막 프레임의 판정을 마친 뒤에는 시각 효과만 남깁니다.
        lifeTimer -= Time.deltaTime;
        if (lifeTimer <= 0f)
        {
            gameObject.SetActive(false);
        }
    }

    private void UpdateExpansion()
    {
        expandTimer += Time.deltaTime;

        float normalized =
            expandDuration <= 0f
                ? 1f
                : Mathf.Clamp01(expandTimer / expandDuration);

        currentRadius =
            Mathf.Lerp(
                innerRadius,
                maxRadius,
                expandCurve.Evaluate(normalized)
            );
    }

    private void CheckRadialHit()
    {
        Collider[] hits = Physics.OverlapSphere(
            transform.position,
            currentRadius,
            hitLayer
        );

        foreach (Collider hit in hits)
        {
            if (IsFriendlyFire(hit.gameObject))
            {
                continue;
            }

            if (ownerObject != null &&
                hit.gameObject == ownerObject)
            {
                continue;
            }

            if (multiHit == false && hitTargets.Contains(hit.gameObject))
            {
                continue;
            }

            if (IsInsideRadialAttack(hit.transform.position) == false)
            {
                continue;
            }

            DealDamage(
                hit.gameObject,
                hit.ClosestPoint(transform.position)
            );

            if (multiHit == false)
            {
                hitTargets.Add(hit.gameObject);
            }
        }
    }

    private bool IsInsideRadialAttack(Vector3 targetPosition)
    {
        Vector3 offset = targetPosition - transform.position;

        // The warning and effect rotate with the caster. Test in that same frame,
        // rather than leaving the damage sectors fixed to world north.
        offset = Quaternion.Inverse(transform.rotation) * offset;

        // Y축 제거
        offset.y = 0f;

        float distance = offset.magnitude;

        // 중심부 / 최대거리 검사
        if (distance < innerRadius)
        {
            return false;
        }

        if (distance > currentRadius)
        {
            return false;
        }

        if (shardCount <= 0)
        {
            return false;
        }

        if (distance <= 0.001f)
        {
            return true;
        }

        float targetAngle =
            Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;

        targetAngle = NormalizeAngle(targetAngle);

        float sectorSize = 360f / shardCount;

        for (int i = 0; i < shardCount; i++)
        {
            float centerAngle =
                rotationOffset + sectorSize * i;

            centerAngle = NormalizeAngle(centerAngle);

            float delta =
                Mathf.Abs(
                    Mathf.DeltaAngle(
                        targetAngle,
                        centerAngle
                    )
                );

            if (delta <= shardAngle * 0.5f)
            {
                return true;
            }
        }

        return false;
    }

    private float NormalizeAngle(float angle)
    {
        angle %= 360f;

        if (angle < 0f)
        {
            angle += 360f;
        }

        return angle;
    }

#if UNITY_EDITOR

    private void OnDrawGizmosSelected()
    {
        DrawRadialGizmo();
    }

    private void DrawRadialGizmo()
    {
        if (shardCount <= 0)
        {
            return;
        }

        Vector3 origin = transform.position;

        float sectorSize = 360f / shardCount;

        for (int i = 0; i < shardCount; i++)
        {
            float centerAngle =
                rotationOffset + sectorSize * i;

            float halfAngle = shardAngle * 0.5f;

            Vector3 left =
                transform.rotation * Quaternion.Euler(0f, centerAngle - halfAngle, 0f)
                * Vector3.forward;

            Vector3 right =
                transform.rotation * Quaternion.Euler(0f, centerAngle + halfAngle, 0f)
                * Vector3.forward;

            Gizmos.DrawLine(
                origin + left * innerRadius,
                origin + left * maxRadius
            );

            Gizmos.DrawLine(
                origin + right * innerRadius,
                origin + right * maxRadius
            );

            Gizmos.DrawLine(
                origin + left * maxRadius,
                origin + right * maxRadius
            );
        }
    }

#endif
}
