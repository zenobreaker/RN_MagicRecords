using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 회피로 기술을 캔슬하거나 상대 공격을 회피했을 때의 연출. 날카로운 효과음, 섬광 고리, 이동 경로의 잔상을 함께 재생한다.
/// 잔상은 현재 자세의 메시를 복사해 그리며 충돌이나 판정에는 관여하지 않는다.
/// </summary>
[DisallowMultipleComponent]
public class EvadeFeedbackComponent : MonoBehaviour
{
    private const int MaxGhosts = 8;
    private const float ModeStar = 1f;
    private const float ModeGlow = 2f;
    private const float ModeRing = 4f;

    [Header("Sound")]
    [Tooltip("SoundManager에 등록된 효과음 이름")]
    [SerializeField] private string soundName = "sfx_evade_ping";

    [Header("Afterimage")]
    [SerializeField] private Material afterimageMaterial;
    [SerializeField, ColorUsage(true, true)] private Color afterimageColor = new Color(0.05f, 0.5f, 1.2f, 1f);
    [Tooltip("한 번의 회피에서 남기는 잔상 수")]
    [SerializeField, Range(1, MaxGhosts)] private int ghostCount = 5;
    [Tooltip("잔상을 남기는 이동 간격(월드 단위)")]
    [SerializeField, Min(0.1f)] private float ghostSpacing = 1.1f;
    [Tooltip("이 시간(초) 안에 이동한 구간에만 잔상을 남긴다")]
    [SerializeField, Min(0.05f)] private float captureDuration = 0.3f;
    [Tooltip("본체와 이 거리(월드 단위)보다 가까운 잔상은 흐리게 그려 몸을 덮지 않게 한다")]
    [SerializeField, Min(0.1f)] private float ownerClearDistance = 1.2f;
    [Tooltip("잔상이 사라지는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.05f)] private float ghostLifeTime = 0.4f;

    [Header("Flash")]
    [SerializeField] private Material flashMaterial;
    [SerializeField, ColorUsage(true, true)] private Color flashCoreColor = new Color(1.6f, 1.8f, 2f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color flashTintColor = new Color(0.4f, 1.4f, 2.2f, 1f);
    [SerializeField, Min(0.05f)] private float flashDuration = 0.25f;
    [SerializeField, Min(0f)] private float flashSize = 3.2f;
    [SerializeField] private float flashHeight = 1f;

    [Header("Just Evade Flash")]
    [SerializeField, ColorUsage(true, true)] private Color justFlashTintColor = new Color(2.4f, 1.5f, 0.3f, 1f);
    [Tooltip("저스트 회피 섬광의 크기 배율")]
    [SerializeField, Min(1f)] private float justFlashScale = 1.5f;

    [Header("Timing")]
    [Tooltip("한 번의 회피로 여러 공격을 피해도 연출이 겹치지 않게 하는 최소 간격(초)")]
    [SerializeField, Min(0f)] private float minimumInterval = 0.3f;

    private struct Part
    {
        public Mesh mesh;
        public Matrix4x4 matrix;
        public bool isVisible;
    }

    private class Ghost
    {
        public Part[] parts;
        public Mesh[] bakedMeshes;
        public Vector3 position;
        public float age;
        public bool isActive;
    }

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
    private static readonly int ModeId = Shader.PropertyToID("_Mode");

    private readonly List<Renderer> sourceRenderers = new List<Renderer>();
    private readonly Ghost[] ghosts = new Ghost[MaxGhosts];
    private MaterialPropertyBlock block;
    private Player player;
    private SkillComponent skill;
    private Camera cachedCamera;
    private int nextGhost;
    private int remainingGhosts;
    private float captureTimer;
    private Vector3 lastGhostPosition;
    private float nextPlayTime;
    private float flashAge;
    private bool isFlashing;
    private bool isJustFlash;
    private Vector3 flashPosition;

    private void Awake()
    {
        player = GetComponent<Player>();
        skill = GetComponent<SkillComponent>();
        block = new MaterialPropertyBlock();

        // 본체와 무기 메시만 사용한다. 스프라이트와 트레일, 전투 중 붙는 이펙트는 제외된다.
        foreach (Renderer source in GetComponentsInChildren<Renderer>(true))
        {
            if (source is SkinnedMeshRenderer || source is MeshRenderer)
            {
                sourceRenderers.Add(source);
            }
        }
    }

    private void OnEnable()
    {
        if (player != null)
        {
            player.OnAttackEvaded += Play;
            player.OnJustEvaded += PlayJustEvade;
        }
        if (skill != null)
        {
            skill.OnSubActionCancel += Play;
        }
    }

    private void OnDisable()
    {
        if (player != null)
        {
            player.OnAttackEvaded -= Play;
            player.OnJustEvaded -= PlayJustEvade;
        }
        if (skill != null)
        {
            skill.OnSubActionCancel -= Play;
        }

        remainingGhosts = 0;
        isFlashing = false;
        foreach (Ghost ghost in ghosts)
        {
            if (ghost != null)
            {
                ghost.isActive = false;
            }
        }
    }

    private void OnDestroy()
    {
        foreach (Ghost ghost in ghosts)
        {
            if (ghost == null)
            {
                continue;
            }

            foreach (Mesh mesh in ghost.bakedMeshes)
            {
                if (mesh != null)
                {
                    Destroy(mesh);
                }
            }
        }
    }

    /// <summary>효과음과 섬광을 재생하고 잔상 기록을 시작합니다.</summary>
    public void Play()
    {
        if (isActiveAndEnabled == false || Time.time < nextPlayTime)
        {
            return;
        }

        StartFeedback(false);
    }

    /// <summary>직전 회피 연출과 간격이 겹쳐도 금색 섬광으로 저스트 회피 성공을 구분해 보여 줍니다.</summary>
    private void PlayJustEvade()
    {
        if (isActiveAndEnabled)
        {
            StartFeedback(true);
        }
    }

    private void StartFeedback(bool isJustEvade)
    {
        nextPlayTime = Time.time + minimumInterval;
        isJustFlash = isJustEvade;
        SoundManager.Instance.SafeInvoke(manager => manager.PlaySFX(soundName));

        isFlashing = true;
        flashAge = 0f;
        flashPosition = transform.position + Vector3.up * flashHeight;

        // 시작 지점의 잔상을 바로 남기고, 이후에는 이동한 거리마다 추가한다.
        remainingGhosts = ghostCount - 1;
        captureTimer = captureDuration;
        CaptureGhost();
    }

    /// <summary>애니메이션과 이동이 끝난 뒤의 자세를 쓰기 위해 LateUpdate에서 처리합니다.</summary>
    private void LateUpdate()
    {
        float deltaTime = Time.deltaTime;
        UpdateCapture(deltaTime);
        DrawGhosts(deltaTime);
        DrawFlash(deltaTime);
    }

    private void UpdateCapture(float deltaTime)
    {
        if (remainingGhosts <= 0)
        {
            return;
        }

        captureTimer -= deltaTime;
        if (captureTimer <= 0f)
        {
            remainingGhosts = 0;
            return;
        }
        if ((transform.position - lastGhostPosition).sqrMagnitude < ghostSpacing * ghostSpacing)
        {
            return;
        }

        remainingGhosts--;
        CaptureGhost();
    }

    private void CaptureGhost()
    {
        if (ghosts[nextGhost] == null)
        {
            ghosts[nextGhost] = new Ghost
            {
                parts = new Part[sourceRenderers.Count],
                bakedMeshes = new Mesh[sourceRenderers.Count]
            };
        }

        Ghost ghost = ghosts[nextGhost];
        nextGhost = (nextGhost + 1) % MaxGhosts;
        ghost.age = 0f;
        ghost.position = transform.position;
        ghost.isActive = true;
        lastGhostPosition = ghost.position;

        for (int i = 0; i < sourceRenderers.Count; i++)
        {
            Renderer source = sourceRenderers[i];
            ghost.parts[i].isVisible = false;
            if (source == null || source.enabled == false || source.gameObject.activeInHierarchy == false)
            {
                continue;
            }

            Mesh mesh = null;
            if (source is SkinnedMeshRenderer skinned)
            {
                if (skinned.sharedMesh == null)
                {
                    continue;
                }
                if (ghost.bakedMeshes[i] == null)
                {
                    ghost.bakedMeshes[i] = new Mesh();
                    ghost.bakedMeshes[i].name = "EvadeAfterimage";
                }

                mesh = ghost.bakedMeshes[i];
                skinned.BakeMesh(mesh, true);
            }
            else if (source.TryGetComponent<MeshFilter>(out var filter))
            {
                mesh = filter.sharedMesh;
            }

            if (mesh == null)
            {
                continue;
            }

            ghost.parts[i].mesh = mesh;
            ghost.parts[i].matrix = source.transform.localToWorldMatrix;
            ghost.parts[i].isVisible = true;
        }
    }

    private void DrawGhosts(float deltaTime)
    {
        foreach (Ghost ghost in ghosts)
        {
            if (ghost == null || ghost.isActive == false)
            {
                continue;
            }

            float fade = 1f - ghost.age / ghostLifeTime;
            ghost.age += deltaTime;
            if (fade <= 0f)
            {
                ghost.isActive = false;
                continue;
            }
            if (afterimageMaterial == null)
            {
                continue;
            }

            float ownerDistance = Vector3.Distance(transform.position, ghost.position);
            float clearance = Mathf.Clamp01(ownerDistance / ownerClearDistance);
            block.Clear();
            block.SetColor(ColorId, afterimageColor);
            block.SetFloat(AlphaId, fade * clearance * clearance);
            RenderParams renderParams = CreateRenderParams(afterimageMaterial);
            foreach (Part part in ghost.parts)
            {
                if (part.isVisible == false || part.mesh == null)
                {
                    continue;
                }

                for (int i = 0; i < part.mesh.subMeshCount; i++)
                {
                    Graphics.RenderMesh(renderParams, part.mesh, i, part.matrix);
                }
            }
        }
    }

    private void DrawFlash(float deltaTime)
    {
        if (isFlashing == false)
        {
            return;
        }

        float progress = flashAge / flashDuration;
        flashAge += deltaTime;
        if (progress >= 1f)
        {
            isFlashing = false;
            return;
        }

        if (cachedCamera == null)
        {
            cachedCamera = Camera.main;
        }
        if (cachedCamera == null || flashMaterial == null)
        {
            return;
        }

        Transform cameraTransform = cachedCamera.transform;
        Quaternion billboard = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);
        float remaining = 1f - progress;
        float ease = 1f - remaining * remaining;

        float size = isJustFlash ? flashSize * justFlashScale : flashSize;

        DrawFlashMesh(MuzzleFlashMeshes.Quad, billboard, size * Mathf.Lerp(0.3f, 1f, ease), ModeRing, remaining);
        DrawFlashMesh(MuzzleFlashMeshes.Star, billboard, size * 0.7f * remaining, ModeStar, remaining);
        DrawFlashMesh(MuzzleFlashMeshes.Quad, billboard, size * 0.6f, ModeGlow, remaining * remaining);
    }

    private void DrawFlashMesh(Mesh mesh, Quaternion rotation, float size, float mode, float alpha)
    {
        block.Clear();
        block.SetColor(CoreColorId, flashCoreColor);
        block.SetColor(TintColorId, isJustFlash ? justFlashTintColor : flashTintColor);
        block.SetFloat(ModeId, mode);
        block.SetFloat(AlphaId, alpha);
        Graphics.RenderMesh(CreateRenderParams(flashMaterial), mesh, 0,
            Matrix4x4.TRS(flashPosition, rotation, Vector3.one * size));
    }

    private RenderParams CreateRenderParams(Material material)
    {
        RenderParams renderParams = new RenderParams(material);
        renderParams.matProps = block;
        renderParams.shadowCastingMode = ShadowCastingMode.Off;
        renderParams.receiveShadows = false;
        renderParams.layer = gameObject.layer;
        return renderParams;
    }
}
