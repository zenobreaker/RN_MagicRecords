using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>플레이어의 시전·충전 중에만 스킬 이름과 수평 게이지를 표시합니다.</summary>
public sealed class SkillCastGaugeUI : MonoBehaviour
{
    [SerializeField] private GameObject displayRoot;
    [SerializeField] private Image progressFill;
    [SerializeField] private Color fullChargeColor;
    [SerializeField] private TextMeshProUGUI skillNameText;
    private Color normalColor;

    private void Awake()
    {
        normalColor = progressFill.SafeInvoke(fill => fill.color);
    }

    private void OnEnable()
    {
        Hide();
    }

    private void OnDisable()
    {
        Hide();
    }

    private void LateUpdate()
    {
        Player player = PlayerManager.Instance.SafeInvoke(manager => manager.GetCurrentPlayer());
        SkillComponent skills = player.SafeInvoke(owner => owner.GetComponent<SkillComponent>());
        if (player == null || player.isActiveAndEnabled == false || skills == null ||
            skills.TryGetCastProgress(out string skillName, out float progress, out bool fullyCharged) == false)
        {
            Hide();
            return;
        }

        displayRoot.SafeInvoke(root => root.SetActive(true));
        SetProgress(progress, fullyCharged);
        string localizedName = LocalizationManager.Instance.SafeInvoke(manager => manager.GetText(skillName), skillName);
        skillNameText.SafeInvoke(label => label.text = localizedName);
    }

    private void SetProgress(float progress, bool fullyCharged)
    {
        if (progressFill == null)
        {
            return;
        }

        progressFill.fillAmount = fullyCharged ? 1f : progress;
        progressFill.color = fullyCharged ? fullChargeColor : normalColor;
    }

    /// <summary>취소·완료·캐릭터 해제 시 이전 스킬 표시를 제거합니다.</summary>
    private void Hide()
    {
        displayRoot.SafeInvoke(root => root.SetActive(false));
        SetProgress(0f, false);
        skillNameText.SafeInvoke(label => label.text = string.Empty);
    }
}
