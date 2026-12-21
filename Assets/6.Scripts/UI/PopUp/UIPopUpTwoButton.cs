using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class UIPopUpTwoButton : UIPopUp
{
    [SerializeField] TextMeshProUGUI titleText;
    [SerializeField] TextMeshProUGUI contextText;
    [SerializeField] TextMeshProUGUI confirmText;
    [SerializeField] TextMeshProUGUI cancelText;
    [SerializeField] Button confirmButton;
    [SerializeField] Button cancelButton;

    string title, context, confirm, cancel;
    private bool cancelClosesPopup;
    private Button[] keyboardButtons;
    private Button keyboardButton;

    public override bool UsesKeyboardNavigation => keyboardButtons != null;

    public override void HandleKeyboard(UIKeyboardInput input)
    {
        keyboardButton = UIKeyboardNavigation.MoveSpatial(keyboardButtons, keyboardButton, input.Direction);
        UIManager.Instance.ShowKeyboardCursor(keyboardButton, UIKeyboardCursorStyle.Skill);
        if (input.Confirm)
        {
            UIKeyboardNavigation.Press(keyboardButton);
        }
    }

    public void SetData(string title, string messsage, string confirmText,
        string cancelText, UnityAction onConfirm, UnityAction onCancel, bool keyboardConfirmation = false)
    {
        keyboardButtons = keyboardConfirmation ? new[] { confirmButton, cancelButton } : null;
        keyboardButton = confirmButton;
        this.title = title;
        this.context = messsage;
        this.confirm = confirmText;
        this.cancel = cancelText;
        cancelClosesPopup = onCancel == null;


        if (confirmButton != null)
        {
            if (confirmButton != null)
            {
                confirmButton.onClick.RemoveAllListeners();

                if (onConfirm != null)
                {
                    confirmButton.onClick.AddListener(onConfirm);
                }

                confirmButton.onClick.AddListener(CloseUI);
            }
        }

        if (cancelButton != null)
        {
            if (cancelButton != null)
            {
                cancelButton.onClick.RemoveAllListeners();

                if (onCancel != null)
                {
                    cancelButton.onClick.AddListener(onCancel);
                }
                else
                {
                    cancelButton.onClick.AddListener(CloseUI);
                }
            }
        }

        ShowPopUp();
    }

    protected override void DrawPopUp()
    {
        if (titleText != null)
        {
            titleText.text = LocalizationManager.Instance.SafeInvoke(v => v.GetText(title));
        }

        if (contextText != null)
        {
            contextText.text = LocalizationManager.Instance.SafeInvoke(v => v.GetText(context));
        }

        if (confirmText != null)
        {
            confirmText.text = LocalizationManager.Instance.SafeInvoke(v => v.GetText(confirm));
        }

        if (cancelText != null)
        {
            string label = LocalizationManager.Instance.SafeInvoke(localization => localization.GetText(cancel), cancel);
            cancelText.text = cancelClosesPopup ? $"[Esc] {label}" : label;
        }
    }
}
