using System;
using System.Collections;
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

    [Header("현재 노드 포커스")]
    [Tooltip("현재 노드를 둘 뷰포트 가로 위치 (0 = 왼쪽 끝, 0.5 = 중앙)")]
    [Range(0f, 1f)]
    [SerializeField] private float focusViewportRatio = 0.35f;
    [Tooltip("현재 노드까지 스크롤하는 시간(초). 0이면 즉시 이동합니다.")]
    [SerializeField] private float focusScrollDuration = 0.4f;

    private Coroutine focusRoutine;


    private List<MapNode> mapNodes = new List<MapNode>();
    private List<UIMapNode> uiMapNodes = new List<UIMapNode>();

    private StageReplacer stageReplacer;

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

    /// <summary>
    /// 현재 노드가 뷰포트의 중앙보다 조금 왼쪽에 오도록 맵을 가로 스크롤합니다.
    /// 시작 노드면 왼쪽 끝, 마지막 노드면 오른쪽 끝까지 스크롤합니다.
    /// </summary>
    public void FocusNode(int nodeId)
    {
        if (isActiveAndEnabled == false || Content == null)
        {
            return;
        }

        if (focusRoutine != null)
        {
            StopCoroutine(focusRoutine);
        }

        focusRoutine = StartCoroutine(FocusNodeRoutine(nodeId));
    }

    private IEnumerator FocusNodeRoutine(int nodeId)
    {
        // Content 크기 변경이 레이아웃에 반영된 뒤 계산합니다.
        yield return null;
        Canvas.ForceUpdateCanvases();

        ScrollRect scrollRect = Content.GetComponentInParent<ScrollRect>();
        if (scrollRect == null)
        {
            focusRoutine = null;
            yield break;
        }

        float target = GetFocusNormalizedPosition(nodeId, scrollRect);
        scrollRect.StopMovement();

        float start = scrollRect.horizontalNormalizedPosition;
        float duration = Mathf.Max(0f, focusScrollDuration);
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            scrollRect.horizontalNormalizedPosition = Mathf.Lerp(start, target, t);
            yield return null;
        }

        scrollRect.horizontalNormalizedPosition = target;
        focusRoutine = null;
    }

    private float GetFocusNormalizedPosition(int nodeId, ScrollRect scrollRect)
    {
        List<List<MapNode>> levels = stageReplacer != null ? stageReplacer.GetLevels() : null;
        int level = stageReplacer != null ? stageReplacer.GetNodeLevel(nodeId) : -1;

        // 시작 전(노드 미선택)이거나 시작 노드면 왼쪽 끝으로 보냅니다.
        if (level <= 0 || levels == null)
        {
            return 0f;
        }

        // 마지막 노드면 오른쪽 끝까지 보냅니다.
        if (level >= levels.Count - 1)
        {
            return 1f;
        }

        UIMapNode uiNode = uiMapNodes.Find(node => node != null && node.Node != null && node.Node.id == nodeId);
        RectTransform viewport = scrollRect.viewport != null ? scrollRect.viewport : Content.parent as RectTransform;
        RectTransform nodeRect = uiNode != null ? uiNode.transform as RectTransform : null;
        if (nodeRect == null || viewport == null)
        {
            return scrollRect.horizontalNormalizedPosition;
        }

        float viewportWidth = viewport.rect.width;
        float scrollableWidth = Content.rect.width - viewportWidth;
        if (scrollableWidth <= 0f)
        {
            return 0f;
        }

        // 노드 중심이 Content 왼쪽 끝에서 얼마나 떨어져 있는지 Content 좌표로 구합니다.
        Vector3 nodeCenterWorld = nodeRect.TransformPoint(nodeRect.rect.center);
        float nodeX = Content.InverseTransformPoint(nodeCenterWorld).x - Content.rect.xMin;
        float offset = nodeX - viewportWidth * focusViewportRatio;
        return Mathf.Clamp01(offset / scrollableWidth);
    }
}
