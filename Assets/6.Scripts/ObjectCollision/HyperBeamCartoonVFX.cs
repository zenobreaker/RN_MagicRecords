using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 파괴광선(HyperBeam) 연출 컴포넌트. 빔용 원통 메시(Beam.fbx)를 겹쳐 그려
/// 짙은 내부 + 밝은 테두리의 코어, 바깥을 감싸는 어두운 소용돌이 띠, 외곽 글로우를 만들고
/// 빔과 수직인 총구 불꽃 링, 빛줄기/불꽃, 전기 아크, 착탄 글로우를 덧붙인다.
/// 판정과 수명은 BeamProjectile이 담당하고, 이 컴포넌트는 그 타이밍을 읽어 시각 연출만 처리한다.
/// </summary>
[RequireComponent(typeof(BeamProjectile))]
public class HyperBeamCartoonVFX
    : MonoBehaviour, ISpawnActivationHandler
{
    /// <summary>
    /// 빛줄기 하나의 런타임 상태. 풀링된 LineRenderer 하나에 대응한다.
    /// </summary>
    private struct StreakState
    {
        public bool IsActive;
        public bool IsAlongBeam;   // true: 빔을 따라 이동, false: 착탄/총구에서 튀는 불꽃
        public float Distance;     // 빔 방향 진행 거리 (IsAlongBeam)
        public float Speed;
        public float Angle;
        public float RadiusRatio;
        public float Length;
        public float Age;
        public float LifeTime;
        public Vector3 Position;   // 튀는 불꽃 위치
        public Vector3 Velocity;   // 튀는 불꽃 속도
        public bool HasNoDrag;     // 차지 중 빨려드는 입자는 감속하지 않음
    }

    [Header("Material / Mesh")]
    [SerializeField] private Material toonMaterial;
    [SerializeField] private Mesh beamMesh;                         // 빔용 원통 (Beam.fbx)
    [SerializeField] private bool beamMeshNoseAtMinZ = true;        // 뾰족한 시작점이 메시의 -Z 쪽인지

    [Header("Beam Colors")]
    [SerializeField, ColorUsage(true, true)] private Color rimColor = new Color(1.3f, 0.85f, 1.6f, 1f);     // 밝은 테두리/하이라이트
    [SerializeField, ColorUsage(true, true)] private Color innerColor = new Color(0.6f, 0.08f, 1.1f, 1f);   // 짙은 내부
    [SerializeField, ColorUsage(true, true)] private Color glowColor = new Color(0.35f, 0.05f, 0.7f, 1f);   // 바깥 글로우
    [SerializeField] private Color shadowColor = new Color(0.05f, 0f, 0.1f, 1f);                            // 어두운 리본/연기

    [Header("Electric Colors")]
    [SerializeField, ColorUsage(true, true)] private Color arcCoreColor = new Color(1.8f, 1.6f, 2.0f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color arcColor = new Color(0.9f, 0.4f, 1.4f, 1f);

    [Header("Beam Shape")]
    [SerializeField] private float widthMultiplier = 0.95f;      // 빔 판정 반지름 대비 코어 원통 반지름
    [SerializeField] private float chargeLineWidth = 0.12f;     // 발사 전 예고선 반지름 비율
    [SerializeField] private float swirlRadiusScale = 1.28f;     // 코어 대비 소용돌이 원통 크기
    [SerializeField] private float glowRadiusScale = 2.4f;      // 코어 대비 외곽 글로우 원통 크기
    [SerializeField] private float overshootScale = 1.8f;       // 발사 순간 튀어나오는 두께 배율
    [SerializeField] private float overshootTime = 0.16f;       // 오버슈트 후 정상 두께로 돌아오는 시간
    [SerializeField] private float fadeOutTime = 0.2f;          // 종료 전 가늘어지며 사라지는 시간
    [SerializeField] private float pulseAmplitude = 0.18f;      // 유지 중 두께 맥동 크기
    [SerializeField] private float steppedFps = 30f;            // 맥동/깜빡임 갱신 프레임

    [Header("Light Streaks")]
    [SerializeField] private int beamStreakCount = 40;          // 빔을 따라 날아가는 빛줄기 풀 크기
    [SerializeField] private float beamStreakRate = 120f;        // 초당 생성 수
    [SerializeField] private float beamStreakSpeedMin = 70f;    // 월드 단위/초
    [SerializeField] private float beamStreakSpeedMax = 110f;
    [SerializeField] private float beamStreakLengthMin = 2f;
    [SerializeField] private float beamStreakLengthMax = 5f;
    [SerializeField] private float beamStreakRadiusMin = 0.2f;  // 빔 시각 반지름 대비
    [SerializeField] private float beamStreakRadiusMax = 1.6f;
    [SerializeField] private float streakWidth = 0.12f;         // 빔 반지름 대비 두께

    [Header("Sparks")]
    [SerializeField] private int sparkCount = 80;               // 착탄/총구에서 튀는 불꽃 풀 크기
    [SerializeField] private float impactSparkRate = 100f;       // 발사 중 착탄 지점 초당 생성 수
    [SerializeField] private int muzzleBurstCount = 22;          // 발사 순간 총구에서 한 번에 튀는 수
    [SerializeField] private float sparkSpeedMin = 20f;
    [SerializeField] private float sparkSpeedMax = 42f;
    [SerializeField] private float sparkLifeMin = 0.12f;
    [SerializeField] private float sparkLifeMax = 0.35f;
    [SerializeField] private float sparkDrag = 8f;

    [Header("Electric Arcs")]
    [SerializeField] private int arcCount = 10;
    [SerializeField] private int arcSegments = 10;
    [SerializeField] private float arcRefreshInterval = 0.03f;
    [SerializeField] private float arcRadiusMin = 0.9f;         // 빔 시각 반지름 대비 아크 거리
    [SerializeField] private float arcRadiusMax = 2.0f;
    [SerializeField] private float arcLengthMin = 2.5f;         // 월드 단위 아크 길이
    [SerializeField] private float arcLengthMax = 7f;
    [SerializeField] private float arcJitter = 0.6f;            // 빔 반지름 대비 지그재그 폭
    [SerializeField] private float arcWidth = 0.12f;            // 빔 반지름 대비 아크 두께
    [SerializeField, Range(0f, 1f)] private float arcVisibleChance = 0.85f;

    [Header("Impact Arcs")]
    [SerializeField] private int impactArcCount = 6;
    [SerializeField] private float impactArcLength = 2.6f;      // 빔 반지름 대비 길이

    [Header("Muzzle")]
    [SerializeField] private float muzzleRingSize = 3.4f;            // 빔 반지름 대비 크기
    [SerializeField] private float muzzleRingPopTime = 0.08f;
    [SerializeField] private float muzzleSmokeSize = 2.8f;
    [SerializeField] private float muzzleGlowSize = 1.8f;
    [SerializeField] private float impactFlareSize = 3.4f;

    [Header("Intensity")]
    [SerializeField] private float swirlSpeed = 4.2f;                // 소용돌이 띠 회전 속도
    [SerializeField, Range(0f, 1f)] private float swirlCoverage = 0.75f;
    [SerializeField, Range(0f, 2f)] private float innerHot = 0.5f;   // 코어 내부/테두리 추가 밝기
    [SerializeField] private float chargeConvergeRate = 70f;         // 차지 중 총구로 빨려드는 입자 초당 수
    [SerializeField] private float chargeGlowMultiplier = 2.2f;      // 차지 끝 무렵 총구 에너지 구 배율
    [SerializeField] private float fireFlashSize = 6f;               // 발사 순간 섬광 크기 (빔 반지름 대비)
    [SerializeField] private float fireFlashTime = 0.1f;

    [Header("Pulse Rings")]
    [SerializeField] private int pulseRingCount = 8;                 // 빔을 따라 날아가는 충격파 링 풀 크기
    [SerializeField] private float pulseRingInterval = 0.09f;        // 0이면 끔
    [SerializeField] private float pulseRingSpeed = 34f;
    [SerializeField] private float pulseRingStartScale = 2.3f;       // 코어 반지름 대비
    [SerializeField] private float pulseRingEndScale = 3.5f;

    [Header("Impact Waves")]
    [SerializeField] private int impactWaveCount = 4;
    [SerializeField] private float impactWaveInterval = 0.14f;       // 0이면 끔
    [SerializeField] private float impactWaveDuration = 0.3f;
    [SerializeField] private float impactWaveSize = 4.5f;            // 빔 반지름 대비

    [Header("Camera Shake")]
    [SerializeField] private bool useCameraShake = true;             // MovableCameraShaker(Cinemachine Impulse) 사용
    [SerializeField] private float holdShakeInterval = 0.25f;        // 유지 중 약한 진동 간격
    [SerializeField] private SO_CameraShakePreset fireShake;         // 발사 순간. 비우면 공용 강한 진동
    [SerializeField] private SO_CameraShakePreset holdShake;         // 유지 중. 비우면 공용 약한 진동

    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int MainColorId = Shader.PropertyToID("_MainColor");
    private static readonly int DarkColorId = Shader.PropertyToID("_DarkColor");
    private static readonly int ModeId = Shader.PropertyToID("_Mode");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static readonly int RotationId = Shader.PropertyToID("_Rotation");
    private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
    private static readonly int CullId = Shader.PropertyToID("_Cull");
    private static readonly int SwirlSpeedId = Shader.PropertyToID("_SwirlSpeed");
    private static readonly int SwirlCoverageId = Shader.PropertyToID("_SwirlCoverage");
    private static readonly int InnerHotId = Shader.PropertyToID("_InnerHot");
    private static readonly int RingInnerId = Shader.PropertyToID("_RingInner");

    private const float ModeCylinderCore = 0f;
    private const float ModeArc = 1f;
    private const float ModeFlare = 2f;
    private const float ModeRing = 3f;
    private const float ModeStreak = 4f;
    private const float ModeCylinderSwirl = 5f;
    private const float ModeSmoke = 6f;
    private const float ModeCylinderGlow = 7f;
    private const float CullOff = 0f;
    private const float CullFront = 1f;
    private const float CullBack = 2f;

    private static Mesh quadMesh;

    private BeamProjectile beam;
    private Transform vfxRoot;
    private LineRenderer[] arcLines;
    private LineRenderer[] impactArcLines;
    private LineRenderer[] beamStreakLines;
    private LineRenderer[] sparkLines;

    // 원통 레이어별 런타임 머티리얼 (렌더 큐로 그리는 순서를 고정)
    private Material smokeMaterial;
    private Material glowMaterial;
    private Material swirlBackMaterial;
    private Material coreMaterial;
    private Material swirlFrontMaterial;
    private Material overlayMaterial;
    private StreakState[] beamStreaks;
    private StreakState[] sparks;
    private Vector3[] arcPointBuffer;

    private MaterialPropertyBlock cylinderBlock;
    private MaterialPropertyBlock flashBlock;
    private MaterialPropertyBlock pulseRingBlock;
    private MaterialPropertyBlock impactWaveBlock;
    private bool[] pulseRingActive;
    private float[] pulseRingDistances;
    private float[] pulseRingSeeds;
    private bool[] impactWaveActive;
    private float[] impactWaveAges;
    private float pulseRingTimer;
    private float impactWaveTimer;
    private float chargeConvergeAccumulator;
    private float holdShakeTimer;
    private MaterialPropertyBlock arcBlock;
    private MaterialPropertyBlock streakBlock;
    private MaterialPropertyBlock muzzleBlock;
    private MaterialPropertyBlock impactBlock;
    private MaterialPropertyBlock ringBlock;
    private MaterialPropertyBlock smokeBlock;

    private bool isPlaying;
    private bool hasActivated;
    private bool hasBurstMuzzle;
    private Color chargeTint = Color.white;
    private float elapsed;
    private float arcTimer;
    private float beamStreakAccumulator;
    private float sparkAccumulator;
    private float seed;
    private Camera cachedCamera;

    /// <summary>
    /// 연출용 렌더러와 프로퍼티 블록을 한 번만 생성한다.
    /// </summary>
    private void Awake()
    {
        beam = GetComponent<BeamProjectile>();

        cylinderBlock = new MaterialPropertyBlock();
        flashBlock = new MaterialPropertyBlock();
        pulseRingBlock = new MaterialPropertyBlock();
        impactWaveBlock = new MaterialPropertyBlock();
        arcBlock = new MaterialPropertyBlock();
        streakBlock = new MaterialPropertyBlock();
        muzzleBlock = new MaterialPropertyBlock();
        impactBlock = new MaterialPropertyBlock();
        ringBlock = new MaterialPropertyBlock();
        smokeBlock = new MaterialPropertyBlock();

        BuildMaterials();
        BuildRenderers();
        HideAll();
    }

    private void OnDestroy()
    {
        DestroyMaterial(smokeMaterial);
        DestroyMaterial(glowMaterial);
        DestroyMaterial(swirlBackMaterial);
        DestroyMaterial(coreMaterial);
        DestroyMaterial(swirlFrontMaterial);
        DestroyMaterial(overlayMaterial);
    }

    private void OnEnable()
    {
        // 풀에서 다시 꺼낼 때마다 초기화 (실제 시작은 OnSpawnActivated)
        ResetRuntimeState();
        HideAll();
    }

    private void OnDisable()
    {
        chargeTint = Color.white;
        ResetRuntimeState();
        HideAll();
    }

    /// <summary>
    /// 실제 스폰이 끝난 시점에 BeamProjectile과 같은 기준으로 연출을 시작한다.
    /// </summary>
    public void OnSpawnActivated()
    {
        if (hasActivated || isActiveAndEnabled == false || toonMaterial == null || beamMesh == null)
        {
            return;
        }

        ResetRuntimeState();
        hasActivated = true;
        isPlaying = true;
        seed = Random.Range(0f, 100f);
        cachedCamera = Camera.main;

        ApplyStaticProperties();
    }

    private void ResetRuntimeState()
    {
        isPlaying = false;
        hasActivated = false;
        hasBurstMuzzle = false;
        elapsed = 0f;
        arcTimer = 0f;
        beamStreakAccumulator = 0f;
        sparkAccumulator = 0f;
        pulseRingTimer = 0f;
        impactWaveTimer = 0f;
        chargeConvergeAccumulator = 0f;
        holdShakeTimer = 0f;
        ClearFlags(pulseRingActive);
        ClearFlags(impactWaveActive);

        ClearStreaks(beamStreaks);
        ClearStreaks(sparks);
    }

    /// <summary>
    /// 빔의 위치와 방향은 이동 이후 값을 쓰기 위해 LateUpdate에서 갱신한다.
    /// </summary>
    private void LateUpdate()
    {
        if (isPlaying == false)
        {
            return;
        }

        float deltaTime = Time.deltaTime;
        elapsed += deltaTime;

        float hitDelay = Mathf.Max(0f, beam.HitDelay);
        float lifeTime = Mathf.Max(hitDelay + 0.01f, beam.LifeTime);
        float radius = Mathf.Max(0.01f, beam.BeamRadius);
        float length = Mathf.Max(0.01f, beam.BeamLength);

        Vector3 origin = transform.position;
        Vector3 forward = transform.forward;
        Vector3 end = origin + forward * length;

        if (elapsed < hitDelay)
        {
            UpdateChargePhase(origin, end, radius, elapsed / Mathf.Max(hitDelay, 0.0001f), deltaTime);
        }
        else
        {
            float fireTime = elapsed - hitDelay;
            float fireDuration = lifeTime - hitDelay;
            UpdateFirePhase(origin, end, forward, radius, length, fireTime, fireDuration, deltaTime);
        }

        UpdateStreaks(origin, forward, radius, length, deltaTime);
    }

    /// <summary>
    /// 발사 전: 가는 예고선이 깜빡이고, 주변 에너지가 총구로 빨려 들며 에너지 구가 커진다.
    /// </summary>
    private void UpdateChargePhase(Vector3 origin, Vector3 end, float radius, float progress, float deltaTime)
    {
        float flicker = 0.7f + GetSteppedNoise(1f) * 0.3f;

        Vector3 forward = (end - origin).normalized;
        float length = Vector3.Distance(origin, end);
        DrawCylinder(coreMaterial, origin, forward, length, radius * chargeLineWidth * flicker, 0.5f + progress * 0.5f);

        SetLinesEnabled(arcLines, false);
        SetLinesEnabled(impactArcLines, false);

        float chargeScale = Mathf.Lerp(0.3f, 0.7f, progress) * flicker;
        DrawBillboard(smokeMaterial, smokeBlock, origin, radius * muzzleSmokeSize * chargeScale, progress, radius * 0.3f);
        float chargeGlow = Mathf.Lerp(1f, chargeGlowMultiplier, progress);
        DrawBillboard(overlayMaterial, muzzleBlock, origin, radius * muzzleGlowSize * chargeScale * chargeGlow, 1f);

        chargeConvergeAccumulator += chargeConvergeRate * deltaTime;
        while (chargeConvergeAccumulator >= 1f)
        {
            chargeConvergeAccumulator -= 1f;
            SpawnConvergeSpark(origin, forward, radius);
        }
    }

    /// <summary>
    /// 발사 중: 오버슈트 후 맥동 유지, 빛줄기와 불꽃 생성, 종료 직전 가늘어지며 사라진다.
    /// </summary>
    private void UpdateFirePhase(Vector3 origin, Vector3 end, Vector3 forward, float radius, float length, float fireTime, float fireDuration, float deltaTime)
    {
        float widthScale = EvaluateWidthScale(fireTime, fireDuration);
        bool isFading = fireTime > fireDuration - GetFadeTime(fireDuration);

        // 원통 레이어: 외곽 글로우 -> 소용돌이 뒷면 -> 코어 -> 소용돌이 앞면 (렌더 큐 순서)
        float coreRadius = radius * widthMultiplier * widthScale;
        DrawCylinder(glowMaterial, origin, forward, length, coreRadius * glowRadiusScale, 1f);
        DrawCylinder(swirlBackMaterial, origin, forward, length, coreRadius * swirlRadiusScale, 1f);
        DrawCylinder(coreMaterial, origin, forward, length, coreRadius, 1f);
        DrawCylinder(swirlFrontMaterial, origin, forward, length, coreRadius * swirlRadiusScale, 1f);

        // 발사 순간 총구에서 빛줄기가 사방으로 터짐
        if (hasBurstMuzzle == false)
        {
            hasBurstMuzzle = true;
            for (int i = 0; i < muzzleBurstCount; i++)
            {
                SpawnSpark(origin, forward, Random.Range(-0.4f, 0.6f));
            }

            PlayCameraShake(true);
            holdShakeTimer = holdShakeInterval;
        }

        // 발사 순간 총구 섬광
        if (fireTime < fireFlashTime && fireFlashTime > 0f)
        {
            float flashProgress = fireTime / fireFlashTime;
            float flashSize = radius * fireFlashSize * Mathf.Lerp(0.6f, 1f, EaseOutCubic(flashProgress));
            DrawBillboard(overlayMaterial, flashBlock, origin, flashSize, 1f - flashProgress);
        }

        // 유지 중 약한 진동
        if (isFading == false && holdShakeInterval > 0f)
        {
            holdShakeTimer -= deltaTime;
            if (holdShakeTimer <= 0f)
            {
                holdShakeTimer = holdShakeInterval;
                PlayCameraShake(false);
            }
        }

        if (isFading == false)
        {
            beamStreakAccumulator += beamStreakRate * deltaTime;
            while (beamStreakAccumulator >= 1f)
            {
                beamStreakAccumulator -= 1f;
                SpawnBeamStreak();
            }

            sparkAccumulator += impactSparkRate * deltaTime;
            while (sparkAccumulator >= 1f)
            {
                sparkAccumulator -= 1f;
                SpawnSpark(end, forward, Random.Range(-0.2f, 1f));
            }
        }

        // 전기 아크는 짧은 간격으로 다시 그려 지직거리는 느낌을 낸다
        arcTimer -= deltaTime;
        if (arcTimer <= 0f)
        {
            arcTimer = arcRefreshInterval;

            if (isFading)
            {
                SetLinesEnabled(arcLines, false);
                SetLinesEnabled(impactArcLines, false);
            }
            else
            {
                RebuildBeamArcs(origin, forward, radius, length, widthScale);
                RebuildImpactArcs(end, forward, radius);
            }
        }

        // 총구 연기, 글로우, 착탄 글로우
        float flareScale = Mathf.Clamp01(widthScale);
        float flicker = 0.9f + GetSteppedNoise(2f) * 0.2f;
        DrawBillboard(smokeMaterial, smokeBlock, origin, radius * muzzleSmokeSize * flareScale, 1f, radius * 0.3f);
        DrawBillboard(overlayMaterial, muzzleBlock, origin, radius * muzzleGlowSize * flareScale * flicker, 1f);
        DrawBillboard(overlayMaterial, impactBlock, end, radius * impactFlareSize * flareScale * flicker, 1f);

        // 빔과 수직으로 세워진 총구 불꽃 링: 튀어나온 뒤 발사 내내 유지
        float ringPop = EaseOutCubic(fireTime / Mathf.Max(muzzleRingPopTime, 0.0001f));
        float ringSize = radius * muzzleRingSize * Mathf.Lerp(0.4f, 1f, ringPop) * flareScale * (0.95f + GetSteppedNoise(4f) * 0.1f);
        ringBlock.SetFloat(RotationId, elapsed * 1.5f);
        DrawQuad(overlayMaterial, ringBlock, origin, Quaternion.LookRotation(forward, transform.up), ringSize, 1f);

        UpdatePulseRings(origin, forward, length, coreRadius, flareScale, isFading, deltaTime);
        UpdateImpactWaves(end, radius, isFading, deltaTime);
    }

    /// <summary>
    /// 총구에서 일정 간격으로 출발해 빔을 따라 날아가며 커지고 옅어지는 충격파 링.
    /// </summary>
    private void UpdatePulseRings(Vector3 origin, Vector3 forward, float length, float coreRadius, float flareScale, bool isFading, float deltaTime)
    {
        if (pulseRingInterval > 0f && isFading == false)
        {
            pulseRingTimer -= deltaTime;
            if (pulseRingTimer <= 0f)
            {
                pulseRingTimer = pulseRingInterval;
                int index = FindInactive(pulseRingActive);
                if (index >= 0)
                {
                    pulseRingActive[index] = true;
                    pulseRingDistances[index] = 0f;
                    pulseRingSeeds[index] = Random.Range(0f, 50f);
                }
            }
        }

        Quaternion rotation = Quaternion.LookRotation(forward, transform.up);
        for (int i = 0; i < pulseRingActive.Length; i++)
        {
            if (pulseRingActive[i] == false)
            {
                continue;
            }

            pulseRingDistances[i] += pulseRingSpeed * deltaTime;
            float progress = pulseRingDistances[i] / length;
            if (progress >= 1f)
            {
                pulseRingActive[i] = false;
                continue;
            }

            float size = coreRadius * Mathf.Lerp(pulseRingStartScale, pulseRingEndScale, progress);
            pulseRingBlock.SetFloat(SeedId, pulseRingSeeds[i]);
            DrawQuad(overlayMaterial, pulseRingBlock, origin + forward * pulseRingDistances[i], rotation, size, (1f - progress) * flareScale);
        }
    }

    /// <summary>
    /// 착탄 지점에서 반복해서 퍼지는 충격파 (카메라를 향함).
    /// </summary>
    private void UpdateImpactWaves(Vector3 end, float radius, bool isFading, float deltaTime)
    {
        if (impactWaveInterval > 0f && isFading == false)
        {
            impactWaveTimer -= deltaTime;
            if (impactWaveTimer <= 0f)
            {
                impactWaveTimer = impactWaveInterval;
                int index = FindInactive(impactWaveActive);
                if (index >= 0)
                {
                    impactWaveActive[index] = true;
                    impactWaveAges[index] = 0f;
                }
            }
        }

        float duration = Mathf.Max(impactWaveDuration, 0.0001f);
        for (int i = 0; i < impactWaveActive.Length; i++)
        {
            if (impactWaveActive[i] == false)
            {
                continue;
            }

            impactWaveAges[i] += deltaTime;
            float progress = impactWaveAges[i] / duration;
            if (progress >= 1f)
            {
                impactWaveActive[i] = false;
                continue;
            }

            impactWaveBlock.SetFloat(RingInnerId, Mathf.Lerp(0.6f, 0.9f, progress));
            DrawBillboard(overlayMaterial, impactWaveBlock, end, radius * impactWaveSize * EaseOutCubic(progress), 1f - progress);
        }
    }

    /// <summary>
    /// 프로젝트 공용 카메라 진동(MovableCameraShaker)을 재생한다. 연속 재생 간격은 MovableCameraShaker가 제한한다.
    /// </summary>
    private void PlayCameraShake(bool isStrong)
    {
        if (useCameraShake == false || MovableCameraShaker.Instance == null)
        {
            return;
        }

        SO_CameraShakePreset preset = isStrong ? fireShake : holdShake;
        if (preset != null)
        {
            MovableCameraShaker.Instance.PlayPreset(preset);
            return;
        }

        MovableCameraShaker.Instance.PlayHitImpulse(isStrong);
    }

    /// <summary>
    /// 발사 이후 경과 시간에 따른 빔 두께 배율.
    /// </summary>
    private float EvaluateWidthScale(float fireTime, float fireDuration)
    {
        float popTime = overshootTime * 0.35f;
        float scale;

        if (fireTime < popTime)
        {
            scale = Mathf.Lerp(0.2f, overshootScale, EaseOutCubic(fireTime / Mathf.Max(popTime, 0.0001f)));
        }
        else if (fireTime < overshootTime)
        {
            float t = (fireTime - popTime) / Mathf.Max(overshootTime - popTime, 0.0001f);
            scale = Mathf.Lerp(overshootScale, 1f, EaseOutCubic(t));
        }
        else
        {
            scale = 1f + (GetSteppedNoise(3f) * 2f - 1f) * pulseAmplitude;
        }

        float fadeTime = GetFadeTime(fireDuration);
        float fadeStart = fireDuration - fadeTime;
        if (fireTime > fadeStart && fadeTime > 0f)
        {
            float t = Mathf.Clamp01((fireTime - fadeStart) / fadeTime);
            scale *= (1f - t) * (1f - t);
        }

        return scale;
    }

    /// <summary>
    /// 빔을 따라 앞으로 날아가는 빛줄기 하나를 생성한다.
    /// </summary>
    private void SpawnBeamStreak()
    {
        int index = FindFreeStreak(beamStreaks);
        if (index < 0)
        {
            return;
        }

        StreakState streak = new StreakState();
        streak.IsActive = true;
        streak.IsAlongBeam = true;
        streak.Distance = 0f;
        streak.Speed = Random.Range(beamStreakSpeedMin, beamStreakSpeedMax);
        streak.Angle = Random.Range(0f, Mathf.PI * 2f);
        streak.RadiusRatio = Random.Range(beamStreakRadiusMin, beamStreakRadiusMax);
        streak.Length = Random.Range(beamStreakLengthMin, beamStreakLengthMax);
        beamStreaks[index] = streak;
    }

    /// <summary>
    /// 지정 위치에서 바깥으로 튀며 감속하는 짧은 불꽃 줄기를 생성한다.
    /// </summary>
    private void SpawnSpark(Vector3 position, Vector3 forward, float forwardBias)
    {
        int index = FindFreeStreak(sparks);
        if (index < 0)
        {
            return;
        }

        float angle = Random.Range(0f, Mathf.PI * 2f);
        Vector3 side = transform.right * Mathf.Cos(angle) + transform.up * Mathf.Sin(angle);
        Vector3 direction = (side + forward * forwardBias).normalized;

        StreakState spark = new StreakState();
        spark.IsActive = true;
        spark.IsAlongBeam = false;
        spark.Position = position;
        spark.Velocity = direction * Random.Range(sparkSpeedMin, sparkSpeedMax);
        spark.LifeTime = Random.Range(sparkLifeMin, sparkLifeMax);
        spark.Age = 0f;
        sparks[index] = spark;
    }

    /// <summary>
    /// 차지 중 총구 주변에서 생겨 총구로 빨려 들어가는 에너지 입자를 생성한다.
    /// </summary>
    private void SpawnConvergeSpark(Vector3 origin, Vector3 forward, float radius)
    {
        int index = FindFreeStreak(sparks);
        if (index < 0)
        {
            return;
        }

        float angle = Random.Range(0f, Mathf.PI * 2f);
        Vector3 side = transform.right * Mathf.Cos(angle) + transform.up * Mathf.Sin(angle);
        Vector3 direction = (side + forward * Random.Range(-0.6f, 0.4f)).normalized;
        float distance = radius * Random.Range(2.5f, 4.5f);
        float speed = Random.Range(18f, 30f);

        StreakState spark = new StreakState();
        spark.IsActive = true;
        spark.IsAlongBeam = false;
        spark.HasNoDrag = true;
        spark.Position = origin + direction * distance;
        spark.Velocity = -direction * speed;
        spark.LifeTime = distance / speed * 0.95f;
        spark.Age = 0f;
        sparks[index] = spark;
    }

    /// <summary>
    /// 활성화된 빛줄기와 불꽃을 이동시키고 LineRenderer에 반영한다.
    /// </summary>
    private void UpdateStreaks(Vector3 origin, Vector3 forward, float radius, float length, float deltaTime)
    {
        Vector3 right = transform.right;
        Vector3 up = transform.up;
        float visualRadius = radius * widthMultiplier;

        for (int i = 0; i < beamStreaks.Length; i++)
        {
            LineRenderer line = beamStreakLines[i];
            if (beamStreaks[i].IsActive == false)
            {
                line.enabled = false;
                continue;
            }

            StreakState streak = beamStreaks[i];
            streak.Distance += streak.Speed * deltaTime;
            if (streak.Distance - streak.Length >= length)
            {
                streak.IsActive = false;
                beamStreaks[i] = streak;
                line.enabled = false;
                continue;
            }

            Vector3 offset = (right * Mathf.Cos(streak.Angle) + up * Mathf.Sin(streak.Angle)) * (visualRadius * streak.RadiusRatio);
            float head = Mathf.Min(streak.Distance, length);
            float tail = Mathf.Clamp(streak.Distance - streak.Length, 0f, length);

            line.enabled = head - tail > 0.01f;
            line.SetPosition(0, origin + forward * tail + offset);
            line.SetPosition(1, origin + forward * head + offset);
            line.widthMultiplier = radius * streakWidth;
            beamStreaks[i] = streak;
        }

        for (int i = 0; i < sparks.Length; i++)
        {
            LineRenderer line = sparkLines[i];
            if (sparks[i].IsActive == false)
            {
                line.enabled = false;
                continue;
            }

            StreakState spark = sparks[i];
            spark.Age += deltaTime;
            if (spark.Age >= spark.LifeTime)
            {
                spark.IsActive = false;
                sparks[i] = spark;
                line.enabled = false;
                continue;
            }

            spark.Position += spark.Velocity * deltaTime;
            if (spark.HasNoDrag == false)
            {
                spark.Velocity *= Mathf.Max(0f, 1f - sparkDrag * deltaTime);
            }

            // 속도에 비례해 늘어나는 꼬리
            Vector3 tailPosition = spark.Position - spark.Velocity * 0.04f;
            float life = 1f - spark.Age / spark.LifeTime;

            line.enabled = true;
            line.SetPosition(0, tailPosition);
            line.SetPosition(1, spark.Position);
            line.widthMultiplier = radius * streakWidth * 0.8f * life;
            sparks[i] = spark;
        }
    }

    /// <summary>
    /// 빔 주변을 감싸는 지그재그 전기 아크를 새로 배치한다.
    /// </summary>
    private void RebuildBeamArcs(Vector3 origin, Vector3 forward, float radius, float length, float widthScale)
    {
        Vector3 right = transform.right;
        Vector3 up = transform.up;
        float visualRadius = radius * widthMultiplier * Mathf.Max(widthScale, 0.5f);

        for (int i = 0; i < arcLines.Length; i++)
        {
            LineRenderer line = arcLines[i];
            if (Random.value > arcVisibleChance)
            {
                line.enabled = false;
                continue;
            }

            float arcLength = Mathf.Min(Random.Range(arcLengthMin, arcLengthMax), length);
            float startZ = Random.Range(0f, Mathf.Max(0f, length - arcLength));
            float baseAngle = Random.Range(0f, Mathf.PI * 2f);
            float arcRadius = visualRadius * Random.Range(arcRadiusMin, arcRadiusMax);
            int pointCount = arcPointBuffer.Length;

            for (int p = 0; p < pointCount; p++)
            {
                float t = p / (float)(pointCount - 1);

                // 양 끝은 빔 표면 근처, 가운데는 바깥으로 튀게 함
                float bulge = Mathf.Sin(t * Mathf.PI);
                float angle = baseAngle + (Random.value - 0.5f) * 0.8f;
                float r = Mathf.Lerp(visualRadius * 0.7f, arcRadius, bulge);
                r += (Random.value - 0.5f) * 2f * arcJitter * visualRadius * bulge;

                Vector3 offset = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * r;
                arcPointBuffer[p] = origin + forward * (startZ + arcLength * t) + offset;
            }

            line.enabled = true;
            line.positionCount = pointCount;
            line.SetPositions(arcPointBuffer);
            line.widthMultiplier = radius * arcWidth * Random.Range(0.7f, 1.2f);
        }
    }

    /// <summary>
    /// 빔 끝(착탄 지점)에서 사방으로 튀는 짧은 전기 줄기를 배치한다.
    /// </summary>
    private void RebuildImpactArcs(Vector3 end, Vector3 forward, float radius)
    {
        Vector3 right = transform.right;
        Vector3 up = transform.up;

        for (int i = 0; i < impactArcLines.Length; i++)
        {
            LineRenderer line = impactArcLines[i];
            if (Random.value > arcVisibleChance)
            {
                line.enabled = false;
                continue;
            }

            float angle = Random.Range(0f, Mathf.PI * 2f);
            Vector3 side = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
            Vector3 direction = (side + forward * Random.Range(-0.3f, 0.8f)).normalized;
            float arcLength = radius * impactArcLength * Random.Range(0.6f, 1.2f);
            int pointCount = arcPointBuffer.Length;

            for (int p = 0; p < pointCount; p++)
            {
                float t = p / (float)(pointCount - 1);
                Vector3 jitter = Random.insideUnitSphere * radius * arcJitter * 0.5f * t;
                arcPointBuffer[p] = end + direction * (arcLength * t) + jitter;
            }

            line.enabled = true;
            line.positionCount = pointCount;
            line.SetPositions(arcPointBuffer);
            line.widthMultiplier = radius * arcWidth * 0.8f;
        }
    }

    /// <summary>
    /// 카메라를 향하는 쿼드를 그린다. (글로우, 연기)
    /// </summary>
    private void DrawBillboard(Material material, MaterialPropertyBlock block, Vector3 position, float size, float alpha)
    {
        DrawBillboard(material, block, position, size, alpha, 0f);
    }

    /// <summary>
    /// 카메라를 향하는 쿼드를 그린다. depthOffset만큼 카메라 반대쪽으로 밀어 같은 위치의 다른 쿼드보다 뒤에 정렬되게 한다.
    /// </summary>
    private void DrawBillboard(Material material, MaterialPropertyBlock block, Vector3 position, float size, float alpha, float depthOffset)
    {
        if (cachedCamera == null)
        {
            cachedCamera = Camera.main;
            if (cachedCamera == null)
            {
                return;
            }
        }

        Transform cameraTransform = cachedCamera.transform;
        Quaternion rotation = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);
        DrawQuad(material, block, position + cameraTransform.forward * depthOffset, rotation, size, alpha);
    }

    /// <summary>
    /// 게임오브젝트 없이 쿼드를 한 프레임 동안 렌더링한다. (빔의 스케일 변경 영향을 받지 않음)
    /// </summary>
    private void DrawQuad(Material material, MaterialPropertyBlock block, Vector3 position, Quaternion rotation, float size, float alpha)
    {
        if (size <= 0.001f || alpha <= 0.001f)
        {
            return;
        }

        block.SetFloat(AlphaId, alpha);
        Matrix4x4 matrix = Matrix4x4.TRS(position, rotation, Vector3.one * size);

        RenderMeshNow(material, block, GetQuadMesh(), matrix);
    }

    /// <summary>
    /// 빔용 원통 메시를 시작점(뾰족한 끝)이 origin에 오도록 배치해 그린다. 길이와 반지름은 월드 단위.
    /// </summary>
    private void DrawCylinder(Material material, Vector3 origin, Vector3 forward, float length, float radius, float alpha)
    {
        if (radius <= 0.001f || length <= 0.001f || alpha <= 0.001f)
        {
            return;
        }

        Bounds bounds = beamMesh.bounds;
        float meshLength = Mathf.Max(bounds.size.z, 0.0001f);
        float meshRadius = Mathf.Max(Mathf.Max(bounds.extents.x, bounds.extents.y), 0.0001f);

        Quaternion rotation = Quaternion.LookRotation(forward, transform.up);
        float startLocalZ = bounds.min.z;
        if (beamMeshNoseAtMinZ == false)
        {
            // 메시를 뒤집어 +Z 쪽 끝을 시작점으로 사용
            rotation *= Quaternion.Euler(0f, 180f, 0f);
            startLocalZ = bounds.max.z;
        }

        Vector3 scale = new Vector3(radius / meshRadius, radius / meshRadius, length / meshLength);
        Vector3 position = origin - rotation * new Vector3(0f, 0f, startLocalZ * scale.z);

        cylinderBlock.SetFloat(AlphaId, alpha);
        cylinderBlock.SetFloat(SeedId, seed);
        RenderMeshNow(material, cylinderBlock, beamMesh, Matrix4x4.TRS(position, rotation, scale));
    }

    private void RenderMeshNow(Material material, MaterialPropertyBlock block, Mesh mesh, Matrix4x4 matrix)
    {
        RenderParams renderParams = new RenderParams(material);
        renderParams.matProps = block;
        renderParams.shadowCastingMode = ShadowCastingMode.Off;
        renderParams.receiveShadows = false;
        renderParams.layer = gameObject.layer;

        Graphics.RenderMesh(renderParams, mesh, 0, matrix);
    }

    /// <summary>
    /// 같은 계단 구간 동안 일정한 0~1 난수를 돌려준다.
    /// </summary>
    private float GetSteppedNoise(float channel)
    {
        float step = Mathf.Floor(elapsed * steppedFps);
        float value = Mathf.Sin((step + seed) * 12.9898f + channel * 78.233f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }

    /// <summary>
    /// 발사 시간이 짧아도 연출이 보이도록 소멸 시간을 발사 시간의 절반 이하로 제한한다.
    /// </summary>
    private float GetFadeTime(float fireDuration)
    {
        return Mathf.Min(fadeOutTime, fireDuration * 0.5f);
    }

    private static float EaseOutCubic(float t)
    {
        float inv = 1f - Mathf.Clamp01(t);
        return 1f - inv * inv * inv;
    }

    /// <summary>발사 시점의 충전율을 저장해 광선, 전기 아크, 착탄광에 같은 색 단계를 적용합니다.</summary>
    public void SetChargeProgress(float progress)
    {
        if (progress <= 0.5f)
        {
            chargeTint = new Color(0.14f, 2.5f, 1.25f);
        }
        else
        {
            chargeTint = progress < 1f ? Color.white : new Color(1.55f, 1.6f, 1.4f);
        }

        if (hasActivated)
        {
            ApplyStaticProperties();
        }
    }

    /// <summary>
    /// 색상과 모드처럼 한 번의 발사 동안 바뀌지 않는 값을 설정한다.
    /// </summary>
    private void ApplyStaticProperties()
    {
        Color rim = rimColor * chargeTint;
        Color inner = innerColor * chargeTint;
        Color glow = glowColor * chargeTint;
        Color arc = arcColor * chargeTint;
        ApplyMaterialColors(smokeMaterial);
        ApplyMaterialColors(glowMaterial);
        ApplyMaterialColors(swirlBackMaterial);
        ApplyMaterialColors(coreMaterial);
        ApplyMaterialColors(swirlFrontMaterial);
        ApplyMaterialColors(overlayMaterial);

        SetBandColors(arcBlock, arcCoreColor * chargeTint, arc, arc);
        arcBlock.SetFloat(ModeId, ModeArc);
        arcBlock.SetFloat(AlphaId, 1f);

        SetBandColors(streakBlock, rim, inner, glow);
        streakBlock.SetFloat(ModeId, ModeStreak);
        streakBlock.SetFloat(AlphaId, 1f);

        SetBandColors(muzzleBlock, rim, inner, glow);
        muzzleBlock.SetFloat(ModeId, ModeFlare);

        SetBandColors(impactBlock, rim, inner, glow);
        impactBlock.SetFloat(ModeId, ModeFlare);

        SetBandColors(ringBlock, rim, inner, glow);
        ringBlock.SetFloat(ModeId, ModeRing);
        ringBlock.SetFloat(SeedId, seed);

        SetBandColors(flashBlock, rim, inner, glow);
        flashBlock.SetFloat(ModeId, ModeFlare);

        SetBandColors(pulseRingBlock, rim, inner, glow);
        pulseRingBlock.SetFloat(ModeId, ModeRing);
        pulseRingBlock.SetFloat(RingInnerId, 0.8f);

        SetBandColors(impactWaveBlock, rim, inner, glow);
        impactWaveBlock.SetFloat(ModeId, ModeRing);
        impactWaveBlock.SetFloat(SeedId, seed + 7f);

        swirlBackMaterial.SetFloat(SwirlSpeedId, swirlSpeed);
        swirlBackMaterial.SetFloat(SwirlCoverageId, swirlCoverage);
        swirlFrontMaterial.SetFloat(SwirlSpeedId, swirlSpeed);
        swirlFrontMaterial.SetFloat(SwirlCoverageId, swirlCoverage);
        coreMaterial.SetFloat(InnerHotId, innerHot);

        smokeBlock.SetColor(ShadowColorId, shadowColor * chargeTint);
        smokeBlock.SetFloat(ModeId, ModeSmoke);
        smokeBlock.SetFloat(SeedId, seed);

        ApplyBlock(arcLines, arcBlock);
        ApplyBlock(impactArcLines, arcBlock);
        ApplyBlock(beamStreakLines, streakBlock);
        ApplyBlock(sparkLines, streakBlock);
    }

    private void ApplyMaterialColors(Material material)
    {
        material.SetColor(CoreColorId, rimColor * chargeTint);
        material.SetColor(MainColorId, innerColor * chargeTint);
        material.SetColor(DarkColorId, glowColor * chargeTint);
        material.SetColor(ShadowColorId, shadowColor * chargeTint);
    }

    /// <summary>
    /// 원통 레이어와 쿼드용 런타임 머티리얼을 만든다. 렌더 큐 오프셋으로 그리는 순서를 고정한다.
    /// </summary>
    private void BuildMaterials()
    {
        if (toonMaterial == null)
        {
            return;
        }

        int baseQueue = toonMaterial.renderQueue;
        smokeMaterial = CreateLayerMaterial("Smoke", ModeSmoke, CullOff, baseQueue - 3);
        glowMaterial = CreateLayerMaterial("CylinderGlow", ModeCylinderGlow, CullBack, baseQueue - 2);
        swirlBackMaterial = CreateLayerMaterial("SwirlBack", ModeCylinderSwirl, CullFront, baseQueue - 1);
        coreMaterial = CreateLayerMaterial("CylinderCore", ModeCylinderCore, CullBack, baseQueue);
        swirlFrontMaterial = CreateLayerMaterial("SwirlFront", ModeCylinderSwirl, CullBack, baseQueue + 1);
        overlayMaterial = CreateLayerMaterial("Overlay", ModeFlare, CullOff, baseQueue + 2);
    }

    private Material CreateLayerMaterial(string suffix, float mode, float cull, int renderQueue)
    {
        Material material = new Material(toonMaterial);
        material.name = toonMaterial.name + "_" + suffix;
        material.SetFloat(ModeId, mode);
        material.SetFloat(CullId, cull);
        material.renderQueue = renderQueue;
        return material;
    }

    private static void DestroyMaterial(Material material)
    {
        if (material != null)
        {
            Destroy(material);
        }
    }

    private static void ApplyBlock(LineRenderer[] lines, MaterialPropertyBlock block)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i].SetPropertyBlock(block);
        }
    }

    private static void SetBandColors(MaterialPropertyBlock block, Color core, Color main, Color glow)
    {
        block.SetColor(CoreColorId, core);
        block.SetColor(MainColorId, main);
        block.SetColor(DarkColorId, glow);
    }

    /// <summary>
    /// 빔 몸체, 아크, 빛줄기용 LineRenderer를 자식으로 생성한다. 모두 월드 좌표를 사용하므로 빔 스케일과 무관하다.
    /// </summary>
    private void BuildRenderers()
    {
        int ringCount = Mathf.Max(0, pulseRingCount);
        pulseRingActive = new bool[ringCount];
        pulseRingDistances = new float[ringCount];
        pulseRingSeeds = new float[ringCount];

        int waveCount = Mathf.Max(0, impactWaveCount);
        impactWaveActive = new bool[waveCount];
        impactWaveAges = new float[waveCount];

        GameObject rootObject = new GameObject("CartoonVFX");
        vfxRoot = rootObject.transform;
        vfxRoot.SetParent(transform, false);

        int safeSegments = Mathf.Max(2, arcSegments);
        arcPointBuffer = new Vector3[safeSegments];

        AnimationCurve arcCurve = new AnimationCurve(
            new Keyframe(0f, 0.3f),
            new Keyframe(0.5f, 1f),
            new Keyframe(1f, 0.3f)
        );

        arcLines = new LineRenderer[Mathf.Max(0, arcCount)];
        for (int i = 0; i < arcLines.Length; i++)
        {
            arcLines[i] = CreateLine("Arc_" + i, safeSegments, 1);
            arcLines[i].widthCurve = arcCurve;
        }

        AnimationCurve impactCurve = new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(1f, 0.15f)
        );

        impactArcLines = new LineRenderer[Mathf.Max(0, impactArcCount)];
        for (int i = 0; i < impactArcLines.Length; i++)
        {
            impactArcLines[i] = CreateLine("ImpactArc_" + i, safeSegments, 1);
            impactArcLines[i].widthCurve = impactCurve;
        }

        // 꼬리는 가늘고 머리는 두꺼운 빛줄기
        AnimationCurve streakCurve = new AnimationCurve(
            new Keyframe(0f, 0.15f),
            new Keyframe(1f, 1f)
        );

        beamStreaks = new StreakState[Mathf.Max(0, beamStreakCount)];
        beamStreakLines = new LineRenderer[beamStreaks.Length];
        for (int i = 0; i < beamStreakLines.Length; i++)
        {
            beamStreakLines[i] = CreateLine("Streak_" + i, 2, 2);
            beamStreakLines[i].widthCurve = streakCurve;
        }

        sparks = new StreakState[Mathf.Max(0, sparkCount)];
        sparkLines = new LineRenderer[sparks.Length];
        for (int i = 0; i < sparkLines.Length; i++)
        {
            sparkLines[i] = CreateLine("Spark_" + i, 2, 2);
            sparkLines[i].widthCurve = streakCurve;
        }
    }

    private LineRenderer CreateLine(string objectName, int positionCount, int sortingOrder)
    {
        GameObject lineObject = new GameObject(objectName);
        lineObject.layer = gameObject.layer;
        lineObject.transform.SetParent(vfxRoot, false);

        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = positionCount;
        line.sharedMaterial = toonMaterial;
        line.textureMode = LineTextureMode.Stretch;
        line.alignment = LineAlignment.View;
        line.numCapVertices = 0;
        line.numCornerVertices = 2;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.lightProbeUsage = LightProbeUsage.Off;
        line.reflectionProbeUsage = ReflectionProbeUsage.Off;
        line.sortingOrder = sortingOrder;
        line.enabled = false;
        return line;
    }

    private void HideAll()
    {
        SetLinesEnabled(arcLines, false);
        SetLinesEnabled(impactArcLines, false);
        SetLinesEnabled(beamStreakLines, false);
        SetLinesEnabled(sparkLines, false);
    }

    private static void SetLinesEnabled(LineRenderer[] lines, bool enabled)
    {
        if (lines == null)
        {
            return;
        }

        for (int i = 0; i < lines.Length; i++)
        {
            lines[i].enabled = enabled;
        }
    }

    private static void ClearFlags(bool[] flags)
    {
        if (flags == null)
        {
            return;
        }

        for (int i = 0; i < flags.Length; i++)
        {
            flags[i] = false;
        }
    }

    private static int FindInactive(bool[] flags)
    {
        for (int i = 0; i < flags.Length; i++)
        {
            if (flags[i] == false)
            {
                return i;
            }
        }

        return -1;
    }

    private static void ClearStreaks(StreakState[] states)
    {
        if (states == null)
        {
            return;
        }

        for (int i = 0; i < states.Length; i++)
        {
            states[i].IsActive = false;
        }
    }

    private static int FindFreeStreak(StreakState[] states)
    {
        for (int i = 0; i < states.Length; i++)
        {
            if (states[i].IsActive == false)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// 플레어/링용 공용 쿼드 메시 (UV 0~1).
    /// </summary>
    private static Mesh GetQuadMesh()
    {
        if (quadMesh != null)
        {
            return quadMesh;
        }

        quadMesh = new Mesh();
        quadMesh.name = "HyperBeamVFXQuad";
        quadMesh.vertices = new Vector3[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f)
        };
        quadMesh.uv = new Vector2[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };
        quadMesh.colors = new Color[]
        {
            Color.white,
            Color.white,
            Color.white,
            Color.white
        };
        quadMesh.triangles = new int[] { 0, 2, 1, 2, 3, 1 };
        quadMesh.RecalculateBounds();
        return quadMesh;
    }
}
