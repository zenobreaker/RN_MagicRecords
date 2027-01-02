using System;
using UnityEngine;

/// <summary>페이즈가 유지되는 동안 시전자가 받는 피해를 늘립니다. 큰 공격 뒤의 빈틈을 만들 때 사용합니다.</summary>
[Serializable]
[ModuleCategory("Monster/Expose Weakness")]
public sealed class Module_ExposeWeakness : SkillModule
{
    [Min(0f), Tooltip("0.4이면 받는 피해가 40% 늘어납니다.")]
    public float damageBonus = 0.4f;
    [NonSerialized] private StatModifier applied;

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (applied != null || owner == null || owner.Status == null)
        {
            return;
        }

        applied = new StatModifier(StatusType.INCOMING_DAMAGE_BONUS, damageBonus, ModifierValueType.FIXED);
        owner.Status.ApplyBuff(applied);
    }

    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        if (applied == null)
        {
            return;
        }

        StatModifier modifier = applied;
        applied = null;
        owner.SafeInvoke(value => value.Status).SafeInvoke(status => status.RemoveBuff(modifier));
    }

    public override SkillModule Clone()
    {
        var clone = (Module_ExposeWeakness)base.Clone();
        clone.applied = null;
        return clone;
    }
}
