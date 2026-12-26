using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 레일건 총열 연출. 원래 무기(남생이 대포) 자리에 겹쳐 띄운 좌우 분할 총열이 충전을 시작하면 갈라져 안쪽 발광 레일이 드러난다.
/// 총열이 있는 동안 원래 무기 렌더러는 숨기고, 제거될 때 다시 보이게 한다.
/// 충전되는 동안 레일 사이에 전기 아크와 빛이 모이고, 총구로 빨려 드는 입자가 늘어난다. 최대 충전 시 한 번 번쩍인다.
/// 발사되면(RailgunShot.Fired) 반동으로 튕긴 뒤 닫히며 들어가고, 충전이 취소되거나 스킬이 끝나도 닫힌 뒤 스스로 제거된다.
/// 수명을 스스로 관리하므로 SkillVFXComponent에 등록하지 않는다 (Module_RailgunBarrel이 생성).
/// </summary>
public class RailgunBarrelVFX : MonoBehaviour
{
    private const int MaxInflow = 24;
    private const int MaxArcs = 6;
    private const float ModeStar = 1f;
    private const float ModeGlow = 2f;
    private const float ModeSpark = 3f;
    private const float ModeRing = 4f;

    private enum State
    {
        Extending,
        Charging,
        Armed,
        Recoil,
        Closing,
    }

    [Header("Parts")]
    [SerializeField] private Transform leftHalf;
    [SerializeField] private Transform rightHalf;
    [Tooltip("안쪽 발광 면 재질. 렌더러마다 이 재질이 들어 있는 슬롯을 찾아 밝기를 조절한다")]
    [SerializeField] private Material glowMaterial;
    [Tooltip("glowMaterial이 비어 있을 때 사용할 슬롯 번호")]
    [SerializeField] private int glowMaterialIndex = 1;
    [SerializeField, ColorUsage(true, true)] private Color glowColor = new Color(0.35f, 1.3f, 2.2f, 1f);

    [Header("Motion")]
    [Tooltip("나타날 때 뒤에서 밀려 나오는 거리. 원래 무기 자리에 겹칠 때는 0")]
    [SerializeField] private float hiddenBack = 0f;
    [SerializeField] private float extendTime = 0.08f;
    [SerializeField] private float splitDistance = 0.16f;
    [SerializeField] private float splitTime = 0.28f;
    [SerializeField] private float recoilDistance = 0.18f;
    [SerializeField] private float recoilTime = 0.3f;
    [SerializeField] private float closeTime = 0.16f;
    [SerializeField] private float retractTime = 0.2f;
    [Tooltip("키를 뗀 뒤 발사가 확인되지 않으면 닫는 시간")]
    [SerializeField] private float armedTimeout = 2f;

