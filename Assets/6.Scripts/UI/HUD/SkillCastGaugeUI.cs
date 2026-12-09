using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>플레이어의 시전·충전 중에만 스킬 이름과 수평 게이지를 표시합니다.</summary>
public sealed class SkillCastGaugeUI : MonoBehaviour
{
    [SerializeField] private GameObject displayRoot;
    [SerializeField] private Image progressFill;
    [SerializeField] private TextMeshProUGUI skillNameText;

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
            skills.TryGetCastProgress(out string skillName, out float progress) == false)
        {
            Hide();
            return;
        }

        displayRoot.SafeInvoke(root => root.SetActive(true));
        progressFill.SafeInvoke(fill => fill.fillAmount = progress);
        string localizedName = LocalizationManager.Instance.SafeInvoke(manager => manager.GetText(skillName), skillName);
        skillNameText.SafeInvoke(label => label.text = localizedName);
    }

    /// <summary>취소·완료·캐릭터 해제 시 이전 스킬 표시를 제거합니다.</summary>
    private void Hide()
    {
        displayRoot.SafeInvoke(root => root.SetActive(false));
        progressFill.SafeInvoke(fill => fill.fillAmount = 0f);
        skillNameText.SafeInvoke(label => label.text = string.Empty);
    }
}
