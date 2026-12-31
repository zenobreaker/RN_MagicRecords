using System;

/// <summary>신호를 끝까지 보낸 몬스터 주변에 증원을 등장시킵니다.</summary>
[Serializable]
[ModuleCategory("Monster/Call Reinforcement")]
public sealed class Module_CallReinforcement : SkillModule
{
    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        owner.SafeInvoke(value => value.GetComponent<ReinforcementSignalComponent>())
            .SafeInvoke(signal => signal.CallReinforcements());
    }
}