    [Header("Energy")]
    [SerializeField] private Material effectMaterial;
    [SerializeField, ColorUsage(true, true)] private Color coreColor = new Color(1.5f, 1.7f, 1.9f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color tintColor = new Color(0.4f, 1.2f, 2.0f, 1f);
    [Tooltip("에너지가 모이는 지점 (총열 앞쪽, 로컬 Z)")]
    [SerializeField] private float focusForward = 0.25f;
    [SerializeField] private float coreGlowMin = 0.25f;
    [SerializeField] private float coreGlowMax = 1.2f;
    [SerializeField] private float inflowRadius = 1.3f;
    [SerializeField] private float inflowRate = 40f;
    [SerializeField] private float inflowLife = 0.22f;
    [SerializeField] private float arcInterval = 0.05f;
    [SerializeField] private float railFront = 0.32f;
    [SerializeField] private float railBack = -0.8f;

    private struct Inflow
    {
        public Vector3 start;
        public float age;
        public bool active;
    }

    private struct Arc
    {
        public Vector3 a;
        public Vector3 mid;
        public Vector3 b;
    }

    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
    private static readonly int ModeId = Shader.PropertyToID("_Mode");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static MaterialPropertyBlock block;
    private static MaterialPropertyBlock glowBlock;
    // 같은 무기를 여러 총열이 동시에 숨길 수 있으므로(재시전 중 이전 총열이 닫히는 중) 개수로 관리한다
    private static readonly Dictionary<Renderer, int> hiddenWeapons = new Dictionary<Renderer, int>();

    private readonly Inflow[] inflows = new Inflow[MaxInflow];
    private readonly Arc[] arcs = new Arc[MaxArcs];
    private ActiveSkill skill;
    private Character owner;
    private Renderer hiddenWeapon;
    private Renderer[] glowRenderers;
    private int[] glowSlots;
    private Vector3 leftBase;
    private Vector3 rightBase;
    private Camera cachedCamera;
    private State state;
    private float stateTime;
    private float progress;
    private float inflowAccumulator;
    private float arcTimer;
    private int arcCount;
    private bool sawWaiting;
    private bool fullFlashPlayed;
    private float fullFlashTime = -1f;
    private float closeFromSplit;
    private float closeFromBack;

    /// <summary>
    /// 생성 직후 스킬과 연결한다. 충전 진행률과 발사·취소 여부를 스킬 상태에서 읽는다.
    /// </summary>
    public void Bind(ActiveSkill boundSkill, Character boundOwner, Renderer weaponToHide)
    {
        skill = boundSkill;
        owner = boundOwner;
        HideWeapon(weaponToHide);
    }

    private void HideWeapon(Renderer weapon)
    {
        if (weapon == null || hiddenWeapon != null)
        {
            return;
        }

        hiddenWeapon = weapon;
        int count;
        hiddenWeapons.TryGetValue(weapon, out count);
        hiddenWeapons[weapon] = count + 1;
        weapon.enabled = false;
    }

    private void RestoreWeapon()
    {
        if (ReferenceEquals(hiddenWeapon, null))
        {
            return;
        }

        if (hiddenWeapon == null)
        {
            // 무기가 먼저 파괴된 경우: 기록만 정리한다
            hiddenWeapons.Remove(hiddenWeapon);
            hiddenWeapon = null;
            return;
        }

        int count;
        hiddenWeapons.TryGetValue(hiddenWeapon, out count);
        count--;
        if (count <= 0)
        {
            hiddenWeapons.Remove(hiddenWeapon);
            hiddenWeapon.enabled = true;
        }
        else
        {
            hiddenWeapons[hiddenWeapon] = count;
        }

        hiddenWeapon = null;
    }

    private void Awake()
    {
        if (block == null)
        {
            block = new MaterialPropertyBlock();
        }

        if (glowBlock == null)
        {
            glowBlock = new MaterialPropertyBlock();
        }

        if (leftHalf != null)
        {
            leftBase = leftHalf.localPosition;
        }

        if (rightHalf != null)
        {
            rightBase = rightHalf.localPosition;
        }

        glowRenderers = GetComponentsInChildren<Renderer>(true);
        glowSlots = new int[glowRenderers.Length];
        for (int i = 0; i < glowRenderers.Length; i++)
        {
            glowSlots[i] = FindGlowSlot(glowRenderers[i]);
        }
    }

    /// <summary>
    /// 메시마다 재질 슬롯 순서가 다를 수 있으므로 발광 재질이 들어 있는 슬롯을 찾는다. 없으면 -1.
    /// </summary>
    private int FindGlowSlot(Renderer target)
    {
        if (target == null)
        {
            return -1;
        }

        Material[] materials = target.sharedMaterials;
        if (glowMaterial != null)
        {
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == glowMaterial)
                {
                    return i;
                }
            }

            return -1;
        }

