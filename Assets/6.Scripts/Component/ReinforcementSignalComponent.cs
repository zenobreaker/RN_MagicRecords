using UnityEngine;

/// <summary>신호를 보내는 동안 신호등과 빛기둥을 표시하고, 신호가 끝나면 증원을 부릅니다.</summary>
[DisallowMultipleComponent]
public sealed class ReinforcementSignalComponent : MonoBehaviour
{
    [Header("Reinforcement")]
    [SerializeField, Tooltip("증원 신호를 사용하는 AI 패턴 슬롯입니다. 호출 횟수를 모두 쓰거나 전투 인원이 가득 차면 사용하지 않습니다.")]
    private string patternSlot = "signal";
    [SerializeField] private int monsterID = 103;
    [SerializeField, Min(1)] private int spawnCount = 2;
    [SerializeField, Min(1), Tooltip("한 개체가 성공시킬 수 있는 최대 호출 횟수입니다.")]
    private int maximumCalls = 2;
    [SerializeField, Min(1), Tooltip("증원을 포함한 동시 전투 인원의 상한입니다.")]
    private int maximumActiveEnemies = 6;
    [SerializeField, Min(0f)] private float spawnRadius = 2.5f;

    [Header("Beacon")]
    [SerializeField] private GameObject beacon;
    [SerializeField] private Transform beam;
    [SerializeField] private Light signalLight;
    [SerializeField, Min(0.1f)] private float beamHeight = 5f;
    [SerializeField, Min(0.01f)] private float beamWidth = 0.14f;
    [SerializeField, Min(0f)] private float lightIntensity = 6f;
    [SerializeField, Min(0.1f)] private float startBlinkRate = 2f;
    [SerializeField, Min(0.1f)] private float endBlinkRate = 10f;

    private Enemy owner;
    private AIController controller;
    private float signalDuration;
    private float signalElapsed;
    private float blinkPhase;
    private int callCount;
    private bool isSignaling;
    private bool isPatternUsable;

    private void Awake()
    {
        owner = GetComponent<Enemy>();
        controller = GetComponent<AIController>();
        beacon.SafeInvoke(value => value.SetActive(false));
    }

    /// <summary>풀에서 다시 등장할 때 호출 횟수와 패턴 사용 여부를 되돌립니다.</summary>
    private void OnEnable()
    {
        callCount = 0;
        SetPatternUsable(true);
    }

    private void OnDisable()
    {
        EndSignal();
    }

    /// <summary>지정한 시간 동안 점점 빨라지는 신호를 표시합니다.</summary>
    public void BeginSignal(float duration)
    {
        signalDuration = Mathf.Max(0.01f, duration);
        signalElapsed = 0f;
        blinkPhase = 0f;
        isSignaling = true;
        beacon.SafeInvoke(value => value.SetActive(true));
        UpdateBeacon();
    }

    /// <summary>신호가 끝나거나 끊기면 표시를 끕니다.</summary>
    public void EndSignal()
    {
        isSignaling = false;
        beacon.SafeInvoke(value => value.SetActive(false));
    }

    /// <summary>불러도 등장할 자리가 없으면 신호 대신 다른 공격을 고르게 합니다.</summary>
    private void RefreshPatternUsable()
    {
        SpawnManager spawner = owner.SafeInvoke(value => value.Spawner);
        bool canCall = spawner != null && callCount < maximumCalls && spawner.ActiveEnemyCount < maximumActiveEnemies;
        if (canCall != isPatternUsable)
        {
            SetPatternUsable(canCall);
        }
    }

    private void SetPatternUsable(bool usable)
    {
        isPatternUsable = usable;
        controller.SafeInvoke(value => value.SetPatternUsable(patternSlot, usable));
    }

    private void Update()
    {
        if (isSignaling == false)
        {
            RefreshPatternUsable();
            return;
        }

        signalElapsed += Time.deltaTime;
        blinkPhase += Time.deltaTime * Mathf.Lerp(startBlinkRate, endBlinkRate, signalElapsed / signalDuration);
        UpdateBeacon();
    }

    /// <summary>신호 진행도에 따라 빛기둥을 높이고 깜빡임을 빠르게 합니다.</summary>
    private void UpdateBeacon()
    {
        float progress = Mathf.Clamp01(signalElapsed / signalDuration);
        float blink = Mathf.Lerp(0.35f, 1f, 0.5f + 0.5f * Mathf.Cos(blinkPhase * Mathf.PI * 2f));
        if (signalLight != null)
        {
            signalLight.intensity = lightIntensity * blink;
        }

        if (beam != null)
        {
            // 기본 원기둥의 높이는 2이므로 절반 크기로 바닥에서 위로 늘립니다.
            float halfHeight = Mathf.Lerp(0.1f, beamHeight, progress) * 0.5f;
            beam.localScale = new Vector3(beamWidth * blink, halfHeight, beamWidth * blink);
            beam.localPosition = Vector3.up * halfHeight;
        }
    }

    /// <summary>동시 전투 인원 상한 안에서 주변에 증원을 등장시킵니다.</summary>
    public void CallReinforcements()
    {
        SpawnManager spawner = owner.SafeInvoke(value => value.Spawner);
        if (spawner == null || callCount >= maximumCalls)
        {
            return;
        }

        int count = Mathf.Min(spawnCount, maximumActiveEnemies - spawner.ActiveEnemyCount);
        int spawned = 0;
        float startAngle = Random.Range(0f, 360f);
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = Quaternion.Euler(0f, startAngle + 360f / count * i, 0f) * Vector3.forward;
            Enemy reinforcement = spawner.SpawnReinforcement(
                monsterID, transform.position + direction * spawnRadius, transform.rotation);
            if (reinforcement != null)
            {
                spawned++;
            }
        }

        if (spawned > 0)
        {
            callCount++;
        }
    }
}
