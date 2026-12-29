using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 마탄 : 극악무도(버스터샷) 탄환. 적이나 장애물에 닿거나 사거리 끝에 도달하면
/// 그 지점 바닥에 소용돌이 반구 폭발(BusterShotExplosion)을 만들고 사라진다.
/// 탄환 자체는 피해를 주지 않고, 피해는 폭발이 준다.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class BusterShotProjectile
    : AbstractProjectile
{
    [Header("Explosion")]
    [Tooltip("폭발 오브젝트 풀 태그")]
    [SerializeField] private string explosionObjectName = "BusterShotExplosion";
    [Tooltip("폭발 전체 데미지 배율. 첫 피해/지속 피해 배율은 BusterShotExplosion에서 정한다.")]
    [SerializeField] private float explosionDamageMultiplier = 1f;
    [Tooltip("폭발할 때 재생할 효과음. 적중과 사거리 끝 폭발에 모두 적용하며, 비워 두면 재생하지 않는다.")]
    [SerializeField] private string explosionSoundName = "";
    [Tooltip("사거리 끝에 도달해도 폭발한다.")]
    [SerializeField] private bool explodeOnLifeEnd = true;   // 수명(사거리)이 다해도 폭발
    [Tooltip("폭발 위치를 바닥으로 내리기 위한 레이어")]
    [SerializeField] private LayerMask groundLayer = 1 << 7;
    [SerializeField] private float groundSearchDistance = 6f;

    private bool sourceExtraCrit;
    private float sourceMultiplier = 1f;
    private bool hasExploded;
    private float blackHolePullSpeed;
    private bool fusion;
    private float fusionDamageMultiplier = 1f;
    private Vector3 originalScale;
    private readonly HashSet<GameObject> fusionTargets = new HashSet<GameObject>();
    public float VisualScale => fusion ? transform.localScale.x / Mathf.Max(0.0001f, originalScale.x) : 1f;

    public void SetBlackHole(float pullSpeed)
    {
        blackHolePullSpeed = Mathf.Max(0f, pullSpeed);
    }

    /// <summary>폭발과 잔류 피해를 제거하고 큰 관통 탄환으로 변환합니다.</summary>
    public void SetFusion(float sizeMultiplier, float damageMultiplier)
    {
        if (fusion == false)
        {
            originalScale = transform.localScale;
        }
        fusion = true;
        fusionDamageMultiplier = damageMultiplier;
        transform.localScale = originalScale * Mathf.Max(1f, sizeMultiplier);
    }

    public override void SetDamageInfo(Character attacker, DamageData damageData, bool bExtraCrit = false, float mulitplier = 1.0f)
    {
        base.SetDamageInfo(attacker, damageData, bExtraCrit, mulitplier);

        // 폭발에 다시 넘겨줄 치명타/배율. 데미지 데이터는 폭발 시점의 cachedDamageData(패시브 변경 포함)를 넘긴다.
        sourceExtraCrit = bExtraCrit;
        sourceMultiplier = mulitplier;
    }

    protected override void OnProjectileSpawned()
    {
        hasExploded = false;
    }

    protected override void OnProjectileDespawned()
    {
        if (fusion)
        {
            transform.localScale = originalScale;
        }
        fusion = false;
        fusionDamageMultiplier = 1f;
        blackHolePullSpeed = 0f;
        fusionTargets.Clear();
        sourceExtraCrit = false;
        sourceMultiplier = 1f;
        hasExploded = false;
    }

    protected override void OnProjectileUpdate()
    {
        if (fusion || explodeOnLifeEnd == false || life <= 0f)
        {
            return;
        }

        // 다음 프레임에 수명이 끝나면 지금 폭발한다 (수명 종료 시 부모가 바로 비활성화하므로 미리 처리)
        if (curLife <= Time.deltaTime)
        {
            Explode(transform.position);
            gameObject.SetActive(false);
        }
    }

    protected override void OnTriggerEnter(Collider other)
    {
        // 적의 감지 범위 같은 트리거 볼륨에는 터지지 않는다 (피해를 받을 수 있는 트리거는 허용)
        if (other.isTrigger && other.GetComponentInParent<IDamagable>() == null)
        {
            return;
        }

        base.OnTriggerEnter(other);
    }

    protected override void ProcessHit(Collider other)
    {
        if (fusion)
        {
            Component damageable = other.GetComponentInParent<IDamagable>() as Component;
            if (damageable == null)
            {
                gameObject.SetActive(false);
                return;
            }
            GameObject target = damageable.gameObject;
            if (IsFriendlyFire(target) == false && fusionTargets.Add(target))
            {
                if (cachedDamageData != null)
                {
                    cachedDamageData.hitData.Reaction = HitReactionType.Knockback;
                    cachedDamageData.hitData.PushDistance = 1f;
                }
                DealDamage(target, other.bounds.center, fusionDamageMultiplier);
            }
            return;
        }
        Vector3 hitPoint = transform.position;
        if (collider != null)
        {
            hitPoint = collider.ClosestPoint(other.transform.position);
        }

        Explode(hitPoint);
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 지정 위치 아래 바닥에 폭발을 생성하고 탄환의 데미지 정보를 넘긴다.
    /// </summary>
    private void Explode(Vector3 position)
    {
        if (hasExploded || string.IsNullOrEmpty(explosionObjectName))
        {
            return;
        }

        hasExploded = true;
        SoundManager.Instance.SafeInvoke(v => v.PlaySFX(explosionSoundName));

        Vector3 groundPoint = FindGroundPoint(position);
        Quaternion rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        GameObject explosionObject = ObjectPooler.DeferredSpawnFromPool(explosionObjectName, groundPoint, rotation);
        if (explosionObject == null)
        {
            return;
        }

        if (explosionObject.TryGetComponent<BaseProjectile>(out BaseProjectile explosion))
        {
            if (explosion is BusterShotExplosion busterExplosion)
            {
                busterExplosion.SetBlackHole(blackHolePullSpeed);
            }
            // 탄환에 이미 적용된 특수 마탄 보정과 패시브 변경을 그대로 넘긴다.
            // 폭발에는 마탄 목록을 복사하지 않으므로 특수 마탄 보정이 두 번 적용되지 않는다.
            if (owner != null && cachedDamageData != null)
            {
                explosion.SetDamageInfo(owner, cachedDamageData, sourceExtraCrit, sourceMultiplier * explosionDamageMultiplier);
            }

            explosion.AddIgnore(ownerObject);
        }

        ObjectPooler.FinishSpawn(explosionObject);
    }

    private Vector3 FindGroundPoint(Vector3 position)
    {
        Vector3 rayOrigin = position + Vector3.up * 1f;
        if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, groundSearchDistance, groundLayer, QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }

        return position;
    }
}
