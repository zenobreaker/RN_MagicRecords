using System.Linq;
using UnityEngine;

/// <summary>
/// 탐사 이벤트의 체력 비용·회복·피해를 탐사 체력(runHealth)에 반영합니다.
/// </summary>
public sealed partial class ExploreManager
{
    /// <summary>
    /// 체력 비용을 낸 뒤에도 체력이 1 이상 남는 캐릭터가 있는지 확인합니다.
    /// </summary>
    public bool CanPayRunHealthCost(EventCostParam param, int value)
    {
        if (value <= 0)
        {
            return true;
        }

        EnsureSelectedRunHealth();
        foreach (ExploreHealthState health in runHealth)
        {
            if (health.current <= 0f)
            {
                continue;
            }

            if (health.current - GetHealthAmount(health.maximum, param == EventCostParam.PERCENT, value) >= 1f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 체력 비용을 지불합니다. 이벤트 비용으로는 쓰러지지 않도록 최소 1을 남깁니다.
    /// </summary>
    public void PayRunHealthCost(EventCostParam param, int value)
    {
        ChangeRunHealth(param == EventCostParam.PERCENT, -value);
    }

    /// <summary>
    /// 탐사 체력을 회복합니다. param이 PERCENT이면 최대 체력의 value% 만큼 회복합니다.
    /// </summary>
    public void HealRunParty(string param, int value)
    {
        ChangeRunHealth(IsPercentParam(param), value);
    }

    /// <summary>
    /// 탐사 체력에 피해를 줍니다. 이벤트 피해로는 쓰러지지 않도록 최소 1을 남깁니다.
    /// </summary>
    public void DamageRunParty(string param, int value)
    {
        ChangeRunHealth(IsPercentParam(param), -value);
    }

    private static bool IsPercentParam(string param)
    {
        return param == EventCostParam.PERCENT.ToString();
    }

    private static float GetHealthAmount(float maximum, bool isPercent, int value)
    {
        return isPercent ? maximum * value * 0.01f : value;
    }

    private void ChangeRunHealth(bool isPercent, int signedValue)
    {
        if (signedValue == 0)
        {
            return;
        }

        EnsureSelectedRunHealth();
        foreach (ExploreHealthState health in runHealth)
        {
            if (health.current <= 0f)
            {
                continue;
            }

            float amount = GetHealthAmount(health.maximum, isPercent, Mathf.Abs(signedValue));
            float next = signedValue > 0
                ? HealthPointComponent.HealedValue(health.current, health.maximum, amount)
                : Mathf.Max(1f, health.current - amount);

            if (liveHealth.TryGetValue(health.characterId, out HealthPointComponent hp) && hp != null)
            {
                // 살아 있는 체력 컴포넌트의 변경 이벤트가 runHealth 값을 갱신합니다.
                hp.RestoreCurrentHealth(next);
            }
            else
            {
                health.current = next;
            }
        }
    }

    // 첫 전투 전에는 탐사 체력 기록이 없으므로 선택한 캐릭터의 최대 체력으로 만들어 둡니다.
    // 전투 진입 시 RegisterRunHealth가 이 값을 그대로 복원합니다.
    private void EnsureSelectedRunHealth()
    {
        if (CurrentSetupData == null || CurrentSetupData.HasCharacter == false)
        {
            return;
        }

        int characterId = CurrentSetupData.SelectedCharacterId;
        if (runHealth.Any(health => health.characterId == characterId))
        {
            return;
        }

        CharStatusData status = PlayerManager.Instance.SafeInvoke(players => players.GetRunCharacterStatus(characterId));
        if (status == null)
        {
            return;
        }

        float maximum = status.GetStatusValue(StatusType.HEALTH);
        if (maximum <= 0f)
        {
            return;
        }

        runHealth.Add(new ExploreHealthState
        {
            characterId = characterId,
            current = maximum,
            maximum = maximum,
        });
    }
}
