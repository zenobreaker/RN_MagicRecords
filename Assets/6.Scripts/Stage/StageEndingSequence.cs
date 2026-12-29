using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>전투 결과가 확정된 뒤 결과 UI가 열리기 전까지의 사망·보스 처치 연출을 재생합니다.</summary>
public sealed class StageEndingSequence : MonoBehaviour
{
    private const string DeadStateName = "Dead";
    private static readonly int DissolveAmountHash = Shader.PropertyToID("_DissolveAmount");
    private static readonly int DissolveScaleHash = Shader.PropertyToID("_DissolveScale");
    private static readonly int DissolveEdgeWidthHash = Shader.PropertyToID("_DissolveEdgeWidth");
    private static readonly int DissolveEdgeColorHash = Shader.PropertyToID("_DissolveEdgeColor");

    [Header("Player Death")]
    [Tooltip("비네트가 설정된 전용 볼륨. 평소에는 가중치가 0입니다.")]
    [SerializeField] private Volume vignetteVolume;
    [Tooltip("캐릭터 발밑에서 비네트 중심까지의 높이")]
    [SerializeField] private float vignetteCenterHeight = 0.8f;
    [SerializeField, Min(0f)] private float vignetteDelay = 0.25f;
    [SerializeField, Min(0.01f)] private float vignetteDuration = 1.2f;
    [Tooltip("비네트가 모두 좁혀진 뒤 결과창을 열기 전까지의 시간")]
    [SerializeField, Min(0f)] private float resultDelay = 0.7f;

    [Header("Boss Defeat - Slow Motion")]
    [Tooltip("시간에 따른 게임 속도. 가로축은 진행도, 세로축은 배속입니다.")]
    [SerializeField]
    private AnimationCurve slowMotionCurve = new AnimationCurve(
        new Keyframe(0f, 0.12f, 0f, 0f), new Keyframe(0.35f, 0.2f, 0.4f, 0.4f), new Keyframe(1f, 1f, 1.6f, 0f));
    [Tooltip("정상 속도로 돌아올 때까지의 실제 시간(초)")]
    [SerializeField, Min(0.01f)] private float slowMotionDuration = 1.8f;

    [Header("Boss Defeat - Camera")]
    [SerializeField] private Transform cameraAnchor;
    [SerializeField, Min(0.01f)] private float cameraMoveDuration = 0.7f;
    [SerializeField, Min(0.01f)] private float cameraReturnDuration = 0.7f;

    [Header("Boss Defeat - Dissolve")]
    [Tooltip("디졸브 셰이더와 테두리 설정을 가진 재질")]
    [SerializeField] private Material dissolveMaterial;
    [Tooltip("사망 애니메이션이 끝나기를 기다리는 최대 시간")]
    [SerializeField, Min(0f)] private float deadAnimationTimeout = 2.5f;
    [SerializeField, Min(0.01f)] private float dissolveDuration = 1.3f;

    /// <summary>연출 중에는 일시정지·옵션 창을 열지 않습니다.</summary>
    public static bool IsPlaying
    {
        get;
        private set;
    }

    private void Awake()
    {
        IsPlaying = false;
        if (vignetteVolume != null)
        {
            vignetteVolume.weight = 0f;
        }
    }

    private void OnDestroy()
    {
        IsPlaying = false;
    }

    /// <summary>전투 결과에 맞는 연출을 재생하고 끝날 때까지 기다립니다.</summary>
    public async UniTask PlayAsync(StageResult result, CancellationToken token)
    {
        Player player = PlayerManager.Instance.SafeInvoke(manager => manager.GetCurrentPlayer());
        bool bossDefeated = result.IsSuccess && result.DefeatedBoss != null &&
            result.DefeatedBoss.isActiveAndEnabled;
        if (player == null || (result.IsPlayerDead == false && bossDefeated == false))
        {
            return;
        }

        IsPlaying = true;
        try
        {
            player.LockForStageEnding();
            if (result.IsPlayerDead)
            {
                await PlayPlayerDeathAsync(player, token);
            }
            else
            {
                await PlayBossDefeatAsync(result.DefeatedBoss, player, token);
            }
        }
        finally
        {
            IsPlaying = false;
        }
    }

