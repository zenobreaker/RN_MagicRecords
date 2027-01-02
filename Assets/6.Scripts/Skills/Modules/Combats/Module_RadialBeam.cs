using System;
using UnityEngine;

/// <summary>몸체에서 레이저를 뻗어 정해진 시간 동안 유지합니다. 회전 속도를 주면 천천히 돌며 바닥을 훑습니다.</summary>
[Serializable]
[ModuleCategory("Monster/Radial Beam")]
public sealed class Module_RadialBeam : SkillModule
{
    [Min(1)] public int beamCount = 4;
    [Min(0.05f)] public float duration = 6f;
    [Min(1f)] public float length = 24f;
    [Min(0.1f)] public float width = 1.6f;
    [Min(0f), Tooltip("초당 회전 각도입니다. 시전할 때마다 도는 방향이 무작위로 정해집니다.")]
    public float turnSpeed;
    [Min(0f), Tooltip("회전이 제 속도에 이르기까지 걸리는 시간입니다.")]
    public float turnRampTime = 1f;
    [Min(0.05f)] public float hitInterval = 0.6f;
    public DamageData damageData = new();

    [NonSerialized] private float elapsed;
    [NonSerialized] private float side;

    public override bool ControlsPhaseLifecycle()
    {
        return true;
    }

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        elapsed = 0f;
        side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        if (owner == null || owner.TryGetComponent<RadialBeamComponent>(out var beam) == false)
        {
            skill.EndPhaseAndNext();
            return;
        }

        beam.Show(beamCount, owner.transform.eulerAngles.y, length, width);
    }

    public override void Update(Character owner, ActiveSkill skill, PhaseSkill phase, float deltaTime)
    {
        if (owner.TryGetComponent<RadialBeamComponent>(out var beam) == false)
        {
            return;
        }

        elapsed += deltaTime;
        if (elapsed >= duration)
        {
            skill.EndPhaseAndNext();
            return;
        }

        float ramp = turnRampTime > 0f ? Mathf.Clamp01(elapsed / turnRampTime) : 1f;
        beam.Rotate(side * turnSpeed * ramp * deltaTime);
        beam.TryHit(owner, MonsterSkillMotion.GetTarget(owner), damageData, hitInterval);
    }

    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        owner.SafeInvoke(value => value.GetComponent<RadialBeamComponent>()).SafeInvoke(beam => beam.Hide());
    }

    public override SkillModule Clone()
    {
        var clone = (Module_RadialBeam)base.Clone();
        clone.damageData = damageData?.Clone() ?? new DamageData();
        clone.elapsed = 0f;
        return clone;
    }
}
