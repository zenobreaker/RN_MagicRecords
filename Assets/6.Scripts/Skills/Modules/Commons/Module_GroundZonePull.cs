using System;
using UnityEngine;

/// <summary>페이즈가 유지되는 동안 시전자의 장판을 밟은 플레이어를 시전자 쪽으로 끌어당깁니다.</summary>
[Serializable]
[ModuleCategory("Monster/Ground Zone Pull")]
public sealed class Module_GroundZonePull : SkillModule
{
    [Min(0.1f), Tooltip("끌려가는 속도(초당 거리)입니다.")]
    public float pullSpeed = 4f;

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        GroundZone.SetPull(owner, pullSpeed);
    }

    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        GroundZone.SetPull(owner, 0f);
    }
}
