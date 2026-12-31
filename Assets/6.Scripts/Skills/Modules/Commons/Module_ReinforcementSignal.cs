using System;
using UnityEngine;

/// <summary>페이즈가 유지되는 동안 증원 신호를 표시합니다. 공격이 끊기면 신호도 함께 꺼집니다.</summary>
[Serializable]
[ModuleCategory("Monster/Reinforcement Signal")]
public sealed class Module_ReinforcementSignal : SkillModule
{
    [Tooltip("신호 표시가 가장 빨라질 때까지의 시간입니다. 페이즈 전환 시간과 맞춥니다.")]
    public float duration = 3f;

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        owner.SafeInvoke(value => value.GetComponent<ReinforcementSignalComponent>())
            .SafeInvoke(signal => signal.BeginSignal(duration));
    }

    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        owner.SafeInvoke(value => value.GetComponent<ReinforcementSignalComponent>())
            .SafeInvoke(signal => signal.EndSignal());
    }
}
