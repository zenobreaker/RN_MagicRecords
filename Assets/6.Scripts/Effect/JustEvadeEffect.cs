using UnityEngine;

/// <summary>저스트 회피 직후 다음 피해 스킬 한 번을 강화하는 버프입니다.</summary>
public sealed class JustEvadeEffect : BaseEffect
{
    public const string EffectID = "JustEvade";
    private readonly float damageBonus;

    public override bool ShowRemainingTime => true;

    public JustEvadeEffect(float damageBonus, float duration, Sprite icon)
        : base(EffectID, "저스트 회피", duration)
    {
        this.damageBonus = Mathf.Max(0f, damageBonus);
        Type = EffectType.BUFF;
        Name = "저스트 회피";
        FxIcon = icon;
    }

    /// <summary>버프가 있으면 소모하고 이번 시전의 피해 배율에 반영합니다.</summary>
    public static void ConsumeForCast(Character owner, SkillRuntimeContext runtime)
    {
        if (owner == null || runtime == null || owner.TryGetComponent<EffectComponent>(out var effects) == false ||
            effects.HasEffect(EffectID) is JustEvadeEffect == false)
        {
            return;
        }

        var effect = (JustEvadeEffect)effects.HasEffect(EffectID);
        // 충전 배율 모듈이 Combat 배율을 덮어쓰므로 시전 기본 배율에 적용합니다.
        runtime.Base.DamageMultiplier *= 1f + effect.damageBonus;
        runtime.Combat.IsJustEvadeCounter = true;
        effects.RemoveEffect(effect, true);
    }
}