    /// <summary>쓰러지는 캐릭터를 중심으로 화면 가장자리를 어둡게 좁힙니다.</summary>
    private async UniTask PlayPlayerDeathAsync(Player player, CancellationToken token)
    {
        StopEnemies();
        await UniTask.Delay(TimeSpan.FromSeconds(vignetteDelay), cancellationToken: token);

        Vignette vignette = null;
        if (vignetteVolume != null)
        {
            vignetteVolume.profile.TryGet(out vignette);
        }

        float elapsed = 0f;
        while (elapsed < vignetteDuration)
        {
            elapsed += Time.deltaTime;
            UpdateVignette(vignette, player, Mathf.SmoothStep(0f, 1f, elapsed / vignetteDuration));
            await UniTask.Yield(PlayerLoopTiming.PostLateUpdate, token);
        }

        await UniTask.Delay(TimeSpan.FromSeconds(resultDelay), cancellationToken: token);
    }

    /// <summary>비네트의 중심을 화면에 보이는 캐릭터 위치로 맞춥니다.</summary>
    private void UpdateVignette(Vignette vignette, Player player, float weight)
    {
        Camera view = Camera.main;
        if (vignette == null || view == null || player == null)
        {
            return;
        }

        Vector3 center = view.WorldToViewportPoint(player.transform.position + Vector3.up * vignetteCenterHeight);
        vignette.center.Override(new Vector2(center.x, center.y));
        vignetteVolume.weight = weight;
    }

    /// <summary>쓰러진 캐릭터를 계속 공격하지 않도록 남은 적을 멈춥니다.</summary>
    private static void StopEnemies()
    {
        BattleManager battle = BattleManager.Instance;
        if (battle == null)
        {
            return;
        }

        foreach (Character enemy in battle.CurrentEnemies)
        {
            if (enemy != null && enemy.TryGetComponent<AIBehaviourComponent>(out var ai))
            {
                ai.SetCanMove(false);
            }
        }
    }

    /// <summary>슬로우모션과 함께 보스를 비춘 뒤 디졸브로 지우고 카메라를 캐릭터에게 돌려놓습니다.</summary>
    private async UniTask PlayBossDefeatAsync(Enemy boss, Player player, CancellationToken token)
    {
        boss.HoldBodyForEnding();
        CinemachineCamera view = null;
        Camera.main.SafeInvoke(main => main.TryGetComponent(out view));
        try
        {
            if (view != null && cameraAnchor != null)
            {
                cameraAnchor.position = player.transform.position;
                view.Target.TrackingTarget = cameraAnchor;
            }

            await UniTask.WhenAll(
                PlaySlowMotionAsync(token),
                MoveCameraAsync(boss.transform, cameraMoveDuration, token));
            await WaitDeadAnimationAsync(boss, token);
            await DissolveAsync(boss, token);
            await MoveCameraAsync(player.transform, cameraReturnDuration, token);
        }
        finally
        {
            if (view != null && player != null)
            {
                view.Target.TrackingTarget = player.transform;
            }
        }
    }

    /// <summary>처치 순간 프레임이 끊겨도 연출이 건너뛰지 않도록 한 프레임의 실제 시간을 제한합니다.</summary>
    private static float RealDeltaTime()
    {
        return Mathf.Min(Time.unscaledDeltaTime, 0.05f);
    }

    /// <summary>느려진 게임 속도를 곡선에 따라 정상으로 되돌립니다.</summary>
    private async UniTask PlaySlowMotionAsync(CancellationToken token)
    {
        try
        {
            float elapsed = 0f;
            while (elapsed < slowMotionDuration)
            {
                // 다른 UI가 시간을 멈춘 동안에는 배속을 덮어쓰지 않습니다.
                if (Time.timeScale > 0f)
                {
                    Time.timeScale = Mathf.Clamp(slowMotionCurve.Evaluate(elapsed / slowMotionDuration), 0.01f, 1f);
                    elapsed += RealDeltaTime();
                }

                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }
        }
        finally
        {
            if (Time.timeScale > 0f)
            {
                Time.timeScale = 1f;
            }
        }
    }

