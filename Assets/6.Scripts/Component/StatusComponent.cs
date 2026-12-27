using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.PlayerLoop;


[System.Serializable]
public class StatusValue
{
    public float baseValue;
    public bool IgnoreNegativeModifiers;
    public bool IgnorePositiveModifiers;
    private readonly List<StatModifier> modifiers = new();
    private float finalValue;
    private bool isDirty = true;

    public float FinalValue
    {
        get
        {
            if (isDirty)
            {
                Recalculate();
            }

            return finalValue;
        }
    }

    public void Set(float baseVal = 0.0f)
    {
        baseValue = baseVal;
        isDirty = true;
    }

    public void AddModifier(StatModifier modifier)
    {
        modifiers.Add(modifier);
        isDirty = true;
    }

    public void RemoveModifier(StatModifier modifier)
    {
        modifiers.Remove(modifier);
        isDirty = true;
    }

    private void Recalculate()
    {
        float result = baseValue;

        foreach (var mod in modifiers)
        {
            if ((IgnoreNegativeModifiers && mod.value < 0f) || (IgnorePositiveModifiers && mod.value > 0f))
            {
                continue;
            }
            if (mod.valueType == ModifierValueType.FIXED)
            {
                result += mod.value;
            }
        }

        foreach (var mod in modifiers)
        {
            if ((IgnoreNegativeModifiers && mod.value < 0f) || (IgnorePositiveModifiers && mod.value > 0f))
            {
                continue;
            }
            if (mod.valueType == ModifierValueType.PERCENT)
            {
                result *= (1 + mod.value);
            }
        }

        finalValue = result;
        isDirty = false;
    }
}

[System.Serializable]
public class StatusEntry
{
    public StatusType type;
    public StatusValue value;
}

[System.Serializable]
public class Status
{
    public List<StatusEntry> statusEntries = new List<StatusEntry>();

    private Dictionary<StatusType, StatusValue> statusValueTable;
    private bool isInitialized = false;

    public void Init()
    {
        if (isInitialized)
        {
            return;
        }

        statusValueTable = new Dictionary<StatusType, StatusValue>();

        // 에디터에서 넣은 기본값만 초기 테이블에 등록
        foreach (var entry in statusEntries)
        {
            statusValueTable[entry.type] = entry.value;
        }

        isInitialized = true;
    }

    public StatusValue Get(StatusType type)
    {
        if (statusValueTable == null)
        {
            return null;
        }

        if (isInitialized == false)
        {
            Init();
        }

        if (statusValueTable.TryGetValue(type, out var val) == false)
        {
            val = new StatusValue();
            statusValueTable[type] = val;
        }

        return val;
    }

    public void Set(StatusType type, float value)
    {
        Get(type)?.Set(value);
    }

    public void ApplyBuff(StatModifier modifier)
    {
        if (modifier == null)
        {
            Debug.LogWarning("Target Type Is Null");
            return;
        }

        Get(modifier.type)?.AddModifier(modifier);
    }
    public void RemoveBuff(StatModifier modifier)
    {
        if (modifier == null)
        {
            return;
        }

        Get(modifier.type)?.RemoveModifier(modifier);
    }
}

public class StatusComponent : MonoBehaviour
{
    private readonly Dictionary<object, float> cooldownReductions = new();
    private readonly HashSet<object> debuffImmunitySources = new();
    public bool HasDebuffImmunity => debuffImmunitySources.Count > 0;

    /// <summary>면역의 출처별 획득과 해제를 관리합니다.</summary>
    public void SetDebuffImmunity(object source, bool enabled)
    {
        if (enabled)
        {
            debuffImmunitySources.Add(source);
        }
        else
        {
            debuffImmunitySources.Remove(source);
        }
    }
    public void SetCooldownReduction(object source, float amount)
    {
        if (source != null && float.IsNaN(amount) == false && float.IsInfinity(amount) == false)
        {
            cooldownReductions[source] = Mathf.Clamp(amount, -10f, 1f);
        }
    }
    public void RemoveCooldownReduction(object source)
    {
        if (source != null)
        {
            cooldownReductions.Remove(source);
        }
    }
    public float GetCooldownMultiplier()
    {
        float reduction = 0;
        foreach (float value in cooldownReductions.Values)
        {
            if (HasDebuffImmunity == false || value >= 0f)
            {
                reduction += value;
            }
        }

        return 1f - Mathf.Clamp(reduction, -10f, .95f);
    }
    [SerializeField] private Status status;


