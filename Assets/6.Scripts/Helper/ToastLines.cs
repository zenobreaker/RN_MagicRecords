using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;

/// <summary>여러 줄의 대사를 화면 알림으로 차례차례 보여 줍니다. 슬로우모션과 관계없이 같은 간격으로 나옵니다.</summary>
public static class ToastLines
{
    private const float DefaultInterval = 2f;

    public static void Show(IReadOnlyList<string> keys, float interval = DefaultInterval)
    {
        if (keys != null && keys.Count > 0)
        {
            ShowAsync(keys, interval).Forget();
        }
    }

    private static async UniTaskVoid ShowAsync(IReadOnlyList<string> keys, float interval)
    {
        for (int i = 0; i < keys.Count; i++)
        {
            if (i > 0)
            {
                await UniTask.Delay(TimeSpan.FromSeconds(interval), ignoreTimeScale: true);
            }

            // 기다리는 동안 게임이 종료되었으면 남은 대사를 버립니다.
            if (UIManager.Instance == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(keys[i]) == false)
            {
                UIManager.Instance.ShowToast(keys[i]);
            }
        }
    }
}
