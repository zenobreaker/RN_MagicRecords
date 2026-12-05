using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 탐사 이벤트에서 예약한 버프·디버프를 다음 전투 시작 시 플레이어에게 적용합니다.
/// </summary>
public sealed partial class ExploreManager
{
    // EffectManager에 등록된 SO_BaseEffect ID와 일치해야 합니다.
    private const string DEBUFF_BLEED = "Bleed";
    private const string DEBUFF_BURN = "Burn";
    private const string DEBUFF_POISON = "Poison";
    private const string DEBUFF_CURSE = "Curse";
    private const string DEBUFF_MOVE_SPEED = "Debuff_MoveSpeed";
    private const string DEBUFF_DEFENSE = "Debuff_Defense";
    private const string DEBUFF_ATTACK = "Debuff_Attack";
    private const string DEBUFF_MANA = "Debuff_Mana";
    private const string BUFF_ATTACK = "Buff_Attack";
    private const string BUFF_DEFENSE = "Buff_Defense";
    private const string BUFF_MOVE_SPEED = "Buff_MoveSpeed";
    private const string BUFF_ATTACK_SPEED = "Buff_AttackSpeed";
    private const string BUFF_MANA = "Buff_Mana";

    // 여러 전투에 걸쳐 유지되는 이벤트 효과는 단발성 랜덤 디버프와 겹치지 않도록 별도 ID를 씁니다.
    private const string RESERVED_EFFECT_PREFIX = "Event_";

    private static readonly string[] RandomBattleDebuffIDs =
    {
        DEBUFF_BLEED,
        DEBUFF_BURN,
        DEBUFF_POISON,
        DEBUFF_CURSE,
        DEBUFF_MOVE_SPEED,
        DEBUFF_DEFENSE,
        DEBUFF_ATTACK,
    };

    private static readonly string[] RandomBattleBuffIDs =
    {
        BUFF_ATTACK,
        BUFF_DEFENSE,
        BUFF_MOVE_SPEED,
        BUFF_ATTACK_SPEED,
        BUFF_MANA,
    };

    /// <summary>다음 전투들에 적용할 스탯 효과 예약 정보입니다.</summary>
    private sealed class ReservedBattleEffect
    {
        public string definitionID;
        public int remainingBattles;
    }

    [Header("Event Battle Debuff")]
    [Tooltip("출혈·화상·중독 1중첩의 틱당 피해량")]
    [SerializeField] private float eventDebuffDotDamage = 10f;
    [Tooltip("이동 속도·방어력·공격력 감소 비율 (0.1 = 10%)")]
    [SerializeField] private float eventDebuffStatReduction = 0.1f;

    [Header("Event Battle Buff")]
    [Tooltip("공격력·방어력·이동 속도·공격 속도 증가 비율 (0.1 = 10%)")]
    [SerializeField] private float eventBuffStatIncrease = 0.1f;
    [Tooltip("마나 회복 증가·감소 비율 (0.3 = 30%)")]
    [SerializeField] private float eventManaRegenRate = 0.3f;

    private string reservedBattleDebuffID;
    private float reservedBattleDebuffDuration;
    private readonly List<ReservedBattleEffect> reservedBattleEffects = new();

    /// <summary>
    /// 무작위 디버프 하나를 골라 다음 전투 시작 시 적용하도록 예약합니다.
    /// </summary>
    public void ReserveRandomBattleDebuff(float duration)
    {
        if (duration <= 0f)
        {
            return;
        }

        reservedBattleDebuffID = RandomBattleDebuffIDs[Random.Range(0, RandomBattleDebuffIDs.Length)];
        reservedBattleDebuffDuration = duration;
    }

    /// <summary>
    /// 지정한 디버프를 다음 battleCount회의 전투 동안 적용하도록 예약합니다.
    /// </summary>
    public void ReserveBattleDebuff(EventActionParam param, int battleCount)
    {
        string definitionID = param switch
        {
            EventActionParam.MANA_REGEN_DOWN => DEBUFF_MANA,
            EventActionParam.ATTACK_DOWN => DEBUFF_ATTACK,
            EventActionParam.DEFENSE_DOWN => DEBUFF_DEFENSE,
            _ => null,
        };

        ReserveBattleEffect(definitionID, battleCount, param.ToString());
    }