    public Action<float> OnSetHealth;
    public TargetFilterType FilterType
    {
        get;
        private set;
    }

    private HealthPointComponent healthPointComponent;
    private TargetFilterType filterType;


    private void Awake()
    {
        if (status == null)
        {
            status = new Status();
        }

        healthPointComponent = GetComponent<HealthPointComponent>();

        //TODO : 임시적으로 특정 필터로 적용
        filterType = TargetFilterType.Shooter;

        FilterType = filterType;
        status?.Init();
    }

    //-------------------------------------------------------------------------
    // EffectSystem에서 호출하는 API
    //-------------------------------------------------------------------------

    /// <summary>
    /// 효과 시스템이  스탯을 적용하거나 제거할 때 사용
    /// </summary>
    /// <param name="modifier"></param>

    public void ApplyBuff(StatModifier modifier)
    {
        if (modifier == null)
        {
            return;
        }

        status?.ApplyBuff(modifier);
    }

    public void RemoveBuff(StatModifier modifier)
    {
        status?.RemoveBuff(modifier);
    }

    //-------------------------------------------------------------------------
    // 직접 스탯을 변경하고 싶을 때
    //-------------------------------------------------------------------------

    public void SetStatusValue(StatusType type, float value)
    {
        if (status == null)
        {
            return;
        }

        status.Set(type, value);
    }

    public float GetStatusValue(StatusType type)
    {
        if (status == null)
        {
            return 0;
        }

        var value = status.Get(type);

        if (value == null)
        {
            return 0f;
        }
        bool ignoreNegative = HasDebuffImmunity && type != StatusType.INCOMING_DAMAGE_BONUS;
        bool ignorePositive = HasDebuffImmunity && type == StatusType.INCOMING_DAMAGE_BONUS;
        if (value.IgnoreNegativeModifiers != ignoreNegative || value.IgnorePositiveModifiers != ignorePositive)
        {
            value.IgnoreNegativeModifiers = ignoreNegative;
            value.IgnorePositiveModifiers = ignorePositive;
            value.Set(value.baseValue);
        }
        return value.FinalValue;
    }

    /// <summary>기본값 대비 현재 스탯의 비율입니다. 기본값이 없으면 1을 반환합니다.</summary>
    public float GetStatusRatio(StatusType type)
    {
        float current = GetStatusValue(type);
        float baseValue = status?.Get(type)?.baseValue ?? 0f;
        return baseValue > 0f ? Mathf.Max(0f, current / baseValue) : 1f;
    }

    public float GetMaxHP()
    {
        return healthPointComponent?.GetMaxHP ?? 0.0f;
    }

    public float GetCurrentHP()
    {
        return healthPointComponent?.GetCurrentHP ?? 0.0f;
    }

    /// <summary>
    /// 캐릭터 기본 스탯 초기 설정
    /// </summary>
    /// <param name="data"></param>

    public void SetStatusData(CharStatusData data)
    {
        if (data == null)
        {
            return;
        }

        SetStatusValue(StatusType.ATTACK, data.GetStatusValue(StatusType.ATTACK));
        SetStatusValue(StatusType.ATTACKSPEED, data.GetStatusValue(StatusType.ATTACKSPEED));
        SetStatusValue(StatusType.DEFENSE, data.GetStatusValue(StatusType.DEFENSE));
        SetStatusValue(StatusType.MOVESPEED, data.GetStatusValue(StatusType.MOVESPEED));
        SetStatusValue(StatusType.CRIT_RATIO, data.GetStatusValue(StatusType.CRIT_RATIO));
        SetStatusValue(StatusType.CRIT_DMG, data.GetStatusValue(StatusType.CRIT_DMG));
        SetStatusValue(StatusType.HEALTH, data.GetStatusValue(StatusType.HEALTH));
        if (TryGetComponent<ManaComponent>(out var mana))
        {
            mana.SetLevel(data.level);
        }
        OnSetHealth?.Invoke(data.GetStatusValue(StatusType.HEALTH));
    }

    public void RefreshAllStatus()
    {
        foreach (StatusType type in System.Enum.GetValues(typeof(StatusType)))
        {
            var val = GetStatusValue(type);
        }
    }

    //-------------------------------------------------------------------------
    // 직업군 관련
    public bool IsSameJob(TargetFilterType? filter = null)
    {
        if (filter == null)
        {
            return false;
        }

        if (filter == TargetFilterType.ALL)
        {
            return true;
        }

        return filterType == (TargetFilterType)filter;
    }
}