    /// <summary>게임 속도와 관계없이 일정한 시간 동안 카메라 기준점을 옮깁니다.</summary>
    private async UniTask MoveCameraAsync(Transform target, float duration, CancellationToken token)
    {
        if (cameraAnchor == null)
        {
            return;
        }

        Vector3 start = cameraAnchor.position;
        float elapsed = 0f;
        while (elapsed < duration && target != null)
        {
            if (Time.timeScale > 0f)
            {
                elapsed += RealDeltaTime();
            }

            cameraAnchor.position = Vector3.Lerp(start, target.position, Mathf.SmoothStep(0f, 1f, elapsed / duration));
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }
    }

    /// <summary>사망 동작이 있는 보스만 동작이 끝날 때까지 기다립니다.</summary>
    private async UniTask WaitDeadAnimationAsync(Enemy boss, CancellationToken token)
    {
        Animator animator = boss.GetComponentInChildren<Animator>();
        float elapsed = 0f;
        while (animator != null && elapsed < deadAnimationTimeout)
        {
            AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
            if (current.IsName(DeadStateName) && animator.IsInTransition(0) == false)
            {
                AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(0);
                bool hasMotion = clips.Length > 0 && clips[0].clip != null && clips[0].clip.empty == false;
                if (hasMotion == false || current.normalizedTime >= 1f)
                {
                    return;
                }
            }

            elapsed += Time.deltaTime;
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }
    }

    /// <summary>보스의 재질을 잠시 디졸브 셰이더로 바꿔 지운 뒤, 풀에서 재사용할 수 있게 되돌립니다.</summary>
    private async UniTask DissolveAsync(Enemy boss, CancellationToken token)
    {
        var originals = new List<(Material material, Shader shader, int renderQueue)>();
        try
        {
            if (dissolveMaterial != null)
            {
                foreach (Renderer target in boss.GetComponentsInChildren<Renderer>())
                {
                    if (target is MeshRenderer || target is SkinnedMeshRenderer)
                    {
                        ApplyDissolve(target, originals);
                    }
                }
            }

            float elapsed = 0f;
            while (originals.Count > 0 && elapsed < dissolveDuration)
            {
                elapsed += Mathf.Min(Time.deltaTime, RealDeltaTime());
                foreach (var original in originals)
                {
                    original.material.SetFloat(DissolveAmountHash, Mathf.Clamp01(elapsed / dissolveDuration));
                }

                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }
        }
        finally
        {
            boss.SafeInvoke(target => target.ReleaseBodyAfterEnding());
            foreach (var original in originals)
            {
                if (original.material != null)
                {
                    original.material.shader = original.shader;
                    original.material.renderQueue = original.renderQueue;
                }
            }
        }
    }

    /// <summary>원래 텍스처와 색은 유지하고 셰이더와 디졸브 설정만 적용합니다.</summary>
    private void ApplyDissolve(Renderer target, List<(Material material, Shader shader, int renderQueue)> originals)
    {
        foreach (Material material in target.materials)
        {
            if (material == null)
            {
                continue;
            }

            originals.Add((material, material.shader, material.renderQueue));
            material.shader = dissolveMaterial.shader;
            material.SetFloat(DissolveAmountHash, 0f);
            material.SetFloat(DissolveScaleHash, dissolveMaterial.GetFloat(DissolveScaleHash));
            material.SetFloat(DissolveEdgeWidthHash, dissolveMaterial.GetFloat(DissolveEdgeWidthHash));
            material.SetColor(DissolveEdgeColorHash, dissolveMaterial.GetColor(DissolveEdgeColorHash));
        }
    }
}
