using System;
using UnityEngine;

/// <summary>대상을 바라보며 주위를 빠르게 돈 뒤 다음 페이즈로 넘어갑니다. 벽에 막히면 반대 방향으로 돕니다.</summary>
[Serializable]
[ModuleCategory("Movement/Orbit Target")]
public sealed class Module_OrbitTarget : SkillModule
{
    [Min(1f)] public float radius = 5f;
    [Min(0.1f)] public float speed = 14f;
    [Min(0.1f)] public float duration = 1.1f;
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
    }

    public override void Update(Character owner, ActiveSkill skill, PhaseSkill phase, float deltaTime)
    {
        elapsed += deltaTime;
        GameObject target = MonsterSkillMotion.GetTarget(owner);
        if (target == null || elapsed >= duration)
        {
            skill.EndPhaseAndNext();
            return;
        }

        Vector3 fromTarget = owner.transform.position - target.transform.position;
        fromTarget.y = 0f;
        if (fromTarget.sqrMagnitude < 0.01f)
        {
            fromTarget = -owner.transform.forward;
        }

        // 현재 각도에서 조금 앞선 원 위의 점을 쫓아, 처음 거리가 달라도 자연스럽게 원에 합류합니다.
        float lead = speed * deltaTime / radius * Mathf.Rad2Deg + 20f;
        Vector3 goal = target.transform.position + Quaternion.Euler(0f, side * lead, 0f) * fromTarget.normalized * radius;
        Vector3 offset = goal - owner.transform.position;
        offset.y = 0f;
        Vector3 step = Vector3.ClampMagnitude(offset, speed * deltaTime);
        if (MonsterSkillMotion.TryMove(owner, owner.transform.position + step) == false)
        {
            side = -side;
        }

        owner.transform.rotation = Quaternion.LookRotation(-fromTarget);
    }
}
