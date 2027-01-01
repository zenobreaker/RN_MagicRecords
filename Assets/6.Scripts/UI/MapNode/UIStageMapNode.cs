using System;
using UnityEngine;
using UnityEngine.UI;

public sealed class UIStageMapNode : UIMapNode
{
    // 💡 1. StageInfo -> MapNodeInfo로 가볍게 교체!
    [SerializeField] private MapNodeInfo nodeInfo;
    [SerializeField] private Image stageIcon;
    [SerializeField] private Image nodeImage;
    [SerializeField] private Color currentColor;
    [Header("특수 전투")]
    [SerializeField] private TMPro.TMP_Text combatBadge;
    [SerializeField] private Color eliteColor;
    [SerializeField] private Color erosionColor;


    [Header("Node State Colors")]
    [Tooltip("잠긴 노드의 틴트색")]
    [SerializeField] private Color lockedNodeColor = new Color(0.2275f, 0.2824f, 0.3137f, 1f);
    [Tooltip("잠긴 노드 아이콘 색")]
    [SerializeField] private Color lockedIconColor = new Color(0.3020f, 0.3529f, 0.3804f, 1f);
    [Tooltip("선택 가능한 노드의 틴트색. 테두리는 이 색, 안쪽 면은 절반 밝기로 보입니다.")]
    [SerializeField] private Color selectableNodeColor = new Color(0.8667f, 0.9020f, 0.9176f, 1f);
    [Tooltip("선택 가능한 노드 아이콘 색")]
    [SerializeField] private Color selectableIconColor = Color.white;
    [Tooltip("지나온 노드의 틴트색")]
    [SerializeField] private Color clearedNodeColor = new Color(0.3216f, 0.4196f, 0.4706f, 0.6f);
    [Tooltip("지나온 노드 아이콘 색")]
    [SerializeField] private Color clearedIconColor = new Color(0.6588f, 0.7333f, 0.7725f, 0.6f);

    // 선택 시 활성화 되는 UI
    // [SerializeField] private Image outlineImage;

    // 💡 2. 클릭 이벤트도 껍데기(MapNodeInfo)를 던지도록 수정
    public event Action<MapNodeInfo> OnClicked;

    private MapNodeState currentState = MapNodeState.Locked;
    public MapNodeState CurrentState
    {
        get
        {
            return currentState;
        }
    }

    public override void Init(MapNode mapNode)
    {
        base.Init(mapNode);

        // 💡 3. AppManager에서 MapNodeInfo를 받아오도록 연결
        // (이전 단계에서 AppManager의 이 함수 반환형을 MapNodeInfo로 수정하셨을 겁니다!)
        nodeInfo = AppManager.Instance.GetNodeInfoMatchedMapNode(mapNode);

        DrawStageIcon();
        DrawCombatBadge();
    }

    // 매니저가 이 노드의 상태를 결정해서 던져줌
    public void SetState(MapNodeState state)
    {
        currentState = state;

        if (nodeImage == null || stageIcon == null)
        {
            return;
        }

        switch (state)
        {
            case MapNodeState.Locked:
                // 잠김
                stageIcon.color = lockedIconColor;
                nodeImage.color = lockedNodeColor;
                break;
            case MapNodeState.Selectable:
                // 선택 가능
                stageIcon.color = selectableIconColor;
                nodeImage.color = selectableNodeColor;
                break;
            case MapNodeState.Current:
                // 현재 위치
                stageIcon.color = selectableIconColor;
                nodeImage.color = currentColor;
                break;
            case MapNodeState.Cleared:
                // 지나온 길
                stageIcon.color = clearedIconColor;
                nodeImage.color = clearedNodeColor;
                break;
        }
        DrawCombatBadge();
    }

    /// <summary>잠긴 경로도 위험 종류를 읽을 수 있도록 색과 문구를 함께 표시합니다.</summary>
    private void DrawCombatBadge()
    {
        if (combatBadge == null)
        {
            return;
        }

        bool special = nodeInfo != null && (nodeInfo.IsElite || nodeInfo.IsEroded);
        combatBadge.gameObject.SetActive(special);
        if (special == false)
        {
            return;
        }

        bool elite = nodeInfo.IsElite;
        string label = elite ? "ELITE" : UIRecordSkillUpPopUp.Text("ui_node_eroded", "침식");
        if (elite && nodeInfo.IsEroded)
        {
            label = UIRecordSkillUpPopUp.Text("ui_node_eroded_elite", "침식 · ELITE");
        }

        var accent = nodeInfo.IsEroded ? erosionColor : eliteColor;
        combatBadge.text = label;
        if (currentState == MapNodeState.Selectable)
        {
            nodeImage.color = accent;
            stageIcon.color = elite ? eliteColor : accent;
        }
        if (currentState == MapNodeState.Locked)
        {
            nodeImage.color = Color.Lerp(lockedNodeColor, accent, 0.35f);
            accent = Color.Lerp(lockedIconColor, accent, 0.7f);
        }
        combatBadge.color = currentState == MapNodeState.Cleared ? clearedIconColor : accent;
    }


    public void OnClick()
    {
#if UNITY_EDITOR
        if (AppManager.Instance.Cheat)
        {
            // 💡 4. 치트 클릭 시에도 nodeInfo 전달
            OnClicked?.Invoke(nodeInfo);
            return;
        }
#endif
        // 잠겨있거나 이미 지나온 길이면 클릭이벤트 무시
        if (currentState == MapNodeState.Locked || currentState == MapNodeState.Cleared)
        {
            return;
        }

        // 💡 5. 정상 클릭 시 nodeInfo 전달
        OnClicked?.Invoke(nodeInfo);
    }

    private void DrawStageIcon()
    {
        // 💡 6. stageInfo 검사를 nodeInfo 검사로 변경
        if (nodeInfo == null || stageIcon == null)
        {
            return;
        }

        // nodeInfo.type(전투, 이벤트, 상점 등)에 맞춰서 아이콘을 가져옵니다!
        Sprite icon = AppManager.Instance.GetStageIcon(nodeInfo.type);

        if (icon != null)
        {
            stageIcon.sprite = icon;
            stageIcon.gameObject.SetActive(true);
        }
        else
        {
            stageIcon.gameObject.SetActive(false);
        }
    }
}
