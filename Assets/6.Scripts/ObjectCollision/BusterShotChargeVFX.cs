using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 마탄 : 극악무도(버스터샷) 충전 연출. 총구에서 푸른 에너지 구가 점점 커지고,
/// 주변의 빛 입자가 중심으로 빨려 들어오며, 궤도 호가 점점 좁고 빠르게 감긴다.
/// Module_StartWeaponVFX로 총구에 생성되고 Module_StopWeaponVFX로 제거된다.
/// </summary>
public class BusterShotChargeVFX : MonoBehaviour
{
    private struct SparkState
    {
        public bool IsActive;
        public Vector3 Offset;      // 중심 기준 위치 (총구를 따라 움직이도록 상대 좌표)
        public float Speed;
        public float Age;
        public float LifeTime;
    }

    [Header("Material")]
    [SerializeField] private Material effectMaterial;

    [Header("Colors")]
    [SerializeField, ColorUsage(true, true)] private Color coreColor = new Color(1.6f, 1.9f, 2.0f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color mainColor = new Color(0.25f, 0.9f, 1.6f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color deepColor = new Color(0.05f, 0.25f, 0.9f, 1f);

    [Header("Timing")]
    [Tooltip("스킬 충전 페이즈 시간과 맞춘다")]
    [SerializeField] private float chargeTime = 0.45f;

    [Header("Energy Ball")]
    [SerializeField] private float shellRadius = 0.416f;          // 탄환과 같은 크기까지 커짐
    [SerializeField] private float vortexSize = 0.806f;
    [SerializeField] private float glowSize = 1.95f;
    [SerializeField] private float startScale = 0.2f;
    [SerializeField] private float endScale = 1.1f;
    [SerializeField] private float flickerAmount = 0.08f;

    [Header("Converging Sparks")]
    [SerializeField] private int sparkCount = 28;
    [SerializeField] private float sparkRate = 70f;
    [SerializeField] private float sparkSpawnRadiusMin = 1.2f;
    [SerializeField] private float sparkSpawnRadiusMax = 2.2f;
    [SerializeField] private float sparkSpeedMin = 6f;
    [SerializeField] private float sparkSpeedMax = 10f;
    [SerializeField] private float sparkWidth = 0.06f;

    [Header("Orbit Arcs")]
    [SerializeField] private int arcCount = 3;
    [SerializeField] private int arcSegments = 14;
    [SerializeField] private float arcStartRadius = 1.0f;
    [SerializeField] private float arcEndRadius = 0.55f;
    [SerializeField] private float arcStartSpeed = 6f;            // 라디안/초
    [SerializeField] private float arcEndSpeed = 18f;
    [SerializeField] private float arcSpanDegrees = 200f;
    [SerializeField] private float arcWidth = 0.06f;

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

    private const float ModeShell = 0f;
    private const float ModeVortex = 1f;
    private const float ModeFlare = 3f;
    private const float ModeStreak = 5f;
    private const float CullOff = 0f;

    private Material glowMaterial;
    private Material shellMaterial;
    private Material vortexMaterial;
    private MaterialPropertyBlock block;
    private Transform lineRoot;
    private LineRenderer[] sparkLines;
    private SparkState[] sparks;
    private LineRenderer[] arcLines;
    private Vector3[] arcAxes;
    private float[] arcPhases;
    private Vector3[] arcPointBuffer;
    private Camera cachedCamera;
    private float seed;
    private float elapsed;
    private float sparkAccumulator;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        BuildMaterials();
        BuildLines();
    }

    private void OnEnable()
    {
        seed = Random.Range(0f, 100f);
        elapsed = 0f;
        sparkAccumulator = 0f;
        cachedCamera = Camera.main;
        ResetState();
    }

    private void OnDisable()
    {
        SetLinesEnabled(sparkLines, false);
        SetLinesEnabled(arcLines, false);
    }

    private void OnDestroy()
    {
        DestroyMaterial(glowMaterial);
        DestroyMaterial(shellMaterial);
        DestroyMaterial(vortexMaterial);
    }

    private void LateUpdate()
    {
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

        float deltaTime = Time.deltaTime;
        elapsed += deltaTime;
        float progress = Mathf.Clamp01(elapsed / Mathf.Max(chargeTime, 0.0001f));
        float eased = progress * progress * (3f - 2f * progress);

        Vector3 center = transform.position;
        float flicker = 1f + (Mathf.PerlinNoise(elapsed * 25f, seed) - 0.5f) * 2f * flickerAmount;
        float scale = Mathf.Lerp(startScale, endScale, eased) * flicker;
        Transform cameraTransform = cachedCamera.transform;
        Quaternion billboard = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);

        // 글로우 -> 껍질 -> 내부 소용돌이 (점점 빨라짐)
        DrawMesh(glowMaterial, BusterShotMeshes.Quad, Matrix4x4.TRS(center, billboard, Vector3.one * glowSize * scale));

        Quaternion shellRotation = Quaternion.Euler(elapsed * 260f, elapsed * 340f, 0f);
        DrawMesh(shellMaterial, BusterShotMeshes.Sphere, Matrix4x4.TRS(center, shellRotation, Vector3.one * shellRadius * scale));

        float spin = elapsed * Mathf.Lerp(2f, 6f, eased);
        Quaternion vortexRotation = billboard * Quaternion.Euler(0f, 0f, -spin * Mathf.Rad2Deg);
        DrawMesh(vortexMaterial, BusterShotMeshes.Quad, Matrix4x4.TRS(center, vortexRotation, Vector3.one * vortexSize * scale));

        // 충전 끝 무렵까지 주변 에너지를 빨아들임
        if (progress < 0.95f)
        {
            sparkAccumulator += sparkRate * deltaTime;
            while (sparkAccumulator >= 1f)
            {
                sparkAccumulator -= 1f;
                SpawnSpark();
            }
        }

        UpdateSparks(center, deltaTime);
        UpdateArcs(center, eased, deltaTime);
    }

