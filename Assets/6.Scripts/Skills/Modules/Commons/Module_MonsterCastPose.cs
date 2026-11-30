using System;
using UnityEngine;

/// <summary>지정 몬스터의 준비 동작을 페이즈 수명에 묶고 종료·취소 시 애니메이션 상태를 정리합니다.</summary>
[Serializable]
[ModuleCategory("Monster/Cast Pose")]
public sealed class Module_MonsterCastPose : SkillModule
{
    public string parameterName = "IsCasting";
    public string triggerName = "Casting";
    public string exitState = "Idle";
    [NonSerialized] private Animator animator;
    [NonSerialized] private bool applied;

    /// <summary>예고를 시작하면서 준비 동작을 재생합니다.</summary>
    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        animator = owner.SafeInvoke(value => value.GetComponentInChildren<Animator>());
        if (animator == null)
        {
            return;
        }

        applied = true;
        animator.SetBool(parameterName, true);
        animator.ResetTrigger(triggerName);
        animator.SetTrigger(triggerName);
    }

    /// <summary>경고가 끝나거나 공격이 취소되면 루프와 남아 있는 트리거를 함께 해제합니다.</summary>
    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        if (applied == false || animator == null)
        {
            return;
        }

        applied = false;
        animator.SetBool(parameterName, false);
        animator.ResetTrigger(triggerName);
        StateComponent state = owner.SafeInvoke(value => value.GetComponent<StateComponent>());
        if (skill.IsEnding == false && state != null && state.ActionMode &&
            string.IsNullOrEmpty(exitState) == false && animator.HasState(0, Animator.StringToHash(exitState)))
        {
            animator.CrossFade(exitState, 0.1f, 0, 0f);
        }
    }

    /// <summary>원본 모듈과 런타임 애니메이터 참조를 공유하지 않습니다.</summary>
    public override SkillModule Clone()
    {
        var clone = (Module_MonsterCastPose)base.Clone();
        clone.animator = null;
        clone.applied = false;
        return clone;
    }
}
