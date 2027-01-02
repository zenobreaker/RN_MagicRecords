using System;

/// <summary>반사경이 하나도 남지 않았을 때만 모두 다시 세웁니다.</summary>
[Serializable]
[ModuleCategory("Monster/Deploy Mirrors")]
public sealed class Module_DeployMirrors : SkillModule
{
    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (owner != null && owner.TryGetComponent<HeliosComponent>(out var helios) && helios.ActiveMirrorCount == 0)
        {
            helios.DeployMirrors();
        }
    }
}
