using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>기억 복원 목록의 특성 한 줄을 표시합니다.</summary>
public sealed class UIMemoryTraitSlot : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private Image background;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private TMP_Text costText;
    [SerializeField] private GameObject costIcon;
    [Tooltip("왼쪽부터 단계 순서대로 연결합니다. 최대 단계를 넘는 칸은 숨깁니다.")]
    [SerializeField] private List<Image> levelPips = new();

    [Header("상태별 색")]
    [SerializeField] private Color lockedBackground = Color.gray;
    [SerializeField] private Color openedBackground = Color.white;
    [SerializeField] private Color lockedIcon = Color.gray;
    [SerializeField] private Color openedIcon = Color.white;
    [SerializeField] private Color emptyPip = Color.gray;
    [SerializeField] private Color filledPip = Color.white;
    [SerializeField] private Color affordableCost = Color.white;
    [SerializeField] private Color expensiveCost = Color.red;
    [SerializeField] private Color completedCost = Color.gray;

    public Button Button => button;

    /// <summary>현재 단계와 보유 파편에 맞춰 줄 전체를 갱신합니다.</summary>
    public void SetData(MemoryTraitDefinition trait, int level, int fragments, Action onClick)
    {
        bool opened = level > 0;
        int cost = trait.GetNextCost(level);
        background.color = opened ? openedBackground : lockedBackground;
        icon.sprite = trait.icon;
        icon.enabled = trait.icon != null;
        icon.color = opened ? openedIcon : lockedIcon;
        nameText.text = ExploreBuildViewData.Localize(trait.nameKey);
        descriptionText.text = ExploreBuildViewData.Localize(trait.descriptionKey);

        for (int i = 0; i < levelPips.Count; i++)
        {
            levelPips[i].gameObject.SetActive(i < trait.MaxLevel);
            levelPips[i].color = i < level ? filledPip : emptyPip;
        }

        bool completed = cost < 0;
        costIcon.SetActive(completed == false);
        costText.text = completed ? ExploreBuildViewData.Localize("ui_memory_restore_complete") : cost.ToString();
        costText.color = completed ? completedCost : fragments >= cost ? affordableCost : expensiveCost;
        button.interactable = completed == false;
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => onClick?.Invoke());
    }
}
