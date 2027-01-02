using System;
using UnityEngine;

/// <summary>예고 표시가 끝난 자리에서 대상에게 한 번 피해를 줍니다. 시전자가 이미 다른 곳으로 이동했어도 예고한 자리를 공격합니다.</summary>
[Serializable]
[ModuleCategory("Monster/Area Strike")]
public sealed class Module_AreaStrike : SkillModule
{
    private const float TargetRadius = 0.4f;

    public WarningSignType shape = WarningSignType.Circle;
    [Min(0.1f), Tooltip("원과 부채꼴의 반경입니다.")]
    public float radius = 3f;
    [Range(0f, 360f)] public float fanAngle = 180f;
    [Tooltip("직사각형의 폭과 길이입니다.")]
    public Vector2 rectSize = new Vector2(1.5f, 8f);
    [Tooltip("켜면 직사각형의 시작점이 아니라 중심을 예고 위치로 봅니다.")]
    public bool rectFromCenter;
    public DamageData damageData = new();
    public string soundName = "sfx_mon_bodyslam_hit";
    [Tooltip("공격한 자리에 재생할 풀 이펙트입니다. 비워 두면 재생하지 않습니다.")]
    public string effectTag = "";

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (owner != null)
        {
            Strike(owner, owner.transform.position, owner.transform.rotation);
        }
    }

    public override void OnChainNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill, SkillChainContext context)
    {
        if (owner != null)
        {
            Strike(owner, context.Position, context.Rotation);
        }
    }

    private void Strike(Character owner, Vector3 position, Quaternion rotation)
    {
        SoundManager.Instance.SafeInvoke(sound => sound.PlaySFX(soundName));
        if (string.IsNullOrEmpty(effectTag) == false)
        {
            ObjectPooler.SpawnFromPool(effectTag, position + Vector3.up * 0.3f);
        }

        GameObject target = MonsterSkillMotion.GetTarget(owner);
        if (target == null)
        {
            return;
        }

        Vector3 local = Quaternion.Inverse(rotation) * (target.transform.position - position);
        local.y = 0f;
        if (Contains(local))
        {
            CombatHelper.ApplyDamage(owner, damageData, target, target.transform.position);
        }
    }

    private bool Contains(Vector3 local)
    {
        switch (shape)
        {
            case WarningSignType.Rectangle:
                float depth = rectFromCenter ? local.z + rectSize.y * 0.5f : local.z;
                return Mathf.Abs(local.x) <= rectSize.x * 0.5f + TargetRadius &&
                    depth >= -TargetRadius && depth <= rectSize.y + TargetRadius;
            case WarningSignType.Fan:
                return local.magnitude <= radius + TargetRadius &&
                    Vector3.Angle(Vector3.forward, local) <= fanAngle * 0.5f;
            default:
                return local.magnitude <= radius + TargetRadius;
        }
    }

    public override SkillModule Clone()
    {
        var clone = (Module_AreaStrike)base.Clone();
        clone.damageData = damageData?.Clone() ?? new DamageData();
        return clone;
    }
}
