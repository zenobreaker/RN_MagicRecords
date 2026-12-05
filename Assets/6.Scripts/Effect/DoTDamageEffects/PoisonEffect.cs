using UnityEngine;

public class PoisonEffect
    : DoTStatusEffect
{
    public PoisonEffect(string id, string desc, float duration, float tick = 0.0f, float power = 0.0f,
        bool fixedDamage = false)
        : base(id, desc, duration, tick)
    {
        Type = EffectType.DEBUFF;
        Triggers.Add(new PeriodicTickTrigger(tickInterval));
        Actions.Add(new ApplyDamageAction(DamageType.DOT_POISON, power, fixedDamage));
    }
}

