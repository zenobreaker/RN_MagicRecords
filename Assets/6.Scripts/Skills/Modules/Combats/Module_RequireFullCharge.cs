using System;
using UnityEngine;

/// <summary>
/// 최대 충전 조건. 충전 페이즈에서 키를 뗀 뒤 다음 페이즈 맨 앞에 두면,
/// 최대 충전에 도달하지 못한 경우 나머지 모듈(발사)을 실행하지 않고 지정한 페이즈(취소/종료)로 넘긴다.
/// 충전량에 따른 위력 증가는 없으며, 오직 "다 모았는가"만 판정한다.
/// </summary>
[ModuleCategory("Combat/Require Full Charge")]
[Serializable]
public class Module_RequireFullCharge : SkillModule
{
    private const float ChargeEpsilon = 0.0001f;

    [Tooltip("최대 충전에 못 미쳤을 때 이동할 페이즈 인덱스 (취소/종료 페이즈)")]
    public int cancelPhaseIndex = 2;

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (skill == null)
        {
            return;
        }

        if (IsFullyCharged(skill))
        {
            return;
        }

        // 같은 페이즈의 이후 모듈은 페이즈 변경 요청을 감지하고 실행되지 않는다
        if (skill.ChangePhase(cancelPhaseIndex) == false)
        {
            skill.EndSkill();
        }
    }

    public static bool IsFullyCharged(ActiveSkill skill)
    {
        if (skill == null || skill.Runtime == null || skill.Runtime.Cast == null)
        {
            return false;
        }

        if (skill.Runtime.Cast.IsInstantCast)
        {
            return true;
        }

        float maxCharge = skill.Runtime.Cast.MaxChargeTime;
        if (maxCharge <= 0f)
        {
            return true;
        }

        return skill.Runtime.Cast.ChargedTime + ChargeEpsilon >= maxCharge;
    }
}
