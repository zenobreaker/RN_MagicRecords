using Unity.Cinemachine;
using UnityEngine;

public class MovableCameraShaker : MonoBehaviour
{
    private static MovableCameraShaker instance;

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
        }

        DontDestroyOnLoad(gameObject);
    }

    public static MovableCameraShaker Instance
    {
        get
        {
            return instance;
        }
    }

    private CinemachineImpulseSource impulse;
    private CinemachineImpulseListener listener;
    [Tooltip("진동 강도 배율입니다. 0이면 카메라 진동을 끕니다.")]
    [SerializeField, Range(0f, 1f)] private float shakeStrength = 0.35f;
    [Tooltip("연속 적중 시 진동이 겹치지 않도록 하는 최소 간격입니다.")]
    [SerializeField, Min(0.05f)] private float minimumShakeInterval = 0.2f;
    private float nextShakeTime;
    private float nextStrongShakeTime;

    // 프리셋 충격이 끝난 뒤에도 남는 잔진동이 사라질 때까지의 여유 시간입니다.
    private const float PresetNoiseTail = 0.6f;
    private NoiseSettings hitNoise;
    private SO_CameraShakePreset currentPreset;
    private float nextPresetTime;
    private float presetNoiseEndTime;
    private bool isPresetNoiseActive;

    private void Start()
    {
        impulse = GetComponent<CinemachineImpulseSource>();
    }

    /// <summary>일반 타격 진동을 재생합니다.</summary>
    public void PlayHitImpulse()
    {
        PlayHitImpulse(false);
    }

    /// <summary>강한 피격은 일반 타격 직후에도 허용하되 같은 강도의 연속 진동은 제한합니다.</summary>
    public void PlayHitImpulse(bool strongHit)
    {
        float availableTime = strongHit ? nextStrongShakeTime : nextShakeTime;
        if (impulse == null || shakeStrength <= 0f || Time.timeScale <= 0f || Time.time < availableTime)
        {
            return;
        }

        nextShakeTime = Time.time + minimumShakeInterval;
        if (strongHit)
        {
            nextStrongShakeTime = nextShakeTime;
        }

        RestoreHitNoise();
        impulse.GenerateImpulseWithForce(strongHit ? Mathf.Clamp01(shakeStrength * 1.6f) : shakeStrength);
    }

    /// <summary>스킬 전용 프리셋을 재생합니다. 일반 타격 간격에 막히지 않으며, 직후의 약한 타격 진동만 겹치지 않게 미룹니다.</summary>
    public void PlayPreset(SO_CameraShakePreset preset)
    {
        if (preset == null || preset.impulse == null || preset.force <= 0f || shakeStrength <= 0f || Time.timeScale <= 0f)
        {
            return;
        }
        if (preset == currentPreset && Time.time < nextPresetTime)
        {
            return;
        }

        currentPreset = preset;
        nextPresetTime = Time.time + preset.minimumInterval;
        nextShakeTime = Mathf.Max(nextShakeTime, Time.time + minimumShakeInterval);

        presetNoiseEndTime = Time.time + preset.impulse.ImpulseDuration + PresetNoiseTail;
        isPresetNoiseActive = true;
        SetListenerNoise(preset.settings);

        Vector3 velocity = preset.direction.normalized * (preset.force * shakeStrength);
        preset.impulse.CreateEvent(transform.position, velocity);
    }

    /// <summary>스킬 잔진동이 끝난 뒤의 일반 타격은 기존 타격용 노이즈로 되돌립니다.</summary>
    private void RestoreHitNoise()
    {
        if (isPresetNoiseActive == false || Time.time < presetNoiseEndTime)
        {
            return;
        }

        isPresetNoiseActive = false;
        SetListenerNoise(hitNoise);
    }

    private void SetListenerNoise(NoiseSettings settings)
    {
        if (listener == null)
        {
            listener = FindFirstObjectByType<CinemachineImpulseListener>();
            if (listener != null && hitNoise == null)
            {
                hitNoise = listener.ReactionSettings.m_SecondaryNoise;
            }
        }
        if (listener != null)
        {
            listener.ReactionSettings.m_SecondaryNoise = settings;
        }
    }

    public virtual void Play_Impulse(ActionData data)
    {
        if (impulse == null || data == null || data.csp == null)
        {
            return;
        }

        Play_Impulse(data.csp.settings);
    }

    public void Play_Impulse(NoiseSettings settings)
    {
        if (settings == null)
        {
            return;
        }

        hitNoise = settings;
        isPresetNoiseActive = false;
        SetListenerNoise(settings);
        PlayHitImpulse();
    }
}
