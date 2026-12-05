using UnityEngine;

/// <summary>
/// 데미지를 입히는 Action
/// </summary>
public class ApplyDamageAction
    : IEffectAction
{
    private DamageType type;
    private float power;
    private bool fixedDamage;
    public float Power => power;



    /// <param name="fixedDamage">true이면 중독도 최대 체력 비례 대신 고정 피해(power * 중첩)를 줍니다.</param>
    public ApplyDamageAction(DamageType type = DamageType.NORMAL, float power = 0.0f, bool fixedDamage = false)
    {
        this.type = type;
        this.power = power;
        this.fixedDamage = fixedDamage;
    }

    public void Execute(GameObject target, GameObject caster, int stackCount)
    {
        if (target.TryGetComponent<DamageHandleComponent>(out var damageHandle) == false)
        {
            return;
        }

        float finalPower = power;

        var evt = new DamageEvent(0);
        evt.hitData.DamageType = type;

        switch (type)
        {
            case DamageType.DOT_POISON:
                evt.IgnoreDefenseRate = 1.0f;
                if (fixedDamage)
                {
                    evt.BaseDamage = finalPower * stackCount;
                }
                else
                {
                    evt.MaxHPRatio = (finalPower * stackCount) * 0.01f;
                }
                break;
            case DamageType.DOT_BURN:
                evt.IgnoreDefenseRate = 0.0f;
                evt.BaseDamage = finalPower * stackCount;
                break;
            case DamageType.DOT_BLEED:
                evt.IgnoreDefenseRate = 0.0f;
                evt.BaseDamage = finalPower * stackCount;
                break;
            case DamageType.DOT_HATERD:
                evt.IgnoreDefenseRate = 1.0f;
                evt.BaseDamage = finalPower * stackCount;
                break;
        }

        Debug.Log("DOT Call");
        damageHandle.OnDamage(caster, evt);
    }
}
