using System;
using UnityEngine;

/// <summary>반사경에서 에너지를 모은 뒤 안전지대 밖을 모두 태웁니다. 충전 중 브레이크되면 공격 없이 끝납니다.</summary>
[Serializable]
[ModuleCategory("Monster/White Night")]
public sealed class Module_WhiteNight : SkillModule
{
    [Min(0.5f)] public float chargeTime = 5f;
    public DamageData damageData = new();
    [Tooltip("충전을 시작할 때 차례로 보여 줄 대사입니다.")]
    public string[] lineKeys = Array.Empty<string>();
    public string soundName = "";
    [Tooltip("발동하는 순간 몸체에서 재생할 풀 이펙트입니다.")]
    public string effectTag = "";

    [NonSerialized] private float elapsed;
    [NonSerialized] private bool released;

    public override bool ControlsPhaseLifecycle()
    {
        return true;
    }

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        elapsed = 0f;
        released = false;
        if (owner == null || owner.TryGetComponent<HeliosComponent>(out var helios) == false)
        {
            skill.EndPhaseAndNext();
            return;
        }

        helios.BeginWhiteNight();
        ToastLines.Show(lineKeys);
    }

    public override void Update(Character owner, ActiveSkill skill, PhaseSkill phase, float deltaTime)
    {
        elapsed += deltaTime;
        if (released || elapsed < chargeTime || owner.TryGetComponent<HeliosComponent>(out var helios) == false)
        {
            return;
        }

        released = true;
        SoundManager.Instance.SafeInvoke(sound => sound.PlaySFX(soundName));
        if (string.IsNullOrEmpty(effectTag) == false)
        {
            ObjectPooler.SpawnFromPool(effectTag, owner.transform.position);
        }

        helios.ReleaseWhiteNight(owner, MonsterSkillMotion.GetTarget(owner), damageData);
        skill.EndPhaseAndNext();
    }

    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        owner.SafeInvoke(value => value.GetComponent<HeliosComponent>())
            .SafeInvoke(helios => helios.EndWhiteNight(released));
    }

    public override SkillModule Clone()
    {
        var clone = (Module_WhiteNight)base.Clone();
        clone.damageData = damageData?.Clone() ?? new DamageData();
        clone.elapsed = 0f;
        clone.released = false;
        return clone;
    }
}
