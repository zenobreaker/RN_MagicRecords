using UnityEngine;

/// <summary>
/// 스탯을 낮추는 디버프입니다. 적용·원상복구는 StatBuffEffect와 같고 디버프로 분류됩니다.
/// </summary>
public sealed class StatDebuffEffect : StatBuffEffect
{
    public StatDebuffEffect(string id, float duration, StatModifier modifier,
        SO_BaseEffect definition, string displayName)
        : base(id, duration, modifier, definition, displayName, BuffStackPolicy.REFRESH_ONLY)
    {
        Type = EffectType.DEBUFF;
    }
}