    private void SpawnSpark()
    {
        int index = -1;
        for (int i = 0; i < sparks.Length; i++)
        {
            if (sparks[i].IsActive == false)
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return;
        }

        float distance = Random.Range(sparkSpawnRadiusMin, sparkSpawnRadiusMax);
        float speed = Random.Range(sparkSpeedMin, sparkSpeedMax);

        SparkState spark = new SparkState();
        spark.IsActive = true;
        spark.Offset = Random.onUnitSphere * distance;
        spark.Speed = speed;
        spark.Age = 0f;
        spark.LifeTime = distance / speed;
        sparks[index] = spark;
    }

    /// <summary>
    /// 중심으로 빨려 들어가는 빛 입자. 총구가 움직여도 따라가도록 중심 기준 상대 위치로 계산한다.
    /// </summary>
    private void UpdateSparks(Vector3 center, float deltaTime)
    {
        for (int i = 0; i < sparks.Length; i++)
        {
            LineRenderer line = sparkLines[i];
            if (sparks[i].IsActive == false)
            {
                line.enabled = false;
                continue;
            }

            SparkState spark = sparks[i];
            spark.Age += deltaTime;
            if (spark.Age >= spark.LifeTime)
            {
                spark.IsActive = false;
                sparks[i] = spark;
                line.enabled = false;
                continue;
            }

            float distance = spark.Offset.magnitude;
            Vector3 inward = distance > 0.0001f ? -spark.Offset / distance : Vector3.zero;
            float step = Mathf.Min(spark.Speed * deltaTime, distance);
            spark.Offset += inward * step;
            float tail = Mathf.Min(spark.Speed * 0.06f, 0.6f);

            line.enabled = true;
            line.SetPosition(0, center + spark.Offset - inward * tail);
            line.SetPosition(1, center + spark.Offset);
            line.widthMultiplier = sparkWidth;
            sparks[i] = spark;
        }
    }