    /// <summary>
    /// 버프를 다음 battleCount회의 전투 동안 적용하도록 예약합니다. RANDOM이면 버프 하나를 무작위로 고릅니다.
    /// </summary>
    public void ReserveBattleBuff(string buffParam, int battleCount)
    {
        string definitionID = buffParam switch
        {
            "RANDOM" => RandomBattleBuffIDs[Random.Range(0, RandomBattleBuffIDs.Length)],
            "ATTACK_UP" => BUFF_ATTACK,
            "DEFENSE_UP" => BUFF_DEFENSE,
            "MOVE_SPEED_UP" => BUFF_MOVE_SPEED,
            "ATTACK_SPEED_UP" => BUFF_ATTACK_SPEED,
            "MANA_REGEN" => BUFF_MANA,
            "MANA_REGEN_UP" => BUFF_MANA,
            _ => null,
        };

        ReserveBattleEffect(definitionID, battleCount, buffParam);
    }

    private void ReserveBattleEffect(string definitionID, int battleCount, string sourceParam)
    {
        if (string.IsNullOrEmpty(definitionID))
        {
            Debug.LogWarning($"[ExploreManager] 지원하지 않는 이벤트 버프·디버프입니다: {sourceParam}");
            return;
        }

        int count = Mathf.Max(1, battleCount);
        foreach (ReservedBattleEffect reserved in reservedBattleEffects)
        {
            // 같은 효과를 다시 받으면 남은 전투 횟수를 더 긴 쪽으로 갱신합니다.
            if (reserved.definitionID == definitionID)
            {
                reserved.remainingBattles = Mathf.Max(reserved.remainingBattles, count);
                return;
            }
        }

        reservedBattleEffects.Add(new ReservedBattleEffect
        {
            definitionID = definitionID,
            remainingBattles = count,
        });
    }

    /// <summary>
    /// 예약된 이벤트 버프·디버프를 플레이어에게 적용합니다.
    /// 단발성 디버프는 예약을 비우고, 여러 전투 효과는 남은 횟수를 하나 줄입니다.
    /// </summary>
    public void ApplyReservedBattleEffects(Player player)
    {
        if (player == null)
        {
            return;
        }

        EffectManager effectManager = EffectManager.Instance;
        if (effectManager == null)
        {
            return;
        }

        ApplyReservedRandomDebuff(effectManager, player);

        for (int i = reservedBattleEffects.Count - 1; i >= 0; i--)
        {
            ReservedBattleEffect reserved = reservedBattleEffects[i];
            if (effectManager.TryGetEffectDefinition(reserved.definitionID, out SO_BaseEffect definition))
            {
                BaseEffect effect = CreateReservedStatEffect(reserved.definitionID, definition);
                if (effect != null)
                {
                    // 전투 종료 시 UnregisterAllEffects가 효과를 정리합니다.
                    effectManager.RegisterEffect(player.gameObject, null, effect);
                }
            }
            else
            {
                Debug.LogWarning($"[ExploreManager] 이벤트 효과 정의를 찾을 수 없습니다: {reserved.definitionID}");
            }

            reserved.remainingBattles--;
            if (reserved.remainingBattles <= 0)
            {
                reservedBattleEffects.RemoveAt(i);
            }
        }
    }

    private void ApplyReservedRandomDebuff(EffectManager effectManager, Player player)
    {
        if (string.IsNullOrEmpty(reservedBattleDebuffID))
        {
            return;
        }

        string debuffID = reservedBattleDebuffID;
        float duration = reservedBattleDebuffDuration;
        reservedBattleDebuffID = null;
        reservedBattleDebuffDuration = 0f;

        if (effectManager.TryGetEffectDefinition(debuffID, out SO_BaseEffect definition) == false)
        {
            Debug.LogWarning($"[ExploreManager] 이벤트 디버프 정의를 찾을 수 없습니다: {debuffID}");
            return;
        }

        BaseEffect effect = CreateBattleDebuff(debuffID, definition, duration);
        if (effect == null)
        {
            return;
        }

        // 스스로에게 거는 효과로 처리되지 않도록 시전자를 비워 적중 레코드가 반응하지 않게 합니다.
        effectManager.RegisterEffect(player.gameObject, null, effect);
    }

