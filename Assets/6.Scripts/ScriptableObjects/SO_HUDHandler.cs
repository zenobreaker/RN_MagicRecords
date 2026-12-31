using System;
using UnityEngine;

[CreateAssetMenu(fileName = "SO_HUDHandler", menuName = "Scriptable Objects/SO_HUDHandler")]
public class SO_HUDHandler : ScriptableObject
{
    private bool hasManaValue;
    private float currentMana;
    private float maxMana;

    public bool HasManaValue => hasManaValue;
    public float CurrentMana => currentMana;
    public float MaxMana => maxMana;

    public event Action<float> OnInitHP;
    public event Action<float> OnInitMP;

    public event Action<float> OnChangeHP;
    public event Action<float, float> OnChangeHP_TwoParam;
    public event Action<float> OnChangeMP;
    public event Action<float, float> OnChangeMP_TwoParam;
    public event Action<Character, float, float> OnChangedBossHP_TowParam;
    public event Action<Character, BaseEffect> OnChangedBossEffect_OneParam;
    /// <summary>보스, 게이지 비율(브레이크 중에는 남은 시간 비율), 브레이크 여부를 전달합니다.</summary>
    public event Action<Character, float, bool> OnChangedBossBreak;

    public event Action<BaseEffect> OnEffect;

    private GuideDrone currentGuideDrone;
    public GuideDrone CurrentGuideDrone => currentGuideDrone;
    public event Action<GuideDrone> OnGuideDroneChanged;

    /// <summary>드론 HUD가 늦게 생성되어도 현재 드론과 충전 상태를 복원할 수 있도록 전달합니다.</summary>
    public void OnChangeGuideDrone(GuideDrone drone)
    {
        currentGuideDrone = drone;
        OnGuideDroneChanged?.Invoke(drone);
    }




    public void OnInitValue_HP(float value)
    {
        OnInitHP?.Invoke(value);
    }
    public void OnInitValue_MP(float value)
    {
        hasManaValue = true;
        currentMana = value;
        maxMana = value;
        OnInitMP?.Invoke(value);
    }

    public void OnChangeValue_HP(float value)
    {
        OnChangeHP?.Invoke(value);
    }

    public void OnChangeValue_HP(float value1, float value2)
    {
        OnChangeHP_TwoParam?.Invoke(value1, value2);
    }

    public void OnChangeValue_MP(float value)
    {
        OnChangeMP.Invoke(value);
    }

    public void OnChangeValue_MP(float value1, float value2)
    {
        hasManaValue = true;
        currentMana = value1;
        maxMana = value2;
        OnChangeMP_TwoParam?.Invoke(value1, value2);
    }

    public void OnApplyEffect(BaseEffect effect)
    {
        OnEffect?.Invoke(effect);
    }

    public void OnChangedValue_BossHP(Character boss, float value1, float value2)
    {
        OnChangedBossHP_TowParam?.Invoke(boss, value1, value2);
    }

    public void OnChangedValue_BossBreak(Character boss, float ratio, bool isBroken)
    {
        OnChangedBossBreak?.Invoke(boss, ratio, isBroken);
    }

    public void OnChangedBossEffect(Character boss, BaseEffect effect)
    {
        OnChangedBossEffect_OneParam?.Invoke(boss, effect);
    }
}
