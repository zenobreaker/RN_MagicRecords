using System;
using UnityEngine;

/// <summary>이 페이즈의 근접 판정이 적중하면 대상 최대 체력의 고정 비율을 추가로 빼앗습니다. 회피한 공격에는 적용하지 않습니다.</summary>
[Serializable]
[ModuleCategory("Monster/Health Drain")]
public sealed class Module_HealthDrain : SkillModule
{
    [Range(0f, 1f), Tooltip("대상 최대 체력 기준으로 빼앗는 비율입니다. 방어력과 피해 감소를 무시합니다.")]
    public float maxHealthRatio = 0.02f;
    [Min(0f), Tooltip("빼앗은 체력 중 시전자가 회복하는 비율입니다. 0이면 회복하지 않습니다.")]
    public float recoverRatio = 1f;
    [Tooltip("빼앗은 체력 숫자를 기본 피해 숫자보다 위에 띄우는 높이입니다.")]
    public float textHeight = 3f;

    [NonSerialized] private BattleManager battle;
    [NonSerialized] private Character attackerCharacter;
    [NonSerialized] private ActiveSkill activeSkill;

    public override void OnPhaseEnter(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        Unsubscribe();
        battle = BattleManager.Instance;
        if (battle == null)
        {
            return;
        }

        attackerCharacter = owner;
        activeSkill = skill;
        battle.OnAttackResolved += OnAttackResolved;
    }

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
    }

    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        Unsubscribe();
    }

    private void Unsubscribe()
    {
        // 이미 파괴된 매니저의 이벤트도 해제할 수 있도록 C# 참조로 확인합니다.
        if (ReferenceEquals(battle, null) == false)
        {
            battle.OnAttackResolved -= OnAttackResolved;
        }

        battle = null;
        attackerCharacter = null;
        activeSkill = null;
    }

    /// <summary>같은 시점에 맞은 원거리 투사체는 제외하고 이번 근접 판정에 맞은 대상만 처리합니다.</summary>
    private void OnAttackResolved(GameObject attacker, GameObject target, DamageEvent damageEvent, float damage)
    {
        if (damage <= 0f || attackerCharacter == null || attacker != attackerCharacter.gameObject ||
            activeSkill.Runtime.Hit.HasHit(target) == false ||
            target.TryGetComponent<HealthPointComponent>(out var health) == false || health.Dead)
        {
            return;
        }

        float previousHealth = health.GetCurrentHP;
        health.Damage(health.GetMaxHP * maxHealthRatio);
        float drained = previousHealth - health.GetCurrentHP;
        if (drained <= 0f)
        {
            return;
        }

        AppManager.Instance.SafeInvoke(app => app.GetExploreManager())
            .SafeInvoke(explore => explore.RecordBattleDamage(attacker, target, drained, health.Dead));
        Vector3 position = target.transform.position + Vector3.up * textHeight;
        UIManager.Instance.SafeInvoke(ui => ui.DrawDamageText(
            position, drained, damageEvent, Constants.MISSING_HP_DMG_COLOR));
        if (recoverRatio > 0f)
        {
            attackerCharacter.GetComponent<HealthPointComponent>()
                .SafeInvoke(value => value.Heal(drained * recoverRatio));
        }
    }

    /// <summary>원본 모듈과 전투 이벤트 구독 상태를 공유하지 않습니다.</summary>
    public override SkillModule Clone()
    {
        var clone = (Module_HealthDrain)base.Clone();
        clone.battle = null;
        clone.attackerCharacter = null;
        clone.activeSkill = null;
        return clone;
    }
}
