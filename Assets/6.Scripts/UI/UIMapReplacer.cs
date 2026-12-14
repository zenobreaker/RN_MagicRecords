using System;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;

public class UIMapReplacer : MonoBehaviour
{
    [SerializeField] private RectTransform Content;
    [SerializeField] private GameObject NodeContainer;
    [SerializeField] private GameObject NodeObject;

    [SerializeField] private GameObject LineContainer;
    [SerializeField] private CustomLine CustomLineObject;


    private List<MapNode> mapNodes = new List<MapNode>();
    private List<UIMapNode> uiMapNodes = new List<UIMapNode>();

    private StageReplacer stageReplacer;
    private bool focusSelectableNodesPending;

    /// <summary>노드 배치가 완료된 프레임에 이동 가능한 노드를 화면 중앙으로 맞춥니다.</summary>
    public void FocusSelectableNodes()
    {
        focusSelectableNodesPending = true;
    }

    private void LateUpdate()
    {
        if (focusSelectableNodesPending == false || Content == null)
        {
            return;
        }

        focusSelectableNodesPending = false;
        var scroll = Content.GetComponentInParent<ScrollRect>();
        if (scroll == null || scroll.content != Content)
        {
            return;
        }

        Canvas.ForceUpdateCanvases();
        var viewport = scroll.viewport;
        if (viewport == null)
        {
            viewport = scroll.transform as RectTransform;
        }

        float firstX = float.PositiveInfinity;
        float lastX = float.NegativeInfinity;
        float targetX = 0f;
        int count = 0;
        foreach (var node in uiMapNodes)
        {
            if (node is UIStageMapNode stageNode && stageNode.transform is RectTransform rect)
            {
                float centerX = viewport.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).x;
                firstX = Mathf.Min(firstX, centerX);
                lastX = Mathf.Max(lastX, centerX);
                if (stageNode.CurrentState == MapNodeState.Selectable)
                {
                    targetX += centerX;
                    count++;
                }
            }
        }

        if (count == 0)
        {
            return;
        }

        targetX /= count;
        scroll.StopMovement();
        float contentWidth = Mathf.Abs(viewport.InverseTransformVector(
            Content.TransformVector(Vector3.right * Content.rect.width)).x);
        float scrollableWidth = contentWidth - viewport.rect.width;
        if (Mathf.Approximately(targetX, firstX) || scrollableWidth <= 0f)
        {
            scroll.horizontalNormalizedPosition = 0f;
        }
        else if (Mathf.Approximately(targetX, lastX))
        {
            scroll.horizontalNormalizedPosition = 1f;
        }
        else
        {
            scroll.horizontalNormalizedPosition = Mathf.Clamp01(
                scroll.horizontalNormalizedPosition + (targetX - viewport.rect.center.x) / scrollableWidth);
        }
    }

    public void ReplaceUINode(StageReplacer stageReplacer)
    {
        this.stageReplacer = stageReplacer;

        if (this.stageReplacer == null)
        {
            return;
        }

        ReplaceNodeObject();
        CalcFinalRectArea();
        DrawNodeLine();
    }

    private void ReplaceNodeObject()
    {
        if (NodeContainer == null || NodeObject == null)
        {
            return;
        }

        List<List<MapNode>> levels = stageReplacer.GetLevels();

        mapNodes.Clear();
        uiMapNodes.Clear();

        for (int level = 0; level < levels.Count; level++)
        {
            for (int n = 0; n < levels[level].Count; n++)
            {
                MapNode node = levels[level][n];

                GameObject nodeObject = Instantiate<GameObject>(NodeObject, NodeContainer.transform);

                // 위치 맞추기
                if (nodeObject.TryGetComponent<RectTransform>(out var rect))
                {
                    rect.anchoredPosition = node.position;
                }

                // UI에 현재 MapNode 정보 연결
                if (nodeObject.TryGetComponent<UIMapNode>(out var uiNode))
                {
                    uiNode.Init(node);
                    uiMapNodes.Add(uiNode);
                }

                mapNodes.Add(node);
            }
        }
    }

    // 영역 재계산
    private void CalcFinalRectArea()
    {
        if (Content == null || stageReplacer == null)
        {
            return;
        }

        // Content의 부모(일반적으로 ScrollRect의 Viewport)를 가져옵니다.
        RectTransform viewport = Content.parent as RectTransform;

        Canvas.ForceUpdateCanvases();

        // 뷰포트를 찾지 못했다면 기본값 세팅
        float viewportWidth = viewport != null ? viewport.rect.width : 800f;
        float viewportHeight = viewport != null ? viewport.rect.height : 600f;

        // 노드들이 차지하는 총 길이만 가져옵니다.
        float nodeHorizontal = stageReplacer.GetTotalHorizontalSpacing();
        float nodeVertical = stageReplacer.GetTotalVerticalSpacing();

        // [가로] 뷰포트 너비보다 노드들의 너비가 길면, 노드 너비만큼 Content를 늘립니다.
        float finalWidth = Mathf.Max(viewportWidth, nodeHorizontal);

        // [세로] 세로 스크롤을 막기 위해 Content의 세로 길이를 부모(Viewport)의 길이에 딱 맞춥니다.
        float finalHeight = Mathf.Max(viewportHeight, nodeVertical);

        // 크기 적용
        // 주의: Content의 Anchor가 Left-Stretch (Min 0,0 / Max 0,1)라면 sizeDelta.y를 0으로 줘야 할 수도 있습니다.
        // 현재 코드는 Anchor가 Center-Middle (Min 0.5,0.5 / Max 0.5,0.5) 이거나 Left-Top일 때 정상 작동합니다.
        Content.sizeDelta = new Vector2(finalWidth, finalHeight);
    }

    private void DrawNodeLine()
    {
        if (mapNodes.Count == 0 || CustomLineObject == null)
        {
            return;
        }

        float width = NodeObject.GetComponent<RectTransform>().sizeDelta.x;

        for (int i = 0; i < mapNodes.Count - 1; i++)
        {
            foreach (int id in mapNodes[i].nextNodeIds)
            {
                CustomLine cl = Instantiate<CustomLine>(CustomLineObject, LineContainer.transform);

                Vector2 a = new Vector2(mapNodes[i].position.x + width * 0.5f, mapNodes[i].position.y);
                var next = mapNodes.Find(n => n.id == id);
                if (next == null)
                {
                    continue;
                }

                Vector2 b = new Vector2(next.position.x + width * 0.5f, next.position.y);

                cl.DrawLine(a, b);
            }
        }
    }
    // 화면에 떠있는 UI 노드들에게 "상태에 맞춰서 색깔 바꿔!" 라고 명령하는 함수
    public void UpdateMapUIState(ExploreManager exploreManager, ref List<UIMapNode> spawnedNodes)
    {
        if (exploreManager == null)
        {
            return;
        }

        // 모든 UI 노드를 순회하면서 알맞은 옷(상태)을 입혀줍니다.
        foreach (var uiNode in uiMapNodes)
        {
            if (uiNode is UIStageMapNode stageNode)
            {
                // 두뇌(GetNodeState)에게 물어봐서 상태를 얻어온 뒤
                MapNodeState state = exploreManager.GetNodeState(stageNode.Node.id);

                // UI에게 적용!
                stageNode.SetState(state);
            }
        }
    }

    public void GetUIMapNodes(ref List<UIMapNode> uiMapNodes)
    {
        uiMapNodes = this.uiMapNodes;
    }
}