    private BaseEffect CreateBattleDebuff(string debuffID, SO_BaseEffect definition, float duration)
    {
        float tick = Mathf.Max(0.01f, definition.tickInterval);
        switch (debuffID)
        {
            case DEBUFF_MOVE_SPEED:
                return CreateStatDebuff(debuffID, definition, duration, StatusType.MOVESPEED, "이동 속도 감소");
            case DEBUFF_DEFENSE:
                return CreateStatDebuff(debuffID, definition, duration, StatusType.DEFENSE, "방어력 감소");
            case DEBUFF_ATTACK:
                return CreateStatDebuff(debuffID, definition, duration, StatusType.ATTACK, "공격력 감소");
            case DEBUFF_POISON:
            {
                // 기본 중독은 최대 체력 비례 피해이므로 이벤트 디버프는 고정 피해로 생성합니다.
                var poison = new PoisonEffect(debuffID, definition.description, duration, tick,
                    eventDebuffDotDamage, true);
                poison.FxIcon = definition.icon;
                poison.FxObject = definition.vfxObject;
                return poison;
            }
            default:
                return EffectFactory.CreateDotStatusEffect(debuffID, definition.description, duration,
                    definition, tick, eventDebuffDotDamage);
        }
    }

    private BaseEffect CreateStatDebuff(string debuffID, SO_BaseEffect definition, float duration,
        StatusType statusType, string displayName)
    {
        var modifier = new StatModifier(statusType, -Mathf.Abs(eventDebuffStatReduction), ModifierValueType.PERCENT);
        return new StatDebuffEffect(debuffID, duration, modifier, definition, displayName);
    }

    /// <summary>
    /// 전투 하나 동안 유지되는(지속시간 0) 이벤트 스탯 효과를 만듭니다.
    /// </summary>
    private BaseEffect CreateReservedStatEffect(string definitionID, SO_BaseEffect definition)
    {
        string effectID = RESERVED_EFFECT_PREFIX + definitionID;
        float statRate = Mathf.Abs(eventBuffStatIncrease);
        float manaRate = Mathf.Abs(eventManaRegenRate);
        switch (definitionID)
        {
            case BUFF_ATTACK:
                return CreateStatBuff(effectID, definition, StatusType.ATTACK, statRate, ModifierValueType.PERCENT, "공격력 증가");
            case BUFF_DEFENSE:
                return CreateStatBuff(effectID, definition, StatusType.DEFENSE, statRate, ModifierValueType.PERCENT, "방어력 증가");
            case BUFF_MOVE_SPEED:
                return CreateStatBuff(effectID, definition, StatusType.MOVESPEED, statRate, ModifierValueType.PERCENT, "이동 속도 증가");
            case BUFF_ATTACK_SPEED:
                return CreateStatBuff(effectID, definition, StatusType.ATTACKSPEED, statRate, ModifierValueType.PERCENT, "공격 속도 증가");
            case BUFF_MANA:
                // 마나 회복 보너스는 기본값이 0인 가산 스탯이므로 FIXED로 더합니다.
                return CreateStatBuff(effectID, definition, StatusType.MANA_REGEN_BONUS, manaRate, ModifierValueType.FIXED, "마나 회복 증가");
            case DEBUFF_MANA:
            {
                var modifier = new StatModifier(StatusType.MANA_REGEN_BONUS, -manaRate, ModifierValueType.FIXED);
                return new StatDebuffEffect(effectID, 0f, modifier, definition, "마나 회복 감소");
            }
            case DEBUFF_ATTACK:
            {
                var modifier = new StatModifier(StatusType.ATTACK, -Mathf.Abs(eventDebuffStatReduction), ModifierValueType.PERCENT);
                return new StatDebuffEffect(effectID, 0f, modifier, definition, "공격력 감소");
            }
            case DEBUFF_DEFENSE:
            {
                var modifier = new StatModifier(StatusType.DEFENSE, -Mathf.Abs(eventDebuffStatReduction), ModifierValueType.PERCENT);
                return new StatDebuffEffect(effectID, 0f, modifier, definition, "방어력 감소");
            }
            default:
                return null;
        }
    }

    private static BaseEffect CreateStatBuff(string effectID, SO_BaseEffect definition, StatusType statusType,
        float value, ModifierValueType valueType, string displayName)
    {
        var modifier = new StatModifier(statusType, value, valueType);
        return new StatBuffEffect(effectID, 0f, modifier, definition, displayName, BuffStackPolicy.REFRESH_ONLY);
    }

    private void ClearReservedBattleDebuff()
    {
        reservedBattleDebuffID = null;
        reservedBattleDebuffDuration = 0f;
        reservedBattleEffects.Clear();
    }
}
