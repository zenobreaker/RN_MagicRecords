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
                title = LocalizationManager.Instance.GetText("ui_stage_info_title_combat");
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
