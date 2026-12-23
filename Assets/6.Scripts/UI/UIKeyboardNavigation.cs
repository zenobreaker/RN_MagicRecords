using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public enum UIKeyboardCursorStyle
{
    Record,
    Skill,
    Stage
}

public readonly struct UIKeyboardInput
{
    public const int MaxShortcutNumber = 9;

    public readonly Keyboard Keyboard;
    public readonly Vector2Int Direction;
    public readonly bool Confirm;
    public readonly int Number;

    public UIKeyboardInput(Keyboard keyboard)
    {
        Keyboard = keyboard;
        Direction = new Vector2Int(
            (keyboard.rightArrowKey.wasPressedThisFrame ? 1 : 0) - (keyboard.leftArrowKey.wasPressedThisFrame ? 1 : 0),
            (keyboard.upArrowKey.wasPressedThisFrame ? 1 : 0) - (keyboard.downArrowKey.wasPressedThisFrame ? 1 : 0));
        Confirm = keyboard.xKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame;
        Number = 0;
        for (int number = 1; number <= MaxShortcutNumber; number++)
        {
            if (keyboard[(Key)((int)Key.Digit1 + number - 1)].wasPressedThisFrame ||
                keyboard[(Key)((int)Key.Numpad1 + number - 1)].wasPressedThisFrame)
            {
                Number = number;
                break;
            }
        }
    }
}

public static class UIKeyboardNavigation
{
    /// <summary>현재 배치 순서에서 비활성 항목을 건너뛰고 한 칸 이동합니다.</summary>
    public static int MoveLinear<T>(IReadOnlyList<T> entries, int index, int step) where T : Component
    {
        if (entries.Count == 0)
        {
            return -1;
        }

        index = Mathf.Clamp(index, 0, entries.Count - 1);
        if (IsAvailable(entries[index]))
        {
            if (step != 0)
            {
                for (int next = index + step; next >= 0 && next < entries.Count; next += step)
                {
                    if (IsAvailable(entries[next]))
                    {
                        return next;
                    }
                }
            }
            return index;
        }

        for (int offset = 1; offset < entries.Count; offset++)
        {
            if (index + offset < entries.Count && IsAvailable(entries[index + offset]))
            {
                return index + offset;
            }
            if (index - offset >= 0 && IsAvailable(entries[index - offset]))
            {
                return index - offset;
            }
        }
        return -1;
    }

    /// <summary>좌우는 목록 순서대로 이동하고 상하는 인접한 행에서 가장 가까운 열을 선택합니다.</summary>
    public static int MoveGrid<T>(IReadOnlyList<T> entries, int index, Vector2Int direction) where T : Component
    {
        if (direction.y == 0)
        {
            return MoveLinear(entries, index, direction.x);
        }

        index = MoveLinear(entries, index, 0);
        if (index < 0)
        {
            return index;
        }

        Canvas.ForceUpdateCanvases();
        Vector2 origin = Center(entries[index]);
        float nearestRow = float.PositiveInfinity;
        float nearestColumn = float.PositiveInfinity;
        int best = index;
        for (int i = 0; i < entries.Count; i++)
        {
            if (i == index || IsAvailable(entries[i]) == false)
            {
                continue;
            }

            Vector2 offset = Center(entries[i]) - origin;
            float row = offset.y * direction.y;
            float column = Mathf.Abs(offset.x);
            if (row <= 1f || row > nearestRow + 1f)
            {
                continue;
            }
            if (row < nearestRow - 1f || column < nearestColumn)
            {
                best = i;
                nearestRow = row;
                nearestColumn = column;
            }
        }
        return best;
    }

    /// <summary>화면에서 방향키가 가리키는 방향의 가까운 항목을 찾습니다.</summary>
    public static T MoveSpatial<T>(IReadOnlyList<T> entries, T current, Vector2Int direction,
        Predicate<T> canSelect = null) where T : Component
    {
        bool hasCurrent = IsAvailable(current) && (canSelect == null || canSelect(current));
        if (hasCurrent && direction == Vector2Int.zero)
        {
            return current;
        }

        Vector2 origin = hasCurrent ? Center(current) : Vector2.zero;
        Vector2 axis = ((Vector2)direction).normalized;
        T best = hasCurrent ? current : null;
        float bestScore = float.PositiveInfinity;
        foreach (var entry in entries)
        {
            if (IsAvailable(entry) == false || entry == current || (canSelect != null && canSelect(entry) == false))
            {
                continue;
            }
            if (hasCurrent == false)
            {
                return entry;
            }

            Vector2 offset = Center(entry) - origin;
            float forward = Vector2.Dot(offset, axis);
            if (forward <= 1f)
            {
                continue;
            }

            float side = Mathf.Abs(Vector2.Dot(offset, Vector2.Perpendicular(axis)));
            float score = forward + side * 3f;
            if (score < bestScore)
            {
                bestScore = score;
                best = entry;
            }
        }
        return best;
    }

    public static bool Press(Button button)
    {
        if (IsAvailable(button) == false)
        {
            return false;
        }

        button.onClick.Invoke();
        return true;
    }

    private static bool IsAvailable(Component entry)
    {
        if (entry == null || entry.gameObject.activeInHierarchy == false)
        {
            return false;
        }
        if (entry is Button button)
        {
            return button.isActiveAndEnabled && button.IsInteractable();
        }
        return true;
    }

    private static Vector2 Center(Component entry)
    {
        var rect = (RectTransform)entry.transform;
        var canvas = rect.GetComponentInParent<Canvas>();
        Camera camera = null;
        if (canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            camera = canvas.rootCanvas.worldCamera;
        }
        return RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
    }

    /// <summary>스크롤 영역 밖의 선택 항목을 보이도록 이동합니다.</summary>
    public static void Reveal(RectTransform target)
    {
        var scroll = target.GetComponentInParent<ScrollRect>();
        if (scroll == null || scroll.content == null || target.IsChildOf(scroll.content) == false)
        {
            return;
        }

        Canvas.ForceUpdateCanvases();
        var viewport = scroll.viewport;
        if (viewport == null)
        {
            viewport = (RectTransform)scroll.transform;
        }

        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, target);
        Vector2 hidden = (Vector2)RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, scroll.content).size
            - viewport.rect.size;
        if (scroll.horizontal && hidden.x > 0f)
        {
            float offset = RevealOffset(bounds.min.x, bounds.max.x, viewport.rect.xMin, viewport.rect.xMax);
            if (offset != 0f)
            {
                scroll.StopMovement();
                scroll.horizontalNormalizedPosition = Mathf.Clamp01(scroll.horizontalNormalizedPosition + offset / hidden.x);
            }
        }
        if (scroll.vertical && hidden.y > 0f)
        {
            float offset = RevealOffset(bounds.min.y, bounds.max.y, viewport.rect.yMin, viewport.rect.yMax);
            if (offset != 0f)
            {
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + offset / hidden.y);
            }
        }
    }

    private static float RevealOffset(float min, float max, float viewportMin, float viewportMax)
    {
        if (min < viewportMin)
        {
            return min - viewportMin;
        }
        if (max > viewportMax)
        {
            return max - viewportMax;
        }
        return 0f;
    }
}
