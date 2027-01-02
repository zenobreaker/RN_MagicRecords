using System;
using UnityEngine;

/// <summary>잠복해 대상을 쫓은 뒤 발밑을 예고하고 솟아오릅니다. 어떤 이유로 끊겨도 반드시 지면으로 돌아옵니다.</summary>
[Serializable]
[ModuleCategory("Monster/Burrow Ambush")]
public sealed class Module_BurrowAmbush : SkillModule
{
    [Min(0.1f)] public float chaseSpeed = 13f;
    [Min(0.1f), Tooltip("대상에게 닿지 못해도 이 시간이 지나면 그 자리에서 예고를 시작합니다.")]
    public float maximumChaseTime = 2.5f;
    [Min(0f), Tooltip("모래 흔적이 보이는 최소 시간입니다.")]
    public float minimumChaseTime = 0.7f;
    [Min(0.1f)] public float catchDistance = 0.6f;
    [Tooltip("솟아오를 자리의 예고와 피해입니다.")]
    public Module_SpawnWarningSign emergeSign = new();

    [NonSerialized] private float chaseTime;
    [NonSerialized] private bool signaled;

    public override bool ControlsPhaseLifecycle()
    {
        return true;
    }

    public override void Init(Character owner)
    {
        emergeSign.Init(owner);
    }

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        chaseTime = 0f;
        signaled = false;
        if (owner == null || owner.TryGetComponent<BurrowComponent>(out var burrow) == false)
        {
            skill.EndSkill();
            return;
        }

        burrow.Burrow();
    }

    public override void Update(Character owner, ActiveSkill skill, PhaseSkill phase, float deltaTime)
    {
        if (signaled)
        {
            return;
        }

        chaseTime += deltaTime;
        GameObject target = MonsterSkillMotion.GetTarget(owner);
        Vector3 offset = target != null ? target.transform.position - owner.transform.position : Vector3.zero;
        offset.y = 0f;
        if (offset.magnitude > catchDistance)
        {
            owner.transform.rotation = Quaternion.LookRotation(offset);
            Vector3 step = Vector3.ClampMagnitude(offset, chaseSpeed * deltaTime);
            MonsterSkillMotion.TryMove(owner, owner.transform.position + step);
        }

        bool caught = offset.magnitude <= catchDistance && chaseTime >= minimumChaseTime;
        if (caught || chaseTime >= maximumChaseTime)
        {
            signaled = true;
            emergeSign.OnNotify(owner, skill, phase);
        }
    }

    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        owner.SafeInvoke(value => value.GetComponent<BurrowComponent>()).SafeInvoke(burrow => burrow.Surface());
    }

    public override SkillModule Clone()
    {
        var clone = (Module_BurrowAmbush)base.Clone();
        clone.emergeSign = (Module_SpawnWarningSign)emergeSign.Clone();
        clone.chaseTime = 0f;
        clone.signaled = false;
        return clone;
    }
}
