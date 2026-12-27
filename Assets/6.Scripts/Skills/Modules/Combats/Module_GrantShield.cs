using System;
using UnityEngine;

/// <summary>
/// 시전자에게 피해 흡수 보호막을 부여합니다. 흡수량은 스킬 레벨의 피해 데이터(기본값 + 공격력 계수),
/// 유지시간은 스킬 레벨의 duration을 사용합니다.
/// </summary>
[ModuleCategory("Combat/Grant Shield")]
[Serializable]
public class Module_GrantShield : SkillModule
{
    [Tooltip("보호막 효과 정의 (SO_Buff_Shield)")]
    public SO_BaseEffect definition;

    [Tooltip("보호막이 유지되는 동안 따라다닐 연출의 풀 태그")]
    public string visualName;

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (owner == null || skill == null || skill.damageData == null || EffectManager.Instance == null ||
            owner.TryGetComponent<EffectComponent>(out var effects) == false)
        {
            return;
        }

        float attack = owner.Status != null ? owner.Status.GetStatusValue(StatusType.ATTACK) : 0f;
        float amount = skill.damageData.baseDamage + attack * skill.damageData.statCoefficient;
        float duration = skill.Runtime.Spawn.Lifetime;
        if (amount <= 0f || duration <= 0f)
        {
            return;
        }

        // 같은 ID는 시간만 갱신되므로, 남은 보호막을 걷어 내고 흡수량을 새로 채웁니다.
        string effectID = $"Skill_Shield_{skill.SkillID}";
        effects.RemoveEffect(effectID);

        var shield = new RecordShieldEffect(effectID, definition, amount, duration)
        {
            FxIcon = skill.Icon
        };
        EffectManager.Instance.RegisterEffect(owner.gameObject, owner.gameObject, shield);
        EffectBoundVisual.Spawn(visualName, owner.gameObject, shield);
    }
}