    /// <summary>
    /// 충전이 진행될수록 반지름이 줄고 빨라지는 궤도 호.
    /// </summary>
    private void UpdateArcs(Vector3 center, float eased, float deltaTime)
    {
        float radius = Mathf.Lerp(arcStartRadius, arcEndRadius, eased);
        float speed = Mathf.Lerp(arcStartSpeed, arcEndSpeed, eased);
        float span = arcSpanDegrees * Mathf.Deg2Rad;
        int pointCount = arcPointBuffer.Length;

        for (int i = 0; i < arcLines.Length; i++)
        {
            arcPhases[i] += speed * deltaTime * (i % 2 == 0 ? 1f : -1f);
            Vector3 axis = arcAxes[i];
            Vector3 tangent = Vector3.Cross(axis, Vector3.up);
            if (tangent.sqrMagnitude < 0.0001f)
            {
                tangent = Vector3.Cross(axis, Vector3.right);
            }

            tangent.Normalize();
            Vector3 bitangent = Vector3.Cross(axis, tangent);
            float r = radius * (1f + i * 0.1f);

            for (int p = 0; p < pointCount; p++)
            {
                float t = p / (float)(pointCount - 1);
                float angle = arcPhases[i] + span * t;
                arcPointBuffer[p] = center + (tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle)) * r;
            }

            LineRenderer line = arcLines[i];
            line.enabled = true;
            line.positionCount = pointCount;
            line.SetPositions(arcPointBuffer);
            line.widthMultiplier = arcWidth * Mathf.Lerp(0.6f, 1.2f, eased);
        }
    }

    private void ResetState()
    {
        if (sparks != null)
        {
            for (int i = 0; i < sparks.Length; i++)
            {
                sparks[i].IsActive = false;
                sparkLines[i].enabled = false;
            }
        }

        if (arcAxes != null)
        {
            for (int i = 0; i < arcAxes.Length; i++)
            {
                arcAxes[i] = Random.onUnitSphere;
                arcPhases[i] = Random.Range(0f, Mathf.PI * 2f);
            }
        }
    }

    private void DrawMesh(Material material, Mesh mesh, Matrix4x4 matrix)
    {
        block.SetFloat(SeedId, seed);
        block.SetFloat(AlphaId, 1f);

        RenderParams renderParams = new RenderParams(material);
        renderParams.matProps = block;
        renderParams.shadowCastingMode = ShadowCastingMode.Off;
        renderParams.receiveShadows = false;
        renderParams.layer = gameObject.layer;
        Graphics.RenderMesh(renderParams, mesh, 0, matrix);
    }

    private void BuildMaterials()
    {
        if (effectMaterial == null)
        {
            return;
        }

        int baseQueue = effectMaterial.renderQueue;
        glowMaterial = CreateLayerMaterial("Glow", ModeFlare, baseQueue - 1);
        shellMaterial = CreateLayerMaterial("Shell", ModeShell, baseQueue);
        vortexMaterial = CreateLayerMaterial("Vortex", ModeVortex, baseQueue + 1);
        vortexMaterial.SetFloat(SwirlBandsId, 3f);
        vortexMaterial.SetFloat(SwirlTwistId, 1.2f);
        vortexMaterial.SetFloat(SwirlSpeedId, 2.5f);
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
        GameObject rootObject = new GameObject("BusterShotChargeVFX");
        lineRoot = rootObject.transform;
        lineRoot.SetParent(transform, false);

        MaterialPropertyBlock lineBlock = new MaterialPropertyBlock();
        lineBlock.SetFloat(ModeId, ModeStreak);
        lineBlock.SetColor(CoreColorId, coreColor);
        lineBlock.SetColor(MainColorId, mainColor);
        lineBlock.SetColor(DeepColorId, deepColor);
        lineBlock.SetFloat(AlphaId, 1f);

        // 머리(중심 쪽)가 두껍고 밝음
        AnimationCurve headCurve = new AnimationCurve(
            new Keyframe(0f, 0.1f),
            new Keyframe(1f, 1f)
        );

        int count = Mathf.Max(0, sparkCount);
        sparks = new SparkState[count];
        sparkLines = new LineRenderer[count];
        for (int i = 0; i < count; i++)
        {
            sparkLines[i] = CreateLine("Spark_" + i, 2, lineBlock, headCurve);
        }

        int safeSegments = Mathf.Max(2, arcSegments);
        arcPointBuffer = new Vector3[safeSegments];
        int arcTotal = Mathf.Max(0, arcCount);
        arcLines = new LineRenderer[arcTotal];
        arcAxes = new Vector3[arcTotal];
        arcPhases = new float[arcTotal];
        for (int i = 0; i < arcTotal; i++)
        {
            arcLines[i] = CreateLine("Arc_" + i, safeSegments, lineBlock, headCurve);
        }

        ResetState();
    }

    private LineRenderer CreateLine(string objectName, int positionCount, MaterialPropertyBlock lineBlock, AnimationCurve widthCurve)
    {
        GameObject lineObject = new GameObject(objectName);
        lineObject.layer = gameObject.layer;
        lineObject.transform.SetParent(lineRoot, false);

        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = positionCount;
        line.sharedMaterial = effectMaterial;
        line.textureMode = LineTextureMode.Stretch;
        line.alignment = LineAlignment.View;
        line.numCapVertices = 0;
        line.numCornerVertices = 2;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.lightProbeUsage = LightProbeUsage.Off;
        line.reflectionProbeUsage = ReflectionProbeUsage.Off;
        line.sortingOrder = 2;
        line.widthCurve = widthCurve;
        line.enabled = false;
        if (effectMaterial != null)
        {
            line.SetPropertyBlock(lineBlock);
        }

        return line;
    }

    private static void SetLinesEnabled(LineRenderer[] lines, bool isEnabled)
    {
        if (lines == null)
        {
            return;
        }

        for (int i = 0; i < lines.Length; i++)
        {
            lines[i].enabled = isEnabled;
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
