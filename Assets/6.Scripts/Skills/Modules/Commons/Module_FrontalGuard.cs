using System;

/// <summary>페이즈가 유지되는 동안 정면 방어를 켭니다. 공격이 끊기면 방어도 함께 풀립니다.</summary>
[Serializable]
[ModuleCategory("Monster/Frontal Guard")]
public sealed class Module_FrontalGuard : SkillModule
{
    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        owner.SafeInvoke(value => value.GetComponent<FrontalGuardComponent>())
            .SafeInvoke(guard => guard.BeginGuard());
    }

    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        owner.SafeInvoke(value => value.GetComponent<FrontalGuardComponent>())
            .SafeInvoke(guard => guard.EndGuard());
    }
}
