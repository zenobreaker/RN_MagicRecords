using UnityEngine;

/// <summary>브레이크 동안 행동을 막고 받는 피해를 늘리는 상태입니다. 해제하거나 전이할 수 없습니다.</summary>
public sealed class BreakEffect : CrowdControlEffect
{
    public const string EffectID = "Break";
    private readonly StatModifier modifier;
    private StatusComponent status;

    // 레코드의 기절·빙결이 먼저 끝나도 브레이크가 풀리지 않도록 별도 상태를 사용합니다.
    public override StatusEffectType EffectFlag => StatusEffectType.Down;
    public override bool IsDispellable => false;
    public override bool ShowRemainingTime => true;

    public BreakEffect(float duration, float damageBonus)
        : base(EffectID, "브레이크", duration)
    {
        Type = EffectType.DEBUFF;
        Name = "브레이크";
        modifier = new StatModifier(StatusType.INCOMING_DAMAGE_BONUS, Mathf.Max(0f, damageBonus), ModifierValueType.FIXED);
    }

    public override void OnApply(GameObject target, GameObject caster)
    {
        base.OnApply(target, caster);
        status = target.GetComponent<StatusComponent>();
        status.SafeInvoke(component => component.ApplyBuff(modifier));
        target.GetComponent<StatusEffectComponent>().SafeInvoke(component => component.AddStatusEffect(EffectFlag));
    }

    public override void OnRemove()
    {
        status.SafeInvoke(component => component.RemoveBuff(modifier));
        status = null;
        // 상태 플래그는 EffectComponent가 효과를 제거하면서 함께 해제합니다.
        base.OnRemove();
    }
}
