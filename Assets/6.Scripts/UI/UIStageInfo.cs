using UnityEngine;
using DG.Tweening;
using TMPro;

public class UIStageInfo
    : UiBase
{
    private MapNode node;
    private RectTransform rect;
    private MapNodeInfo mapNodeInfo;

    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI descriptionText;
    [SerializeField] private Color riskColor;
    [SerializeField] private Color rewardColor;
    [SerializeField] private Color eliteColor;

    protected override void Awake()
    {
        base.Awake();

        rect = GetComponent<RectTransform>();
    }


    protected override void OnEnable()
    {
        base.OnEnable();

        transform.DOKill();

        rect.anchoredPosition = new Vector2(Screen.width + 300f, rect.anchoredPosition.y);


        rect.DOAnchorPosX(0, 0.25f)
            .SetUpdate(true)
            .SetLink(gameObject);
    }

    protected override void OnDisable()
    {
        base.OnDisable();

        transform.DOKill();
    }

    public void SetStageData(MapNode node, MapNodeInfo mapNodeInfo)
    {
        if (node == null || mapNodeInfo == null)
        {
            return;
        }

        this.node = node;
        this.mapNodeInfo = mapNodeInfo;


        DrawStageTitle();
        DrawStageDescription();

    }

    /// <summary>진입 전에 스테이지 유형별 설명을 표시합니다.</summary>
    private void DrawStageDescription()
    {
        if (mapNodeInfo.IsElite || mapNodeInfo.IsEroded)
        {
            descriptionText.SafeInvoke(text => text.text = CombatPreview());
            return;
        }

        string key = mapNodeInfo.type switch
        {
            StageType.Combat => "ui_stage_info_description_combat",
            StageType.Boss_Combat => "ui_stage_info_description_boss",
            StageType.Shop => "ui_stage_info_description_shop",
            StageType.Event => "ui_stage_info_description_event",
            _ => "ui_stage_info_description_start"
        };
        descriptionText.SafeInvoke(text => text.text = LocalizationManager.Instance.SafeInvoke(manager => manager.GetText(key)));
    }

    private static string Text(string key, string fallback) => UIRecordSkillUpPopUp.Text(key, fallback);

    private static string Highlight(string value, Color color) =>
        $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{value}</color>";

    /// <summary>수식어와 그에 맞는 대처 방법을 한 줄로 안내합니다.</summary>
    private static string AffixHint(EliteAffixType affix)
    {
        return affix switch
        {
            EliteAffixType.Shield => Text("ui_affix_shield", "보호막 · 보호막을 먼저 파괴하세요."),
            EliteAffixType.Split => Text("ui_affix_split", "분열 · 쓰러지면 두 기로 나뉩니다."),
            EliteAffixType.Explosion => Text("ui_affix_explosion", "폭발 · 처치 후 폭발 범위에서 벗어나세요."),
            EliteAffixType.Reinforcement => Text("ui_affix_signal", "신호 증원 · 브레이크로 호출을 끊으세요."),
            _ => string.Empty
        };
    }

    /// <summary>지도에 저장된 위험과 해당 설정의 실제 수치로 입장 전 안내를 구성합니다.</summary>
    private string CombatPreview()
    {
        var settings = SO_GameSettings.Instance.ExploreNodeSettings;
        var lines = new System.Collections.Generic.List<string>();
        if (mapNodeInfo.IsElite)
        {
            lines.Add(Highlight(AffixHint(mapNodeInfo.affix), eliteColor));
            if (mapNodeInfo.extraAffix != EliteAffixType.None)
            {
                lines.Add(Highlight(AffixHint(mapNodeInfo.extraAffix), eliteColor));
            }
        }

        if (mapNodeInfo.IsEroded && settings != null)
        {
            (string risk, string reward) = mapNodeInfo.erosion switch
            {
                NodeErosion.RedMist => (
                    string.Format(Text("ui_mist_risk", "붉은 안개 · 적 공격력 +{0}%"), Mathf.RoundToInt(settings.mistAttackBonus * 100f)),
                    string.Format(Text("ui_mist_reward", "탐사 코인 +{0}%"), Mathf.RoundToInt(settings.mistCoinBonus * 100f))),
                NodeErosion.Overgrowth => (
                    string.Format(Text("ui_overgrowth_risk", "증식하는 육질 · 일반 적 수 +{0}%"), Mathf.RoundToInt(settings.overgrowthBonus * 100f)),
                    Text("ui_overgrowth_reward", "레코드 선택 1회")),
                NodeErosion.WarpedTime => (
                    string.Format(Text("ui_time_risk", "뒤틀린 시간 · 적 행동 속도 +{0}%"), Mathf.RoundToInt(settings.timeSpeedBonus * 100f)),
                    Text("ui_time_reward", "액티브 스킬 강화 1회")),
                NodeErosion.UnstableMemory => (
                    Text("ui_unstable_risk", "불안정한 기억 · 수식어 2개 동시 적용"),
                    Text("ui_unstable_reward", "유니크 이상 레코드 1장 확정")),
                NodeErosion.Silence => (
                    string.Format(Text("ui_silence_risk", "침묵의 영역 · 마나 자연 회복 -{0}%"), Mathf.RoundToInt(settings.silencePenalty * 100f)),
                    string.Format(Text("ui_silence_reward", "기록 파편 +{0}"), settings.bonusFragments)),
                _ => (string.Empty, string.Empty)
            };
            lines.Add(Highlight(risk, riskColor));
            lines.Add(Highlight(Text("ui_erosion_bonus", "추가 보상 · ") + reward, rewardColor));
        }
        if (mapNodeInfo.IsElite)
        {
            int fragments = SO_GameSettings.Instance.MemoryRestoreSettings.SafeInvoke(data => data.EliteFragments);
            lines.Add(Highlight(string.Format(Text("ui_elite_reward", "기록 파편 +{0} · 고등급 레코드 확률 증가"), fragments), rewardColor));
        }
        return string.Join("\n", lines);
    }

    private void DrawStageTitle()
    {
        if (mapNodeInfo == null || titleText == null)
        {
            return;
        }

        Debug.Assert(LocalizationManager.Instance != null);

        string title = "";

        switch (mapNodeInfo.type)
        {
            case StageType.Shop:
                title = LocalizationManager.Instance.GetText("ui_stage_info_title_shop");
                break;
            case StageType.None:
                title = LocalizationManager.Instance.GetText("ui_stage_info_title_none");
                break;
            case StageType.Combat:
                if (mapNodeInfo.IsEroded)
                {
                    title = mapNodeInfo.IsElite ? Text("ui_node_elite_erosion", "괴이 침식 · 엘리트")
                        : Text("ui_node_erosion", "괴이 침식");
                }
                else
                {
                    title = mapNodeInfo.IsElite ? Text("ui_node_elite", "엘리트 전투")
                        : LocalizationManager.Instance.GetText("ui_stage_info_title_combat");
                }
                break;
            case StageType.Event:
                title = LocalizationManager.Instance.GetText("ui_stage_info_title_event");
                break;
            case StageType.Boss_Combat:
                // 보스전은 보스의 이름이나 전용 타이틀로 작성
                //TODO : 임시적으로 할당
                title = "BOSS";
                break;
        }

        titleText.text = title;
    }

    public void EnterStage()
    {
        if (node == null || (mapNodeInfo.isCleared && mapNodeInfo.type != StageType.Shop)
            || AppManager.Instance.CanEnableNode(node) == false)
        {
            return;
        }

        UIManager.Instance.CloseTopUI();
        AppManager.Instance.EnterStageByNode(node);
    }
}
