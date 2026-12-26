using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 탄환 스킬 공용 머즐 플래시. 생성되는 순간 총구 앞으로 불꽃 꽃잎, 정면 별 섬광, 글로우, 불티가 크게 튀어나왔다가
/// 아주 짧게 사라지고, 순간 점광원으로 주변을 밝혀 가시성을 높인다. 재생이 끝나면 스스로 제거된다.
/// Module_SpawnWeaponVFX로 총구 위치/회전에 생성된다 (+Z = 총구 앞).
/// </summary>
public class MuzzleFlashVFX : MonoBehaviour
{
    [Header("Material / Mesh")]
    [SerializeField] private Material effectMaterial;
    [Tooltip("불꽃 꽃잎 메시 (Assets/3.Models/Effects/MuzzleFlash.fbx). 비어 있으면 코드로 만든 메시를 사용")]
    [SerializeField] private Mesh petalMesh;
    [Tooltip("별 섬광 메시 (Assets/3.Models/Effects/MuzzleFlash.fbx). 비어 있으면 코드로 만든 메시를 사용")]
    [SerializeField] private Mesh starMesh;
    [Tooltip("터지는 가시 메시 (MuzzleFlash_Burst). 비어 있으면 터짐을 그리지 않는다")]
    [SerializeField] private Mesh burstMesh;

