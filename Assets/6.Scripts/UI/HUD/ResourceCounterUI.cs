using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>Reusable icon/count display. Other resource systems can call SetCount directly.</summary>
public class ResourceCounterUI : MonoBehaviour
{
    [System.Serializable]
    private struct ElementColor
    {
        public MagicElement element;
        public Color color;
    }

    [Header("Optional magic bullet event source")]
    [SerializeField] private SO_SkillEventHandler handler;
    [SerializeField] private bool bindMagicBulletEvents = true;
    [Header("Resource display")]
    [FormerlySerializedAs("bulletUIObj")]
    [SerializeField] private ResourceIconUI iconPrefab;
    [SerializeField, Min(1)] private int maxVisibleIcons = 10;
    [SerializeField] private TMP_Text countText;
    [Header("Magic bullet element")]
    [Tooltip("속성 탄환에 쓰는 무채색 아이콘. 아래 색상이 곱해집니다.")]
    [SerializeField] private Sprite elementIcon;
    [SerializeField] private ElementColor[] elementColors;
    private readonly List<ResourceIconUI> icons = new List<ResourceIconUI>();
    private Image defaultAppearance;
    private int currentCount;
    private SO_SkillEventHandler subscribedHandler;

    public int MaxVisibleIcons
    {
        get
        {
            return maxVisibleIcons;
        }
        set
        {
            maxVisibleIcons = Mathf.Max(1, value);
            SetCount(currentCount);
        }
    }

    private void OnEnable()
    {
        if (bindMagicBulletEvents)
        {
            if (handler == null)
            {
                handler = SkillManager.Instance.SafeInvoke(v => v.SkillEventHandler);
            }

            subscribedHandler = handler;
            if (subscribedHandler != null)
            {
                subscribedHandler.OnUpdateMagicBulletLoad += OnCapacityChanged;
                subscribedHandler.OnChangeBullets += OnBulletsChanged;
                currentCount = subscribedHandler.MagicBulletCount;
            }
        }
        SetCount(currentCount);
    }

    private void OnDisable()
    {
        if (subscribedHandler == null)
        {
            return;
        }

        subscribedHandler.OnUpdateMagicBulletLoad -= OnCapacityChanged;
        subscribedHandler.OnChangeBullets -= OnBulletsChanged;
        subscribedHandler = null;
    }

    private void OnCapacityChanged(int capacity)
    {
        SetCount(Mathf.Min(currentCount, Mathf.Max(0, capacity)));
    }
    private void OnBulletsChanged(Queue<BulletData> resources)
    {
        SetCount(resources == null ? 0 : resources.Count);
    }

    public void SetCount(int count)
    {
        currentCount = Mathf.Max(0, count);
        int limit = Mathf.Max(1, maxVisibleIcons);
        bool compact = currentCount > limit;
        int visible = compact ? 1 : currentCount;
        if (iconPrefab == null)
        {
            return;
        }

        while (icons.Count < visible)
        {
            var icon = Instantiate(iconPrefab, transform);
            icon.transform.SetSiblingIndex(icons.Count);
            icons.Add(icon);
        }
        for (int i = 0; i < icons.Count; i++)
        {
            icons[i].gameObject.SetActive(i < visible);
        }
        RefreshElementColors();

        if (countText == null && compact)
        {
            var label = new GameObject("ResourceCount", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            label.transform.SetParent(transform, false);
            countText = label.GetComponent<TextMeshProUGUI>();
            countText.fontSize = 30;
            countText.alignment = TextAlignmentOptions.MidlineLeft;
            countText.raycastTarget = false;
            label.GetComponent<LayoutElement>().preferredHeight = 40;
        }
        if (countText != null)
        {
            countText.text = compact ? $"× {currentCount}" : string.Empty;
            countText.gameObject.SetActive(compact);
            countText.transform.SetAsLastSibling();
        }
    }

    /// <summary>앞에서부터 소모되는 순서대로 각 아이콘에 탄환의 속성 색을 입히고, 속성이 없으면 원래 모습으로 되돌립니다.</summary>
    private void RefreshElementColors()
    {
        if (defaultAppearance == null)
        {
            defaultAppearance = iconPrefab.GetComponent<Image>();
        }

        int index = 0;
        IReadOnlyCollection<BulletData> bullets = subscribedHandler != null ? subscribedHandler.MagicBullets : null;
        if (bullets != null)
        {
            foreach (BulletData bullet in bullets)
            {
                if (index >= icons.Count)
                {
                    break;
                }

                if (TryGetElementColor(bullet.element, out Color color))
                {
                    icons[index].SetAppearance(elementIcon, color);
                }
                else
                {
                    icons[index].SetAppearance(defaultAppearance.sprite, defaultAppearance.color);
                }
                index++;
            }
        }

        for (; index < icons.Count; index++)
        {
            icons[index].SetAppearance(defaultAppearance.sprite, defaultAppearance.color);
        }
    }

    private bool TryGetElementColor(MagicElement element, out Color color)
    {
        color = Color.white;
        if (element == MagicElement.None || elementIcon == null || elementColors == null)
        {
            return false;
        }

        foreach (ElementColor entry in elementColors)
        {
            if (entry.element == element)
            {
                color = entry.color;
                return true;
            }
        }
        return false;
    }
}
