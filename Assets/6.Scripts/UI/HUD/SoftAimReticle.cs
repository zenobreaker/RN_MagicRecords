using UnityEngine;
using UnityEngine.UI;

/// <summary>현재 조준한 적에게만 대비가 높은 네 모서리 조준점을 표시합니다.</summary>
[DefaultExecutionOrder(200)]
public sealed class SoftAimReticle : Graphic
{
    private Player trackedPlayer;
    private PlayerInputComponent input;

    protected override void OnEnable()
    {
        base.OnEnable();
        canvasRenderer.SetAlpha(0f);
    }

    /// <summary>카메라 이동과 조준 갱신이 끝난 다음 HUD 좌표로 변환합니다.</summary>
    private void LateUpdate()
    {
        if (Application.isPlaying == false)
        {
            return;
        }

        Player player = PlayerManager.Instance.SafeInvoke(manager => manager.GetCurrentPlayer());
        if (trackedPlayer != player)
        {
            trackedPlayer = player;
            input = player.SafeInvoke(value => value.GetComponent<PlayerInputComponent>());
        }

        Character target = input.SafeInvoke(value => value.PreviewTarget);
        Camera view = Camera.main;
        if (target == null || target.isActiveAndEnabled == false || view == null ||
            rectTransform.parent is not RectTransform parent)
        {
            canvasRenderer.SetAlpha(0f);
            return;
        }

        Vector3 screen = view.WorldToScreenPoint(target.transform.position + Vector3.up);
        if (screen.z <= 0f || RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parent, screen, null, out Vector2 localPoint) == false || parent.rect.Contains(localPoint) == false)
        {
            canvasRenderer.SetAlpha(0f);
            return;
        }

        rectTransform.localPosition = localPoint;
        canvasRenderer.SetAlpha(1f);
    }

    /// <summary>중앙을 비워 몬스터와 공격 예고가 가려지지 않도록 합니다.</summary>
    protected override void OnPopulateMesh(VertexHelper vertices)
    {
        vertices.Clear();
        Vector2 extent = rectTransform.rect.size * 0.5f;
        for (int x = -1; x <= 1; x += 2)
        {
            for (int y = -1; y <= 1; y += 2)
            {
                Vector2 corner = new Vector2(x * extent.x, y * extent.y);
                Vector2 horizontal = corner - new Vector2(x * 9f, 0f);
                Vector2 vertical = corner - new Vector2(0f, y * 9f);
                Color outline = new Color(0.04f, 0.04f, 0.08f, 0.9f);
                DrawBar(vertices, corner, horizontal, 2.5f, outline);
                DrawBar(vertices, corner, vertical, 2.5f, outline);
                DrawBar(vertices, corner, horizontal, 1.25f, color);
                DrawBar(vertices, corner, vertical, 1.25f, color);
            }
        }
    }

    /// <summary>모서리 한 변을 사각형으로 그립니다.</summary>
    private static void DrawBar(VertexHelper vertices, Vector2 a, Vector2 b, float radius, Color32 tint)
    {
        Vector2 min = Vector2.Min(a, b) - Vector2.one * radius;
        Vector2 max = Vector2.Max(a, b) + Vector2.one * radius;
        int index = vertices.currentVertCount;
        vertices.AddVert(min, tint, Vector2.zero);
        vertices.AddVert(new Vector2(min.x, max.y), tint, Vector2.zero);
        vertices.AddVert(max, tint, Vector2.zero);
        vertices.AddVert(new Vector2(max.x, min.y), tint, Vector2.zero);
        vertices.AddTriangle(index, index + 1, index + 2);
        vertices.AddTriangle(index, index + 2, index + 3);
    }
}
