using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 마탄 : 극악무도(버스터샷) 폭발 연출. 바닥에서 소용돌이 반구(바깥/안쪽이 반대로 회전)가 튀어나와
/// 유지되다 줄어들며 사라지고, 바닥 충격파 링, 섬광, 사방으로 튀는 빛줄기를 더한다.
/// 시간과 반경은 BusterShotExplosion에서 읽어 판정과 맞춘다.
/// </summary>
[RequireComponent(typeof(BusterShotExplosion))]
public class BusterShotExplosionVFX : MonoBehaviour
{
    private struct DebrisState
    {
        public bool IsActive;
        public Vector3 Position;
        public Vector3 Velocity;
        public float Age;
        public float LifeTime;
    }

    [Header("Material")]
    [SerializeField] private Material effectMaterial;

    [Header("Colors")]
    [SerializeField, ColorUsage(true, true)] private Color coreColor = new Color(1.6f, 1.9f, 2.0f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color mainColor = new Color(0.25f, 0.9f, 1.6f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color deepColor = new Color(0.05f, 0.25f, 0.9f, 1f);

    [Header("Dome")]
    [SerializeField] private float popOvershoot = 1.12f;          // 확장 직후 살짝 커졌다 돌아옴
    [SerializeField] private float innerDomeScale = 0.72f;
    [SerializeField] private float outerSwirlSpeed = 2.6f;
    [SerializeField] private float innerSwirlSpeed = -3.8f;
    [SerializeField] private float wobbleAmount = 0.03f;

    [Header("Flash / Glow")]
    [SerializeField] private float flashSize = 2.6f;              // 반경 대비
    [SerializeField] private float flashTime = 0.14f;
    [SerializeField] private float coreGlowSize = 1.3f;           // 반경 대비

    [Header("Ground Ring")]
    [SerializeField] private float ringTime = 0.45f;
    [SerializeField] private float ringStartScale = 0.6f;         // 반경 대비
    [SerializeField] private float ringEndScale = 1.45f;

    [Header("Debris")]
    [SerializeField] private int debrisCount = 28;
    [SerializeField] private float debrisSpeedMin = 14f;
    [SerializeField] private float debrisSpeedMax = 26f;
    [SerializeField] private float debrisLifeMin = 0.25f;
    [SerializeField] private float debrisLifeMax = 0.5f;
    [SerializeField] private float debrisDrag = 4f;
    [SerializeField] private float debrisWidth = 0.18f;
    [SerializeField] private float holdDebrisRate = 18f;          // 유지 중 표면에서 튀는 빛줄기 초당 수

    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int MainColorId = Shader.PropertyToID("_MainColor");
    private static readonly int DeepColorId = Shader.PropertyToID("_DeepColor");
    private static readonly int ModeId = Shader.PropertyToID("_Mode");
    private static readonly int CullId = Shader.PropertyToID("_Cull");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static readonly int SwirlBandsId = Shader.PropertyToID("_SwirlBands");
    private static readonly int SwirlTwistId = Shader.PropertyToID("_SwirlTwist");
    private static readonly int SwirlSpeedId = Shader.PropertyToID("_SwirlSpeed");
    private static readonly int BandAlphaId = Shader.PropertyToID("_BandAlpha");
    private static readonly int RingInnerId = Shader.PropertyToID("_RingInner");

    private const float ModeDome = 2f;
    private const float ModeFlare = 3f;
    private const float ModeRing = 4f;
    private const float ModeStreak = 5f;
    private const float CullOff = 0f;

    private BusterShotExplosion explosion;
    private Material ringMaterial;
    private Material innerDomeMaterial;
    private Material outerDomeMaterial;
    private Material overlayMaterial;
    private MaterialPropertyBlock block;
    private Transform lineRoot;
    private LineRenderer[] debrisLines;
    private DebrisState[] debris;
    private Camera cachedCamera;
    private float seed;
    private float debrisAccumulator;
    private bool hasBurst;

    private void Awake()
    {
        explosion = GetComponent<BusterShotExplosion>();
        block = new MaterialPropertyBlock();
        BuildMaterials();
        BuildLines();
    }

    private void OnEnable()
    {
        seed = Random.Range(0f, 100f);
        debrisAccumulator = 0f;
        hasBurst = false;
        cachedCamera = Camera.main;
        ClearDebris();
    }

    private void OnDisable()
    {
        ClearDebris();
    }

    private void OnDestroy()
    {
        DestroyMaterial(ringMaterial);
        DestroyMaterial(innerDomeMaterial);
        DestroyMaterial(outerDomeMaterial);
        DestroyMaterial(overlayMaterial);
    }

    private void LateUpdate()
    {
        if (effectMaterial == null || explosion == null)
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

        float deltaTime = Time.deltaTime;
        float time = explosion.Elapsed;
        float radius = explosion.Radius;
        Vector3 center = transform.position;
        Transform cameraTransform = cachedCamera.transform;
        Quaternion billboard = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);

        float domeScale = EvaluateDomeScale(time);
        float domeAlpha = EvaluateDomeAlpha(time);

        if (hasBurst == false)
        {
            hasBurst = true;
            for (int i = 0; i < debrisCount; i++)
            {
                SpawnDebris(center + Vector3.up * radius * 0.2f, radius, true);
            }
        }

        // 유지 중 반구 표면에서 계속 튀는 빛줄기
        if (time < explosion.ExpandTime + explosion.HoldTime)
        {
            debrisAccumulator += holdDebrisRate * deltaTime;
            while (debrisAccumulator >= 1f)
            {
                debrisAccumulator -= 1f;
                SpawnDebris(center, radius * domeScale, false);
            }
        }

        // 바닥 충격파 링 (바닥에 눕힘)
        if (time < ringTime)
        {
            float ringProgress = time / Mathf.Max(ringTime, 0.0001f);
            float ringScale = Mathf.Lerp(ringStartScale, ringEndScale, EaseOutCubic(ringProgress)) * radius * 2f;
            block.SetFloat(RingInnerId, Mathf.Lerp(0.75f, 0.94f, ringProgress));
            DrawMesh(ringMaterial, BusterShotMeshes.Quad, Matrix4x4.TRS(center + Vector3.up * 0.05f, Quaternion.Euler(90f, 0f, 0f), Vector3.one * ringScale), 1f - ringProgress);
        }

        // 소용돌이 반구: 안쪽 -> 바깥 (렌더 큐 순서)
        if (domeScale > 0.001f && domeAlpha > 0.001f)
        {
            float wobble = 1f + Mathf.Sin(time * 37f + seed) * wobbleAmount;
            Quaternion spin = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Vector3 innerScale = Vector3.one * radius * domeScale * innerDomeScale * wobble;
            DrawMesh(innerDomeMaterial, BusterShotMeshes.Hemisphere, Matrix4x4.TRS(center, spin, innerScale), domeAlpha);

            Vector3 outerScale = new Vector3(radius * domeScale * wobble, radius * domeScale / wobble, radius * domeScale * wobble);
            DrawMesh(outerDomeMaterial, BusterShotMeshes.Hemisphere, Matrix4x4.TRS(center, spin, outerScale), domeAlpha);
        }

        // 중심 글로우, 발사 섬광
        Vector3 glowPosition = center + Vector3.up * radius * 0.3f * domeScale;
        DrawMesh(overlayMaterial, BusterShotMeshes.Quad, Matrix4x4.TRS(glowPosition, billboard, Vector3.one * radius * coreGlowSize * domeScale), domeAlpha);
        if (time < flashTime)
        {
            float flashProgress = time / Mathf.Max(flashTime, 0.0001f);
            float size = radius * flashSize * Mathf.Lerp(0.5f, 1f, EaseOutCubic(flashProgress));
            DrawMesh(overlayMaterial, BusterShotMeshes.Quad, Matrix4x4.TRS(glowPosition, billboard, Vector3.one * size), 1f - flashProgress);
        }

        UpdateDebris(deltaTime);
    }

    /// <summary>
    /// 확장(오버슈트) -> 유지 -> 소멸 구간별 반구 크기 배율.
    /// </summary>
    private float EvaluateDomeScale(float time)
    {
        float expandTime = Mathf.Max(explosion.ExpandTime, 0.0001f);
        if (time < expandTime)
        {
            float t = time / expandTime;
            return Mathf.Lerp(0.05f, popOvershoot, EaseOutCubic(t));
        }

        float holdEnd = expandTime + explosion.HoldTime;
        if (time < holdEnd)
        {
            float t = Mathf.Clamp01((time - expandTime) / 0.12f);
            return Mathf.Lerp(popOvershoot, 1f, EaseOutCubic(t));
        }

        float fade = Mathf.Clamp01((time - holdEnd) / Mathf.Max(explosion.FadeTime, 0.0001f));
        return Mathf.Lerp(1f, 0.8f, fade);
    }

    private float EvaluateDomeAlpha(float time)
    {
        float holdEnd = explosion.ExpandTime + explosion.HoldTime;
        if (time < holdEnd)
        {
            return 1f;
        }

        float fade = Mathf.Clamp01((time - holdEnd) / Mathf.Max(explosion.FadeTime, 0.0001f));
        return 1f - fade;
    }

    /// <summary>
    /// 사방(버스트) 또는 반구 표면(유지 중)에서 튀어나가 감속하는 빛줄기를 만든다.
    /// </summary>
    private void SpawnDebris(Vector3 origin, float radius, bool isBurst)
    {
        int index = FindFreeDebris();
        if (index < 0)
        {
            return;
        }

        Vector3 direction = Random.onUnitSphere;
        direction.y = Mathf.Abs(direction.y) * 0.8f + 0.1f;
        direction.Normalize();

        DebrisState state = new DebrisState();
        state.IsActive = true;
        state.Position = isBurst ? origin : origin + direction * radius * 0.95f;
        float speed = Random.Range(debrisSpeedMin, debrisSpeedMax) * (isBurst ? 1f : 0.5f);
        state.Velocity = direction * speed;
        state.Age = 0f;
        state.LifeTime = Random.Range(debrisLifeMin, debrisLifeMax);
        debris[index] = state;
    }

    private void UpdateDebris(float deltaTime)
    {
        for (int i = 0; i < debris.Length; i++)
        {
            LineRenderer line = debrisLines[i];
            if (debris[i].IsActive == false)
            {
                line.enabled = false;
                continue;
            }

            DebrisState state = debris[i];
            state.Age += deltaTime;
            if (state.Age >= state.LifeTime)
            {
                state.IsActive = false;
                debris[i] = state;
                line.enabled = false;
                continue;
            }

            state.Position += state.Velocity * deltaTime;
            state.Velocity *= Mathf.Max(0f, 1f - debrisDrag * deltaTime);
            float life = 1f - state.Age / state.LifeTime;

            line.enabled = true;
            line.SetPosition(0, state.Position - state.Velocity * 0.05f);
            line.SetPosition(1, state.Position);
            line.widthMultiplier = debrisWidth * life;
            debris[i] = state;
        }
    }

    private int FindFreeDebris()
    {
        for (int i = 0; i < debris.Length; i++)
        {
            if (debris[i].IsActive == false)
            {
                return i;
            }
        }

        return -1;
    }

    private void ClearDebris()
    {
        if (debris == null)
        {
            return;
        }

        for (int i = 0; i < debris.Length; i++)
        {
            debris[i].IsActive = false;
            debrisLines[i].enabled = false;
        }
    }

    private void DrawMesh(Material material, Mesh mesh, Matrix4x4 matrix, float alpha)
    {
        if (alpha <= 0.001f)
        {
            return;
        }

        block.SetFloat(SeedId, seed);
        block.SetFloat(AlphaId, alpha);

        RenderParams renderParams = new RenderParams(material);
        renderParams.matProps = block;
        renderParams.shadowCastingMode = ShadowCastingMode.Off;
        renderParams.receiveShadows = false;
        renderParams.layer = gameObject.layer;
        Graphics.RenderMesh(renderParams, mesh, 0, matrix);
    }

    private static float EaseOutCubic(float t)
    {
        float inverse = 1f - Mathf.Clamp01(t);
        return 1f - inverse * inverse * inverse;
    }

    private void BuildMaterials()
    {
        if (effectMaterial == null)
        {
            return;
        }

        int baseQueue = effectMaterial.renderQueue;
        ringMaterial = CreateLayerMaterial("GroundRing", ModeRing, baseQueue - 2);

        innerDomeMaterial = CreateLayerMaterial("InnerDome", ModeDome, baseQueue - 1);
        innerDomeMaterial.SetFloat(SwirlBandsId, 3f);
        innerDomeMaterial.SetFloat(SwirlTwistId, -2.2f);
        innerDomeMaterial.SetFloat(SwirlSpeedId, innerSwirlSpeed);
        innerDomeMaterial.SetFloat(BandAlphaId, 0.2f);

        outerDomeMaterial = CreateLayerMaterial("OuterDome", ModeDome, baseQueue);
        outerDomeMaterial.SetFloat(SwirlBandsId, 4f);
        outerDomeMaterial.SetFloat(SwirlTwistId, 1.6f);
        outerDomeMaterial.SetFloat(SwirlSpeedId, outerSwirlSpeed);
        outerDomeMaterial.SetFloat(BandAlphaId, 0.35f);

        overlayMaterial = CreateLayerMaterial("Overlay", ModeFlare, baseQueue + 1);
    }

    private Material CreateLayerMaterial(string suffix, float mode, int renderQueue)
    {
        Material material = new Material(effectMaterial);
        material.name = effectMaterial.name + "_" + suffix;
        material.SetFloat(ModeId, mode);
        material.SetFloat(CullId, CullOff);
        material.SetColor(CoreColorId, coreColor);
        material.SetColor(MainColorId, mainColor);
        material.SetColor(DeepColorId, deepColor);
        material.renderQueue = renderQueue;
        return material;
    }

    private void BuildLines()
    {
        GameObject rootObject = new GameObject("BusterShotExplosionVFX");
        lineRoot = rootObject.transform;
        lineRoot.SetParent(transform, false);

        MaterialPropertyBlock lineBlock = new MaterialPropertyBlock();
        lineBlock.SetFloat(ModeId, ModeStreak);
        lineBlock.SetColor(CoreColorId, coreColor);
        lineBlock.SetColor(MainColorId, mainColor);
        lineBlock.SetColor(DeepColorId, deepColor);
        lineBlock.SetFloat(AlphaId, 1f);

        AnimationCurve streakCurve = new AnimationCurve(
            new Keyframe(0f, 0.15f),
            new Keyframe(1f, 1f)
        );

        int count = Mathf.Max(0, debrisCount + Mathf.CeilToInt(holdDebrisRate * debrisLifeMax));
        debris = new DebrisState[count];
        debrisLines = new LineRenderer[count];
        for (int i = 0; i < count; i++)
        {
            GameObject lineObject = new GameObject("Debris_" + i);
            lineObject.layer = gameObject.layer;
            lineObject.transform.SetParent(lineRoot, false);

            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.sharedMaterial = effectMaterial;
            line.textureMode = LineTextureMode.Stretch;
            line.alignment = LineAlignment.View;
            line.numCapVertices = 0;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.lightProbeUsage = LightProbeUsage.Off;
            line.reflectionProbeUsage = ReflectionProbeUsage.Off;
            line.sortingOrder = 2;
            line.widthCurve = streakCurve;
            line.enabled = false;
            if (effectMaterial != null)
            {
                line.SetPropertyBlock(lineBlock);
            }

            debrisLines[i] = line;
        }
    }

    private static void DestroyMaterial(Material material)
    {
        if (material != null)
        {
            Destroy(material);
        }
    }
}
