using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BossGauageUI : GaugeUI
{
    [SerializeField] private TextMeshProUGUI bossNameTxt;
    [Header("Break")]
    [SerializeField] private Image breakGauge;
    [SerializeField] private Color breakGaugeColor = new Color(1f, 0.72f, 0.2f, 1f);
    [Tooltip("브레이크 중 남은 시간을 표시하는 색상")]
    [SerializeField] private Color brokenColor = new Color(0.45f, 0.95f, 1f, 1f);

    protected override void SetHUDHandler(SO_HUDHandler handler)
    {
        if (handler == null)
        {
            return;
        }

        handler.OnInitHP += OnDrawInitGauge;
    }

    /// <summary>
    /// 보스의 이름 키를 현재 언어의 표시 이름으로 변환합니다.
    /// </summary>
    public void SetName(string name)
    {
        if (bossNameTxt != null)
        {
            bossNameTxt.text = LocalizationManager.Instance.SafeInvoke(
                localization => localization.GetText(name), name);
        }
    }

    /// <summary>평소에는 쌓인 게이지를, 브레이크 중에는 남은 무력화 시간을 표시합니다.</summary>
    public void OnDrawBreakGauge(float ratio, bool isBroken)
    {
        if (breakGauge == null)
        {
            return;
        }

        breakGauge.fillAmount = ratio;
        breakGauge.color = isBroken ? brokenColor : breakGaugeColor;
    }

    public void OnDrawBossGauge(Character boss, float value1, float value2)
    {
        OnDrawGauge(value1, value2);
    }
}

