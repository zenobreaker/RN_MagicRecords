using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 마탄 : 극악무도(버스터샷) 탄환 연출. 반투명한 푸른 구체 껍질 안에서 나선 소용돌이가 돌고,
/// 바깥에서는 기울어진 축의 빛 호가 빠르게 궤도를 돈다 (나선환 느낌).
/// 판정/이동은 BusterShotProjectile이 담당하고, 이 컴포넌트는 시각 연출만 처리한다.
/// </summary>
public class BusterShotBulletVFX : MonoBehaviour
{
    [Header("Material")]
    [SerializeField] private Material effectMaterial;

    [Header("Colors")]
    [SerializeField, ColorUsage(true, true)] private Color coreColor = new Color(1.6f, 1.9f, 2.0f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color mainColor = new Color(0.25f, 0.9f, 1.6f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color deepColor = new Color(0.05f, 0.25f, 0.9f, 1f);

    [Header("Sphere")]
    [SerializeField] private float shellRadius = 0.32f;
    [SerializeField] private float vortexSize = 0.62f;           // 내부 소용돌이 쿼드 지름
    [SerializeField] private float glowSize = 1.5f;              // 바깥 글로우 지름
    [SerializeField] private float pulseAmplitude = 0.06f;
    [SerializeField] private float pulseFrequency = 18f;
    [SerializeField] private float vortexSpinSpeed = 3.5f;

    [Header("Orbit Arcs")]
    [SerializeField] private int arcCount = 4;
    [SerializeField] private int arcSegments = 14;
    [SerializeField] private float arcRadius = 0.42f;
    [SerializeField] private float arcSpanDegrees = 220f;
    [SerializeField] private float arcSpeedMin = 9f;              // 라디안/초
    [SerializeField] private float arcSpeedMax = 15f;
    [SerializeField] private float arcWidth = 0.05f;

    [Header("Trail")]
    [SerializeField] private float trailLength = 1.4f;
    [SerializeField] private float trailWidth = 0.22f;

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
    private LineRenderer[] arcLines;
    private LineRenderer trailLine;
    private Vector3[] arcAxes;
    private float[] arcPhases;
    private float[] arcSpeeds;
    private Vector3[] arcPointBuffer;
    private Vector3 lastPosition;
    private Camera cachedCamera;
    private float seed;
    private float elapsed;
    private BusterShotProjectile projectile;
    private float VisualScale => projectile.SafeInvoke(value => value.VisualScale, 1f);

    private void Awake()
    {
        projectile = GetComponent<BusterShotProjectile>();
        block = new MaterialPropertyBlock();
        BuildMaterials();
        BuildLines();
    }

    private void OnEnable()
    {
        seed = Random.Range(0f, 100f);
        elapsed = 0f;
        lastPosition = transform.position;
        cachedCamera = Camera.main;
        ResetArcs();
        SetLinesEnabled(false);
    }

    private void OnDisable()
    {
        SetLinesEnabled(false);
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

        Vector3 center = transform.position;
        float pulse = 1f + Mathf.Sin(elapsed * pulseFrequency + seed) * pulseAmplitude;
        Transform cameraTransform = cachedCamera.transform;
        Quaternion billboard = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);

        // 글로우 -> 껍질 -> 내부 소용돌이 순서 (렌더 큐)
        DrawMesh(glowMaterial, BusterShotMeshes.Quad, Matrix4x4.TRS(center, billboard, Vector3.one * glowSize * pulse));

        Quaternion shellRotation = Quaternion.Euler(elapsed * 220f, elapsed * 310f, 0f);
        DrawMesh(shellMaterial, BusterShotMeshes.Sphere, Matrix4x4.TRS(center, shellRotation, Vector3.one * shellRadius * pulse));

        Quaternion vortexRotation = billboard * Quaternion.Euler(0f, 0f, -elapsed * vortexSpinSpeed * Mathf.Rad2Deg);
        DrawMesh(vortexMaterial, BusterShotMeshes.Quad, Matrix4x4.TRS(center, vortexRotation, Vector3.one * vortexSize * pulse));

        UpdateArcs(center, pulse, deltaTime);
        UpdateTrail(center);
        lastPosition = center;
    }

    /// <summary>
    /// 기울어진 축을 따라 구체 바깥을 빠르게 도는 빛 호.
    /// </summary>
    private void UpdateArcs(Vector3 center, float pulse, float deltaTime)
    {
        float span = arcSpanDegrees * Mathf.Deg2Rad;
        int pointCount = arcPointBuffer.Length;

        for (int i = 0; i < arcLines.Length; i++)
        {
            arcPhases[i] += arcSpeeds[i] * deltaTime;

            // 축이 천천히 세차 운동해서 매번 다른 궤도를 그림
            arcAxes[i] = Quaternion.AngleAxis(deltaTime * 70f, Vector3.up) * arcAxes[i];
            Vector3 axis = arcAxes[i].normalized;
            Vector3 tangent = Vector3.Cross(axis, Vector3.up);
            if (tangent.sqrMagnitude < 0.0001f)
            {
                tangent = Vector3.Cross(axis, Vector3.right);
            }

            tangent.Normalize();
            Vector3 bitangent = Vector3.Cross(axis, tangent);
            float r = arcRadius * pulse * (1f + i * 0.08f) * VisualScale;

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
            line.widthMultiplier = arcWidth * VisualScale;
        }
    }

    /// <summary>
    /// 이동 방향 뒤로 늘어지는 짧은 빛 꼬리.
    /// </summary>
    private void UpdateTrail(Vector3 center)
    {
        Vector3 velocity = center - lastPosition;
        if (velocity.sqrMagnitude < 0.000001f)
        {
            trailLine.enabled = false;
            return;
        }

        Vector3 back = -velocity.normalized;
        trailLine.enabled = true;
        trailLine.SetPosition(0, center + back * trailLength);
        trailLine.SetPosition(1, center);
        trailLine.widthMultiplier = trailWidth * VisualScale;
    }

    private void ResetArcs()
    {
        if (arcAxes == null)
        {
            return;
        }

        for (int i = 0; i < arcAxes.Length; i++)
        {
            arcAxes[i] = Random.onUnitSphere;
            arcPhases[i] = Random.Range(0f, Mathf.PI * 2f);
            arcSpeeds[i] = Random.Range(arcSpeedMin, arcSpeedMax) * (Random.value < 0.5f ? -1f : 1f);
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
        Graphics.RenderMesh(renderParams, mesh, 0, matrix * Matrix4x4.Scale(Vector3.one * VisualScale));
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
        GameObject rootObject = new GameObject("BusterShotBulletVFX");
        lineRoot = rootObject.transform;
        lineRoot.SetParent(transform, false);

        MaterialPropertyBlock lineBlock = new MaterialPropertyBlock();
        lineBlock.SetFloat(ModeId, ModeStreak);
        lineBlock.SetColor(CoreColorId, coreColor);
        lineBlock.SetColor(MainColorId, mainColor);
        lineBlock.SetColor(DeepColorId, deepColor);
        lineBlock.SetFloat(AlphaId, 1f);

        int safeSegments = Mathf.Max(2, arcSegments);
        arcPointBuffer = new Vector3[safeSegments];
        int count = Mathf.Max(0, arcCount);
        arcLines = new LineRenderer[count];
        arcAxes = new Vector3[count];
        arcPhases = new float[count];
        arcSpeeds = new float[count];

        // 호의 머리 쪽이 두껍고 밝음
        AnimationCurve arcCurve = new AnimationCurve(
            new Keyframe(0f, 0.1f),
            new Keyframe(1f, 1f)
        );

        for (int i = 0; i < count; i++)
        {
            arcLines[i] = CreateLine("Arc_" + i, safeSegments, lineBlock);
            arcLines[i].widthCurve = arcCurve;
        }

        trailLine = CreateLine("Trail", 2, lineBlock);
        trailLine.widthCurve = arcCurve;
        ResetArcs();
    }

    private LineRenderer CreateLine(string objectName, int positionCount, MaterialPropertyBlock lineBlock)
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
        line.enabled = false;
        if (effectMaterial != null)
        {
            line.SetPropertyBlock(lineBlock);
        }

        return line;
    }

    private void SetLinesEnabled(bool isEnabled)
    {
        if (arcLines != null)
        {
            for (int i = 0; i < arcLines.Length; i++)
            {
                arcLines[i].enabled = isEnabled;
            }
        }

        if (trailLine != null)
        {
            trailLine.enabled = isEnabled;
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