    [Header("Colors")]
    // Linear 색공간에서 감마 -> 선형 변환되므로 1.6~1.8 정도가 실제 HDR 약 3에 해당한다
    [SerializeField, ColorUsage(true, true)] private Color coreColor = new Color(1.6f, 1.55f, 1.45f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color tintColor = new Color(1.7f, 0.9f, 0.35f, 1f);

    [Header("Shape")]
    [SerializeField] private bool showPetals = true;
    [SerializeField] private float flameLength = 1.7f;
    [SerializeField] private float flameWidth = 1.4f;              // 꽃잎 폭 배율
    [SerializeField] private float starSize = 1.3f;
    [SerializeField] private float glowSize = 2.6f;
    [SerializeField] private float forwardOffset = 0.05f;
    [SerializeField] private bool keepHorizontal = true;           // 탑다운 시점에서 섬광이 땅에 박히지 않도록 수평 유지
    [SerializeField] private bool randomRoll = true;               // 끄면 fixedRoll 고정 (부채꼴처럼 수평을 지켜야 하는 메시)
    [SerializeField] private float fixedRoll = 0f;
    [SerializeField] private float petalSpinSpeed = 0f;            // 초당 회전 각도 (나선형 섬광)

    [Header("Burst")]
    [SerializeField] private float burstSize = 1.6f;
    [SerializeField] private float burstStartScale = 0.3f;         // 터지기 시작할 때 크기 비율
    [SerializeField] private float burstExpandRatio = 0.45f;       // duration 중 최대 크기까지 커지는 구간 비율

    [Header("Shock Ring")]
    [SerializeField] private float ringSize = 0f;                  // 0이면 그리지 않음
    [SerializeField] private float ringStartScale = 0.2f;

    [Header("Timing")]
    [SerializeField] private float duration = 0.09f;
    [SerializeField] private float popScale = 1.2f;                // 처음 순간 크게 튀어나오는 배율

    [Header("Sparks")]
    [SerializeField] private int sparkCount = 6;
    [SerializeField] private float sparkSpeedMin = 14f;
    [SerializeField] private float sparkSpeedMax = 24f;
    [SerializeField] private float sparkSpread = 0.35f;            // 전방 기준 퍼짐
    [SerializeField] private float sparkLength = 0.6f;
    [SerializeField] private float sparkWidth = 0.07f;
    [SerializeField] private float sparkLifeTime = 0.12f;

    [Header("Light")]
    [SerializeField] private Light flashLight;
    [SerializeField] private float lightIntensity = 6f;
    [SerializeField] private float lightRange = 5f;

    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
    private static readonly int ModeId = Shader.PropertyToID("_Mode");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");

    private const float ModePetal = 0f;
    private const float ModeStar = 1f;
    private const float ModeGlow = 2f;
    private const float ModeSpark = 3f;
    private const float ModeRing = 4f;
    private const int MaxSparks = 12;

    private static MaterialPropertyBlock block;

    private readonly Vector3[] sparkPositions = new Vector3[MaxSparks];
    private readonly Vector3[] sparkVelocities = new Vector3[MaxSparks];
    private Camera cachedCamera;
    private Vector3 direction;
    private float roll;
    private float seed;
    private float lengthJitter;
    private float elapsed;

    private void OnEnable()
    {
        if (block == null)
        {
            block = new MaterialPropertyBlock();
        }

        cachedCamera = Camera.main;
        elapsed = 0f;
        seed = Random.Range(0f, 100f);
        roll = randomRoll ? Random.Range(0f, 360f) : fixedRoll;
        lengthJitter = Random.Range(0.85f, 1.15f);
        direction = GetFlashDirection();

        int count = Mathf.Clamp(sparkCount, 0, MaxSparks);
        for (int i = 0; i < count; i++)
        {
            Vector3 spread = Random.insideUnitSphere * sparkSpread;
            Vector3 sparkDirection = (direction + spread).normalized;
            sparkPositions[i] = transform.position + direction * forwardOffset;
            sparkVelocities[i] = sparkDirection * Random.Range(sparkSpeedMin, sparkSpeedMax);
        }

        if (flashLight != null)
        {
            // HDR 색상을 0~1 범위로 정규화해 조명 색으로 사용
            float maxComponent = tintColor.maxColorComponent;
            flashLight.color = maxComponent > 0f ? new Color(tintColor.r / maxComponent, tintColor.g / maxComponent, tintColor.b / maxComponent, 1f) : Color.white;
            flashLight.range = lightRange;
            flashLight.intensity = lightIntensity;
            flashLight.enabled = true;
        }
    }

    private void LateUpdate()
    {
        // 프레임이 길게 걸려도 첫 프레임은 반드시 그리도록, 경과 시간은 그린 뒤에 더한다
        float deltaTime = Time.deltaTime;
        float lifeEnd = Mathf.Max(duration, sparkLifeTime);
        if (elapsed >= lifeEnd)
        {
            Destroy(gameObject);
            return;
        }

        if (effectMaterial == null)
        {
            return;
        }

        if (cachedCamera == null)
        {
            cachedCamera = Camera.main;
            if (cachedCamera == null)
            {
                return;
            }
        }

        Vector3 origin = transform.position + direction * forwardOffset;
        float progress = Mathf.Clamp01(elapsed / Mathf.Max(duration, 0.0001f));
        float alpha = 1f - progress * progress;

        if (flashLight != null)
        {
            flashLight.intensity = lightIntensity * alpha;
        }

        if (progress < 1f)
        {
            // 처음 1/3 구간에 크게 튀어나왔다가 원래 크기로
            float pop = progress < 0.33f ? Mathf.Lerp(0.6f, popScale, progress / 0.33f) : Mathf.Lerp(popScale, 0.9f, (progress - 0.33f) / 0.67f);
            float currentRoll = roll + petalSpinSpeed * elapsed;
            Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Euler(0f, 0f, currentRoll);

            if (showPetals)
            {
                Vector3 petalScale = new Vector3(flameWidth * pop, flameWidth * pop, flameLength * lengthJitter * pop);
                Mesh petals = petalMesh != null ? petalMesh : MuzzleFlashMeshes.Petals;
                Draw(petals, Matrix4x4.TRS(origin, rotation, petalScale), ModePetal, alpha);
            }

            if (burstMesh != null)
            {
                DrawBurst(origin, rotation, progress, alpha);
            }

            // 별 섬광과 글로우는 카메라를 향하게 해서 탑다운 시점에서도 잘 보이게 한다
            Transform cameraTransform = cachedCamera.transform;
            Quaternion billboard = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);
            Quaternion starRotation = billboard * Quaternion.Euler(0f, 0f, roll);
            Mesh star = starMesh != null ? starMesh : MuzzleFlashMeshes.Star;
            Draw(star, Matrix4x4.TRS(origin, starRotation, Vector3.one * starSize * pop), ModeStar, alpha);
            Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(origin + direction * 0.2f, billboard, Vector3.one * glowSize * pop), ModeGlow, alpha);

            if (ringSize > 0f)
            {
                // 충격파 고리는 처음부터 빠르게 퍼지고, 퍼질수록 옅어진다
                float ringEase = 1f - (1f - progress) * (1f - progress);
                float ringScale = ringSize * Mathf.Lerp(ringStartScale, 1f, ringEase);
                Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(origin, billboard, Vector3.one * ringScale), ModeRing, 1f - progress);
            }
        }

        UpdateSparks(deltaTime);
        elapsed += deltaTime;
    }

    /// <summary>
    /// 총구에서 사방으로 터져 나가는 가시. 앞부분 구간에 작은 크기에서 최대 크기로 빠르게 커진다.
    /// </summary>
    private void DrawBurst(Vector3 origin, Quaternion rotation, float progress, float alpha)
    {
        float expand = Mathf.Clamp01(progress / Mathf.Max(burstExpandRatio, 0.0001f));
        float ease = 1f - (1f - expand) * (1f - expand) * (1f - expand);
        float scale = burstSize * Mathf.Lerp(burstStartScale, 1f, ease);
        Vector3 burstScale = new Vector3(scale, scale, scale * lengthJitter);
        Draw(burstMesh, Matrix4x4.TRS(origin, rotation, burstScale), ModePetal, alpha);
    }

    /// <summary>
    /// 총구 앞으로 튀어나가는 짧은 불티. 이동 방향을 따라 늘어난 쿼드를 카메라 쪽으로 세워 그린다.
    /// </summary>
    private void UpdateSparks(float deltaTime)
    {
        float sparkProgress = Mathf.Clamp01(elapsed / Mathf.Max(sparkLifeTime, 0.0001f));
        if (sparkProgress >= 1f)
        {
            return;
        }

        float sparkAlpha = 1f - sparkProgress;
        Vector3 cameraForward = cachedCamera.transform.forward;
        int count = Mathf.Clamp(sparkCount, 0, MaxSparks);

        for (int i = 0; i < count; i++)
        {
            sparkPositions[i] += sparkVelocities[i] * deltaTime;
            Vector3 velocity = sparkVelocities[i];
            float speed = velocity.magnitude;
            if (speed < 0.001f)
            {
                continue;
            }

            Vector3 up = velocity / speed;
            Vector3 facing = Vector3.ProjectOnPlane(-cameraForward, up);
            if (facing.sqrMagnitude < 0.0001f)
            {
                continue;
            }

            Quaternion rotation = Quaternion.LookRotation(-facing.normalized, up);
            Vector3 center = sparkPositions[i] - up * sparkLength * 0.5f;
            Vector3 scale = new Vector3(sparkWidth, sparkLength, 1f);
            Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(center, rotation, scale), ModeSpark, sparkAlpha);
        }
    }

    private Vector3 GetFlashDirection()
    {
        Vector3 forward = transform.forward;
        if (keepHorizontal)
        {
            Vector3 flat = new Vector3(forward.x, 0f, forward.z);
            if (flat.sqrMagnitude > 0.0001f)
            {
                return flat.normalized;
            }
        }

        return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
    }

    private void Draw(Mesh mesh, Matrix4x4 matrix, float mode, float alpha)
    {
        if (alpha <= 0.001f)
        {
            return;
        }

        block.SetColor(CoreColorId, coreColor);
        block.SetColor(TintColorId, tintColor);
        block.SetFloat(ModeId, mode);
        block.SetFloat(AlphaId, alpha);
        block.SetFloat(SeedId, seed);

        RenderParams renderParams = new RenderParams(effectMaterial);
        renderParams.matProps = block;
        renderParams.shadowCastingMode = ShadowCastingMode.Off;
        renderParams.receiveShadows = false;
        renderParams.layer = gameObject.layer;
        Graphics.RenderMesh(renderParams, mesh, 0, matrix);
    }
}
