using UnityEngine;
using UnityEngine.UI;

/// <summary>스킬 아이콘에 모디파이어 프레임을 1번, 2번 순으로 겹쳐 표시합니다.</summary>
public sealed class SkillModifierFrameUI : MonoBehaviour
{
    [SerializeField] private Image iconImage;
    [SerializeField] private Image framedIconImage;
    [SerializeField] private Image firstFrame;
    [SerializeField] private Image secondFrame;

    /// <summary>레코드에 지정된 한 개의 프레임 슬롯을 표시합니다.</summary>
    public void SetRecordFrame(Sprite frame, int order)
    {
        SetFrames(order == 1 ? frame : null, order == 2 ? frame : null);
    }

    /// <summary>금색 프레임 위에 파란색 프레임을 표시하고 중앙에 아이콘을 맞춥니다.</summary>
    public void SetFrames(Sprite first, Sprite second)
    {
        firstFrame.SafeInvoke(image =>
        {
            image.sprite = first;
            image.enabled = first != null;
        });
        secondFrame.SafeInvoke(image =>
        {
            image.sprite = second;
            image.enabled = second != null;
        });

        bool decorated = first != null || second != null;
        Sprite icon = iconImage.SafeInvoke(image => image.sprite);
        framedIconImage.SafeInvoke(image =>
        {
            image.sprite = icon;
            image.enabled = decorated && icon != null;
        });
        iconImage.SafeInvoke(image => image.enabled = decorated == false && icon != null);
    }
}
