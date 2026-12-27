using UnityEngine;

/// <summary>같은 오브젝트의 투사체나 범위 공격이 적중한 적을 둔화시키고, 중심에 가까운 일반 적은 잠시 얼립니다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BaseProjectile))]
public sealed class FrostHitEffect : MonoBehaviour
{
    // 빙결 속성 탄환과 같은 서리 단계를 공유합니다. 둔화가 1단계, 빙결이 2단계입니다.
    public const string SlowEffectID = "Skill_FrostSlow";
    public const string FreezeEffectID = "Skill_FrostFreeze";

    [Header("Slow")]
    [SerializeField] private SO_BaseEffect slowDefinition;
    [SerializeField, Range(0f, 0.95f), Tooltip("이동속도 감소 비율입니다. 0.4 = 40% 감소")]
    private float slowRate = 0.4f;
    [SerializeField, Min(0.1f)] private float slowDuration = 3f;

    [Header("Freeze")]
    [SerializeField] private SO_BaseEffect freezeDefinition;
    [SerializeField, Min(0f), Tooltip("이 반경 안의 일반 적만 빙결됩니다. 엘리트와 보스는 제외합니다.")]
    private float freezeRadius = 2.5f;
    [SerializeField, Min(0.1f)] private float freezeDuration = 1.2f;
    [SerializeField, Tooltip("빙결된 적에게 붙일 연출의 풀 태그입니다.")]
    private string freezeVisualName;

    private BaseProjectile projectile;

    private void Awake()
    {
        projectile = GetComponent<BaseProjectile>();
    }

    private void OnEnable()
    {
        // 풀 반환 시 BaseProjectile이 구독을 비우므로 중복 없이 매번 다시 연결합니다.
        projectile.OnTargetHitEvent -= HandleHit;
        projectile.OnTargetHitEvent += HandleHit;
    }

    private void OnDisable()
    {
        projectile.OnTargetHitEvent -= HandleHit;
    }

    /// <summary>피해를 받은 뒤에도 살아 있는 대상에게만 냉기 효과를 적용합니다.</summary>
    private void HandleHit(GameObject target, Vector3 hitPoint)
    {
        if (target == null || EffectManager.Instance == null || projectile.Owner == null ||
            target.TryGetComponent<EffectComponent>(out _) == false ||
            (target.TryGetComponent<HealthPointComponent>(out var health) && health.Dead))
        {
            return;
        }

        GameObject caster = projectile.Owner.gameObject;
        EffectManager.Instance.RegisterEffect(target, caster, new StatDebuffEffect(SlowEffectID, slowDuration,
            new StatModifier(StatusType.MOVESPEED, -slowRate, ModifierValueType.PERCENT), slowDefinition, "둔화"));

        if (CanFreeze(target) == false)
        {
            return;
        }

        var freeze = new RecordControlEffect(FreezeEffectID, freezeDefinition, freezeDuration, StatusEffectType.Ice);
        EffectManager.Instance.RegisterEffect(target, caster, freeze);
        EffectBoundVisual.Spawn(freezeVisualName, target, freeze);
    }

    /// <summary>중심과의 수평 거리와 적 등급으로 빙결 대상을 가립니다.</summary>
    private bool CanFreeze(GameObject target)
    {
        if (IsFreezableGrade(target) == false)
        {
            return false;
        }

        Vector3 offset = target.transform.position - transform.position;
        offset.y = 0f;
        return offset.sqrMagnitude <= freezeRadius * freezeRadius;
    }

    /// <summary>엘리트와 보스를 제외한 적만 빙결됩니다.</summary>
    public static bool IsFreezableGrade(GameObject target)
    {
        return target.TryGetComponent<Enemy>(out var enemy) && enemy.Boss == false &&
            enemy.GetGrade() != MonsterGrade.ELITE && enemy.GetGrade() != MonsterGrade.BOSS;
    }
}
