using UnityEngine;

public static class DamageCalculator
{
    private readonly static float CONST_DEFNSE = 100.0f;
    private static int GLOBAL_ATTACK_ID_COUNTER = 0;

    private static int GetNextAttackInstanceID()
    {
        if (GLOBAL_ATTACK_ID_COUNTER >= int.MaxValue)
        {
            GLOBAL_ATTACK_ID_COUNTER = 0;
        }

        return GLOBAL_ATTACK_ID_COUNTER++;
    }

    public static DamageEvent GetMyDamageEvent(StatusComponent status, DamageData data,
        bool bFirstHit = false, bool bExtraCrit = false, float multiplier = 1.0f)
    {
        float attack = status.GetStatusValue(StatusType.ATTACK);
        float rawCritRatio = status.GetStatusValue(StatusType.CRIT_RATIO) + (data.SpecialBulletMode == 6 ? 1f : 0f);
        float critRatio = Mathf.Clamp01(rawCritRatio);
        float critDmg = status.GetStatusValue(StatusType.CRIT_DMG);
        if (status.GetStatusValue(StatusType.CRIT_OVERFLOW) > 0f)
        {
            critDmg += Mathf.Max(0f, rawCritRatio - 1f);
        }
        bool crit = false;

        float result = data.baseDamage + (attack * data.statCoefficient);
        result *= multiplier;

        // 배율이 누락된 공격은 일반 피해를 유지하고 치명타로 처리하지 않습니다.
        if (result > 0f && critDmg > 1f && data.CannotCrit == false)
        {
            crit = bExtraCrit || (critRatio > 0f && Random.value < critRatio);
        }

        if (crit)
        {
            result *= critDmg;
        }

        DamageEvent evt = new DamageEvent(result, crit, bFirstHit, data.hitData);
        evt.AttackInstanceID = GetNextAttackInstanceID();
        evt.IsBasicAttack = data.IsBasicAttack;
        evt.IsSubAction = data.IsSubAction;
        evt.IsJustEvadeCounter = data.IsJustEvadeCounter;
        evt.SuppressRecordTriggers = data.SuppressRecordTriggers;
        evt.SpecialBulletMode = data.SpecialBulletMode;
        evt.MagicBullets = data.MagicBullets;
        evt.SkillTags = data.SkillTags;
        if (evt.IsBasicAttack)
        {
            evt.BaseDamage *= Mathf.Max(0f, 1f + status.GetStatusValue(StatusType.BASIC_DAMAGE_BONUS));
        }

        evt.IgnoreDefenseRate = data.ignoreDefenseRate;
        return evt;
    }

    public static float CalcDamage(StatusComponent status, DamageEvent damageEvent)
    {
        if (status == null || damageEvent == null)
        {
            return 0.0f;
        }

        float resultDamage = damageEvent.BaseDamage;
        float defense = status.GetStatusValue(StatusType.DEFENSE);
        float multiplier = 1.0f; // 데미지 증폭
        if (damageEvent.DamageAmp > 0.0f)
        {
            multiplier *= damageEvent.DamageAmp;
        }

        // 잃은 체력 비례 데미지
        float missingHPDamage = 0.0f;
        if (damageEvent.MissingHPRatio > 0.0f)
        {
            float mx = status.GetMaxHP();
            float curhp = status.GetCurrentHP();
            float missingHP = mx - curhp;
            missingHPDamage = missingHP * damageEvent.MissingHPRatio;
            resultDamage += missingHPDamage;
        }

        // 최대 체력 비례 데미지
        if (damageEvent.MaxHPRatio > 0.0f)
        {
            resultDamage += status.GetMaxHP() * damageEvent.MaxHPRatio;
        }

        // 이후의 방어력과 증감 배율은 모든 피해에 똑같이 곱해지므로 비율은 그대로 유지됩니다.
        damageEvent.MissingHPDamageShare = resultDamage > 0.0f ? missingHPDamage / resultDamage : 0.0f;

        // 방어 무시
        if (damageEvent.IgnoreDefenseRate > 0f)
        {
            defense *= (1.0f - damageEvent.IgnoreDefenseRate);
        }

        //최소 방어력 제한
        // 💡 [비율 관통 적용] 방어력 무시 비율만큼 피격자의 방어력을 깎아버립니다. (0.0 ~1.0)
        defense = Mathf.Max(defense, -1.0f * CONST_DEFNSE + 0.001f);

        if (damageEvent.IgnoreDefenseRate >= 1.0f)
        {
            return resultDamage * multiplier;
        }

        // 데미지 계산 공식
        // 피해 감소율 = 피격자 방어력 / (방어 상수 + 피격자 방어력)
        float ratio = defense / (CONST_DEFNSE + defense);

        return (resultDamage * (1 - ratio)) * multiplier;
    }
}