        return glowMaterialIndex < materials.Length ? glowMaterialIndex : -1;
    }

    private void OnEnable()
    {
        RailgunShot.Fired += OnShotFired;
        state = State.Extending;
        stateTime = 0f;
        progress = 0f;
        sawWaiting = false;
        fullFlashPlayed = false;
        fullFlashTime = -1f;
        cachedCamera = Camera.main;
        ApplyPose(0f, 0f, 0f);
        ApplyGlow(0f);
    }

    private void OnDisable()
    {
        RailgunShot.Fired -= OnShotFired;
        RestoreWeapon();

        // 무기가 꺼지는 등 도중에 비활성화되면 다시 켜졌을 때 남지 않도록 제거한다
        Destroy(gameObject);
    }

    private void OnShotFired(Character shooter)
    {
        if (shooter == null || shooter != owner)
        {
            return;
        }

        if (state == State.Closing || state == State.Recoil)
        {
            return;
        }

        SetState(State.Recoil);
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;
        stateTime += deltaTime;
        UpdateState();
        UpdatePose();
        UpdateEnergy(deltaTime);
    }

    private void UpdateState()
    {
        bool skillAlive = skill != null && skill.IsActive && skill.IsEnding == false;
        bool waiting = skillAlive && skill.isWaitingForRelease;
        if (waiting)
        {
            sawWaiting = true;
        }

        if (skillAlive && skill.Runtime != null && skill.Runtime.Cast != null)
        {
            progress = Module_RequireFullCharge.IsFullyCharged(skill) ? 1f : Mathf.Clamp01(skill.Runtime.Cast.ChargeProgress);
        }

        switch (state)
        {
            case State.Extending:
            case State.Charging:
                if (skillAlive == false)
                {
                    BeginClosing();
                    break;
                }

                if (state == State.Extending && stateTime >= extendTime)
                {
                    SetState(State.Charging);
                }

                if (sawWaiting && waiting == false)
                {
                    // 키를 뗐다: 다 모았으면 발사 대기, 아니면 닫는다
                    if (progress >= 1f)
                    {
                        SetState(State.Armed);
                    }
                    else
                    {
                        BeginClosing();
                    }
                }
                else if (sawWaiting == false && waiting == false && progress >= 1f)
                {
                    // 즉시 충전(충전 시간 100% 감소)으로 첫 프레임 전에 키 입력이 끝난 경우
                    SetState(State.Armed);
                }
                else if (sawWaiting == false && stateTime > 0.3f)
                {
                    BeginClosing();
                }
                break;

            case State.Armed:
                if (skillAlive == false || stateTime >= armedTimeout)
                {
                    BeginClosing();
                }
                break;

            case State.Recoil:
                if (stateTime >= recoilTime)
                {
                    BeginClosing();
                }
                break;

            case State.Closing:
                if (stateTime >= closeTime + retractTime)
                {
                    Destroy(gameObject);
                }
                break;
        }
    }

    private void SetState(State next)
    {
        state = next;
        stateTime = 0f;
    }

    private void BeginClosing()
    {
        // 현재 벌어진 정도에서 자연스럽게 닫히도록 시작 값을 기억한다
        closeFromSplit = CurrentSplit();
        closeFromBack = CurrentBack();
        SetState(State.Closing);
    }

    private float CurrentSplit()
    {
        if (state == State.Extending)
        {
            return 0f;
        }

        if (state == State.Charging)
        {
            return splitDistance * EaseOut(Mathf.Clamp01(stateTime / Mathf.Max(0.0001f, splitTime)));
        }

        if (state == State.Closing)
        {
            return closeFromSplit * (1f - EaseOut(Mathf.Clamp01(stateTime / Mathf.Max(0.0001f, closeTime))));
        }

        return splitDistance;
    }

    private float CurrentBack()
    {
        if (state == State.Extending)
        {
            return hiddenBack * (1f - EaseOut(Mathf.Clamp01(stateTime / Mathf.Max(0.0001f, extendTime))));
        }

        if (state == State.Closing)
        {
            float t = Mathf.Clamp01((stateTime - closeTime) / Mathf.Max(0.0001f, retractTime));
            return Mathf.Lerp(closeFromBack, hiddenBack, t * t);
        }

        return 0f;
    }

    private void UpdatePose()
    {
        float split = CurrentSplit();
        float back = CurrentBack();
        float recoil = 0f;

        if (state == State.Recoil)
        {
            // 순간적으로 뒤로 튕겼다가 감쇠하며 돌아온다
            float t = Mathf.Clamp01(stateTime / Mathf.Max(0.0001f, recoilTime));
            recoil = recoilDistance * Mathf.Exp(-6f * t) * Mathf.Cos(t * 9f);
        }

        ApplyPose(split, back, recoil);
    }

    private void ApplyPose(float split, float back, float recoil)
    {
        Vector3 offsetBack = Vector3.back * (back + recoil);
        if (leftHalf != null)
        {
            leftHalf.localPosition = leftBase + offsetBack + Vector3.left * split;
        }

        if (rightHalf != null)
        {
            rightHalf.localPosition = rightBase + offsetBack + Vector3.right * split;
        }
    }

    private void ApplyGlow(float intensity)
    {
        if (glowRenderers == null)
        {
            return;
        }

        Color color = glowColor * Mathf.Max(0.05f, intensity);
        color.a = 1f;
        glowBlock.SetColor(BaseColorId, color);
        for (int i = 0; i < glowRenderers.Length; i++)
        {
            Renderer target = glowRenderers[i];
            if (target == null || glowSlots[i] < 0)
            {
                continue;
            }

            target.SetPropertyBlock(glowBlock, glowSlots[i]);
        }
    }

    private void UpdateEnergy(float deltaTime)
    {
        float energy = GetEnergyLevel();
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 28f);
        ApplyGlow((0.3f + energy * 2.2f) * (progress >= 1f ? pulse : 1f));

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

        Vector3 focus = transform.TransformPoint(new Vector3(0f, 0f, focusForward));
        Quaternion billboard = Quaternion.LookRotation(cachedCamera.transform.forward, cachedCamera.transform.up);

        if (energy > 0.001f)
        {
            float glowSize = Mathf.Lerp(coreGlowMin, coreGlowMax, energy) * (progress >= 1f ? pulse : 1f);
            Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(focus, billboard, Vector3.one * glowSize), ModeGlow, Mathf.Clamp01(energy * 1.2f), 0f);
            Draw(MuzzleFlashMeshes.Star, Matrix4x4.TRS(focus, billboard * Quaternion.Euler(0f, 0f, Time.time * 240f), Vector3.one * glowSize * 0.55f), ModeStar, energy * 0.8f, 1f);
        }

        bool charging = state == State.Charging || state == State.Extending || state == State.Armed;
        UpdateInflow(deltaTime, focus, charging ? energy : 0f);
        UpdateArcs(deltaTime, charging ? energy : 0f);
        DrawFullChargeFlash(focus);
    }

    /// <summary>충전 중에는 진행률, 발사 후에는 빠르게 꺼지는 에너지 세기</summary>
    private float GetEnergyLevel()
    {
        switch (state)
        {
            case State.Extending:
            case State.Charging:
                return progress;
            case State.Armed:
                return 1f;
            case State.Recoil:
                return Mathf.Clamp01(1f - stateTime / 0.12f);
            default:
                return 0f;
        }
    }

    /// <summary>
    /// 총구 주변에서 중심으로 빨려 드는 빛 줄기. 충전이 진행될수록 많아진다.
    /// </summary>
    private void UpdateInflow(float deltaTime, Vector3 focus, float energy)
    {
        if (energy > 0f)
        {
            inflowAccumulator += inflowRate * (0.25f + energy) * deltaTime;
            while (inflowAccumulator >= 1f)
            {
                inflowAccumulator -= 1f;
                SpawnInflow(focus);
            }
        }

        for (int i = 0; i < MaxInflow; i++)
        {
            if (inflows[i].active == false)
            {
                continue;
            }

            inflows[i].age += deltaTime;
            float t = inflows[i].age / Mathf.Max(0.0001f, inflowLife);
            if (t >= 1f)
            {
                inflows[i].active = false;
                continue;
            }

            float ease = t * t;
            Vector3 head = Vector3.Lerp(inflows[i].start, focus, ease);
            Vector3 toFocus = focus - inflows[i].start;
            if (toFocus.sqrMagnitude < 0.0001f)
            {
                continue;
            }

            Vector3 direction = toFocus.normalized;
            float length = Mathf.Lerp(0.15f, 0.45f, t);
            DrawStreak(head, direction, length, 0.045f, Mathf.Sin(t * Mathf.PI));
        }
    }

    private void SpawnInflow(Vector3 focus)
    {
        for (int i = 0; i < MaxInflow; i++)
        {
            if (inflows[i].active)
            {
                continue;
            }

            Vector3 offset = Random.onUnitSphere * inflowRadius * Random.Range(0.6f, 1f);
            offset.y *= 0.5f;
            inflows[i].start = focus + offset;
            inflows[i].age = 0f;
            inflows[i].active = true;
            return;
        }
    }

    /// <summary>
    /// 갈라진 두 레일 사이를 잇는 지그재그 전기 아크. 짧은 간격으로 위치가 바뀌며 깜빡인다.
    /// </summary>
    private void UpdateArcs(float deltaTime, float energy)
    {
        float split = CurrentSplit();
        if (energy <= 0.05f || split < 0.03f)
        {
            arcCount = 0;
            return;
        }

        arcTimer -= deltaTime;
        if (arcTimer <= 0f)
        {
            arcTimer = arcInterval;
            arcCount = Mathf.Clamp(Mathf.RoundToInt(energy * MaxArcs), 1, MaxArcs);
            float gap = split + 0.005f;
            for (int i = 0; i < arcCount; i++)
            {
                float z = Random.Range(railBack, railFront);
                float jitterZ = Random.Range(-0.08f, 0.08f);
                arcs[i].a = new Vector3(-gap, Random.Range(-0.04f, 0.04f), z);
                arcs[i].b = new Vector3(gap, Random.Range(-0.04f, 0.04f), z + jitterZ);
                arcs[i].mid = new Vector3(Random.Range(-gap * 0.3f, gap * 0.3f), Random.Range(-0.08f, 0.08f), z + Random.Range(-0.1f, 0.1f));
            }
        }

        for (int i = 0; i < arcCount; i++)
        {
            Vector3 a = transform.TransformPoint(arcs[i].a);
            Vector3 mid = transform.TransformPoint(arcs[i].mid);
            Vector3 b = transform.TransformPoint(arcs[i].b);
            DrawSegment(a, mid, 0.03f, energy);
            DrawSegment(mid, b, 0.03f, energy);
        }
    }

    private void DrawFullChargeFlash(Vector3 focus)
    {
        if (progress >= 1f && fullFlashPlayed == false && (state == State.Charging || state == State.Armed))
        {
            fullFlashPlayed = true;
            fullFlashTime = 0f;
        }

        if (fullFlashTime < 0f)
        {
            return;
        }

        fullFlashTime += Time.deltaTime;
        float t = fullFlashTime / 0.3f;
        if (t >= 1f)
        {
            fullFlashTime = -1f;
            return;
        }

        // 총열 앞을 향한 고리가 퍼지며 "완충" 신호를 준다
        Quaternion facing = Quaternion.LookRotation(transform.forward, Vector3.up);
        float ease = EaseOut(t);
        Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(focus, facing, Vector3.one * Mathf.Lerp(0.3f, 1.8f, ease)), ModeRing, 1f - t, 2f);
    }

    private void DrawSegment(Vector3 from, Vector3 to, float width, float alpha)
    {
        Vector3 delta = to - from;
        float length = delta.magnitude;
        if (length < 0.0001f)
        {
            return;
        }

        DrawStreak(to, delta / length, length, width, alpha);
    }

    /// <summary>
    /// 머리(head)에서 진행 방향 반대로 length만큼 늘어난 빛 줄기. UV.y 0 = 꼬리, 1 = 머리
    /// </summary>
    private void DrawStreak(Vector3 head, Vector3 direction, float length, float width, float alpha)
    {
        Vector3 facing = Vector3.ProjectOnPlane(-cachedCamera.transform.forward, direction);
        if (facing.sqrMagnitude < 0.0001f)
        {
            return;
        }

        Quaternion rotation = Quaternion.LookRotation(-facing.normalized, direction);
        Vector3 center = head - direction * length * 0.5f;
        Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(center, rotation, new Vector3(width, length, 1f)), ModeSpark, alpha, 0f);
    }

    private void Draw(Mesh mesh, Matrix4x4 matrix, float mode, float alpha, float seed)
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

    private static float EaseOut(float t)
    {
        return 1f - (1f - t) * (1f - t);
    }
}
