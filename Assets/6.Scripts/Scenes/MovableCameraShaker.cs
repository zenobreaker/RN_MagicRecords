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

        impulse.GenerateImpulseWithForce(strongHit ? Mathf.Clamp01(shakeStrength * 1.6f) : shakeStrength);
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

        if (listener == null)
        {
            listener = FindFirstObjectByType<CinemachineImpulseListener>();
        }
        if (listener != null)
        {
            listener.ReactionSettings.m_SecondaryNoise = settings;
        }
        PlayHitImpulse();
    }
}
