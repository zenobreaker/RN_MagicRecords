using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class UIResultPage : UiBase
{
    [Header("UI Components")]
    [SerializeField] private TextMeshProUGUI resultText;
    [SerializeField] private Image illust;
    [SerializeField] private Image fadeImage; // ÀüÃ¼È­¸éÀ» µ¤´Â °ËÀº ¹İÅõ¸í ÀÌ¹ÌÁö
    [SerializeField] private GameObject contentGroup; // ÅØ½ºÆ®, ÀÏ·¯½ºÆ®, ¹öÆ°À» ´ãÀº ºÎ¸ğ °´Ã¼
    [SerializeField] private Button confirmButton;

    [Header("Resources")]
    [SerializeField] private Sprite winSprite;
    [SerializeField] private Sprite loseSprite;

    private bool isSuccess;

    public override bool UsesKeyboardNavigation => true;

    /// <summary>í‚¤ë³´ë“œ í™•ì¸ ì…ë ¥ì„ ê²°ê³¼ í™”ë©´ì˜ ë²„íŠ¼ìœ¼ë¡œ ì „ë‹¬í•©ë‹ˆë‹¤.</summary>
    public override void HandleKeyboard(UIKeyboardInput input)
    {
        UIManager.Instance.SafeInvoke(manager => manager.ShowKeyboardCursor(confirmButton, UIKeyboardCursorStyle.Skill));
        if (input.Confirm)
        {
            UIKeyboardNavigation.Press(confirmButton);
        }
    }

    protected override void Awake()
    {
        base.Awake();

        confirmButton.onClick.AddListener(OnConfirmClicked);

        if (fadeImage != null)
        {
            fadeImage.gameObject.SetActive(false);
        }

        if (contentGroup != null)
        {
            contentGroup.gameObject.SetActive(false);
        }
    }

    public void Show(bool isWin)
    {
        isSuccess = isWin;

        if (fadeImage != null)
        {
            fadeImage.gameObject.SetActive(true);
        }

        if (contentGroup != null)
        {
            contentGroup.gameObject.SetActive(true);
        }

        if (isWin)
        {
            if (resultText != null)
            {
                resultText.text = "STAGE CLEAR";
            }
        }
        else
        {
            if (resultText != null)
            {
                resultText.text = "STAGE FAILED";
            }
        }
    }

    private void OnConfirmClicked()
    {
        // ÀÏ¹İÀûÀÎ ½ºÅ×ÀÌÁö Å¬¸®¾î·Î ÀÎÇÑ ÅğÀå
        // ½ºÅ×ÀÌÁö ¼±ÅÃ ¾ÀÀ¸·Î ÀÌµ¿
        SceneManager.LoadScene("StageSelectScene");

        UIManager.Instance?.CloseTopUI();
    }
}


