using System;
using UnityEngine;

public enum RefractingLaserStep
{
    Track, // 조준선이 대상을 따라갑니다.
    Lock,  // 경로를 고정하고 발사를 경고합니다.
    Fire,  // 고정한 경로로 발사합니다.
}

/// <summary>굴절 레이저의 조준·고정·발사 중 한 단계를 실행합니다. 단계 길이는 페이즈 전환 모듈이 정합니다.</summary>
[Serializable]
[ModuleCategory("Monster/Refracting Laser")]
public sealed class Module_RefractingLaser : SkillModule
{
    public RefractingLaserStep step;
    [Tooltip("조준할 때 굴절시켜 대상을 맞힐 수 있는 결정을 먼저 노립니다.")]
    public bool preferCrystal;
    [Tooltip("발사 단계에서 사용하는 피해입니다.")]
    public DamageData damageData = new();

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (owner == null || owner.TryGetComponent<RefractingLaserComponent>(out var laser) == false)
        {
            return;
        }

        GameObject target = MonsterSkillMotion.GetTarget(owner);
        switch (step)
        {
            case RefractingLaserStep.Track:
                if (target != null)
                {
                    laser.BeginAim(target.transform.position, preferCrystal);
                }
                break;
            case RefractingLaserStep.Lock:
                laser.Lock();
                break;
            case RefractingLaserStep.Fire:
                laser.Fire(owner, target, damageData);
                break;
        }
    }

    public override void Update(Character owner, ActiveSkill skill, PhaseSkill phase, float deltaTime)
    {
        if (step != RefractingLaserStep.Track)
        {
            return;
        }

        GameObject target = MonsterSkillMotion.GetTarget(owner);
        if (target != null && owner.TryGetComponent<RefractingLaserComponent>(out var laser))
        {
            laser.Track(target.transform.position);
        }
    }

    /// <summary>발사를 마쳤거나 도중에 끊기면 선을 지웁니다.</summary>
    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        if (step == RefractingLaserStep.Fire || skill.IsEnding)
        {
            owner.SafeInvoke(value => value.GetComponent<RefractingLaserComponent>())
                .SafeInvoke(laser => laser.Hide());
        }
    }

    public override SkillModule Clone()
    {
        var clone = (Module_RefractingLaser)base.Clone();
        clone.damageData = damageData?.Clone() ?? new DamageData();
        return clone;
    }
}
