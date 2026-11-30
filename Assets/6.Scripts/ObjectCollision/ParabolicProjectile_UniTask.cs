using UnityEngine;
using Cysharp.Threading.Tasks;
using System.Threading;
using System;

public class ParabolicProjectile_UniTask
    : BaseProjectile
    , ITargetableEffect
{
    [Header("Parabola Settings")]
    [Tooltip("목표 지점까지 날아가는 데 걸리는 시간")]
    [SerializeField] private float flightTime = 1.0f;

    [Tooltip("궤적의 최고점 높이")]
    [SerializeField] private float arcHeight = 5.0f;

    [Tooltip("바닥에 닿았을 때 터질 이펙트(이전에 만든 AoEExplosion 프리팹)")]
    [SerializeField] private string explosionEffectName = "VFX_Explosion";
    [SerializeField] private string impactSoundName = "";

    private float cachedMultiplier = 1.0f;
    private bool cachedCrit;
    private CancellationTokenSource flightCancellation;
    private ActiveSkill trackedSkill;

    /// <summary>포격 경고와 같은 스킬 수명으로 포탄을 관리합니다.</summary>
    public void BindSkillLifetime(ActiveSkill skill)
    {
        trackedSkill = skill;
        skill.AddTrackedEffect(gameObject, untilSkillEnd: true);
    }


    public override void SetDamageInfo(Character attacker, DamageData damageData,
        bool bExtraCrit = false, float multiplier = 1.0f)
    {
        base.SetDamageInfo(attacker, damageData, bExtraCrit, multiplier);
        ownerObject = attacker;
        owner = attacker;
        cachedDamageData = damageData;
        cachedMultiplier = multiplier;
        cachedCrit = bExtraCrit;
    }

    public void SetTargetPosition(Vector3 targetPosition)
    {
        flightCancellation?.Cancel();
        flightCancellation?.Dispose();
        flightCancellation = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
        FlyAndExplodeTask(transform.position, targetPosition, flightCancellation.Token).Forget();
    }

    protected override void OnDisable()
    {
        flightCancellation?.Cancel();
        flightCancellation?.Dispose();
        flightCancellation = null;
        trackedSkill?.RemoveTrackedEffect(gameObject);
        trackedSkill = null;
        base.OnDisable();
        ObjectPooler.ReturnToPool(this.gameObject);
    }

    // 2. 비동기 흐름 제어
    private async UniTaskVoid FlyAndExplodeTask(Vector3 start, Vector3 target, CancellationToken token)
    {
        float startedAt = Time.time;
        float progress = 0f;

        // while문이 Update를 대체
        while (progress < 1f)
        {
            // 발사 프레임의 deltaTime을 선반영하지 않아 예고 시간보다 먼저 착탄하지 않습니다.
            progress = Mathf.Clamp01((Time.time - startedAt) / Mathf.Max(0.01f, flightTime));

            Vector3 currentPos = Vector3.Lerp(start, target, progress);
            currentPos.y += Mathf.Sin(progress * Mathf.PI) * arcHeight;

            Vector3 moveDir = currentPos - transform.position;
            if (moveDir != Vector3.zero)
            {
                transform.rotation = Quaternion.LookRotation(moveDir);
            }

            transform.position = currentPos;

            // 3. 다음 프레임까지 대기
            bool cancelled = await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken: token)
                .SuppressCancellationThrow();
            if (cancelled)
            {
                return;
            }
        }

        // 4. 루프가 끝났다? = 도착했다! 터져라!
        Explode();
    }

    private void Explode()
    {
        GameObject explosion = ObjectPooler.DeferredSpawnFromPool(explosionEffectName, transform);
        if (explosion != null && explosion.TryGetComponent<ISkillEffect>(out var effect))
        {
            effect.SetDamageInfo(owner, cachedDamageData, cachedCrit, cachedMultiplier);
            effect.AddIgnore(ownerObject);
        }

        // Play Sound
        {
            SoundManager.Instance.SafeInvoke(v => v.PlaySFX(impactSoundName));
        }
        ObjectPooler.FinishSpawn(explosion);
        gameObject.SetActive(false);
    }
}
