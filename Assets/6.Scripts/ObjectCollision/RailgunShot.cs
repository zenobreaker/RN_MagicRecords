using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 레일건 탄환. 매우 빠르게 직선으로 날아가며, 지나간 궤도를 따라 소닉붐(충격파 고리)이 연달아 터진다.
/// 궤도 주변 충격파 반경 안의 적은 모두 한 번씩 큰 피해를 받는다 (관통).
/// 사거리 끝에 도달하면 멈추고, 궤적과 고리가 사라진 뒤 풀로 돌아간다.
/// </summary>
public class RailgunShot : BaseProjectile
{
    private const int MaxRings = 40;
    private const int MaxHitFlashes = 16;
    private const float ModePetal = 0f;
    private const float ModeStar = 1f;
    private const float ModeGlow = 2f;
    private const float ModeSpark = 3f;
    private const float ModeRing = 4f;

    /// <summary>발사 순간 알림. 시전자의 레일건 총열이 반동 연출을 시작한다.</summary>
    public static event Action<Character> Fired;

    [Header("Flight")]
    [SerializeField] private float speed = 150f;
    [SerializeField] private float range = 24f;
    [Tooltip("이 레이어에 막히면 멈춘다. 비워 두면 모든 것을 관통한다")]
    [SerializeField] private LayerMask obstacleLayer = 0;
    [SerializeField] private float obstacleRadius = 0.2f;

    [Header("Damage")]
    [SerializeField] private LayerMask hitLayer = (1 << 3) | (1 << 8);
    [Tooltip("궤도 주변 충격파 피해 반경 (파괴광선 beamRadius 1.5의 130%)")]
    [SerializeField] private float boomRadius = 1.95f;
    [SerializeField] private float damageMultiplier = 1f;

    [Header("Visual")]
    [SerializeField] private Material effectMaterial;
    [SerializeField, ColorUsage(true, true)] private Color coreColor = new Color(1.5f, 1.7f, 1.9f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color tintColor = new Color(0.4f, 1.2f, 2.0f, 1f);
    [SerializeField] private float trailWidth = 0.32f;
    [SerializeField] private float trailGlowWidth = 2.4f;
    [SerializeField] private float trailFadeTime = 0.45f;
    [SerializeField] private float headGlowSize = 2.0f;
    [Tooltip("탄두 뒤로 생기는 원뿔 충격파 (MuzzleFlash_Petals 메시를 뒤로 향하게 그림)")]
    [SerializeField] private Mesh coneMesh;
    [SerializeField] private Vector3 coneScale = new Vector3(1.8f, 1.8f, 3.0f);

    [Header("Sonic Boom Rings")]
    [SerializeField] private float ringSpacing = 1.4f;
    [SerializeField] private float ringLife = 0.4f;
    [SerializeField] private float ringStartSize = 1.6f;
    [SerializeField] private float ringEndSize = 5.2f;
    [SerializeField] private float muzzleRingSize = 5.5f;

    [Header("Hit")]
    [SerializeField] private float hitFlashLife = 0.16f;
    [SerializeField] private float hitFlashSize = 1.8f;

    private struct Ring
    {
        public Vector3 position;
        public float age;
        public float size;
        public bool active;
    }

    private struct HitFlash
    {
        public Vector3 position;
        public float age;
        public bool active;
    }

    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
    private static readonly int ModeId = Shader.PropertyToID("_Mode");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static MaterialPropertyBlock block;

    private readonly Ring[] rings = new Ring[MaxRings];
    private readonly HitFlash[] hitFlashes = new HitFlash[MaxHitFlashes];
    private readonly HashSet<GameObject> hitTargets = new HashSet<GameObject>();
    private readonly Collider[] overlapBuffer = new Collider[64];
    private Camera cachedCamera;
    private Vector3 origin;
    private Vector3 direction;
    private float traveled;
    private float maxDistance;
    private float nextRingDistance;
    private float stoppedTime;
    private bool flying;
    private bool notifiedFire;
    private int nextRing;
    private int nextFlash;
    private float residualInterval;
    private float residualTickMultiplier;
    private int residualTicks;
    private int remainingResidualTicks;
    private float residualTimer;
    private float shotMultiplier = 1f;

    /// <summary>궤적 잔류 피해와 단발 집중 피해는 같은 추가 피해량을 사용합니다.</summary>
    public void ConfigureCurrent(float interval, int ticks, float tickMultiplier, bool overload)
    {
        shotMultiplier = overload ? 1f + Mathf.Max(0, ticks) * tickMultiplier : 1f;
        residualTicks = overload ? 0 : Mathf.Max(0, ticks);
        residualInterval = Mathf.Max(0.05f, interval);
        residualTickMultiplier = Mathf.Max(0f, tickMultiplier);
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (block == null)
        {
            block = new MaterialPropertyBlock();
        }

        origin = transform.position;
        direction = transform.forward;
        direction.y = 0f;
        direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
        traveled = 0f;
        maxDistance = range;
        nextRingDistance = ringSpacing;
        stoppedTime = 0f;
        flying = true;
        notifiedFire = false;
        remainingResidualTicks = residualTicks;
        residualTimer = residualInterval;
        nextRing = 0;
        nextFlash = 0;
        hitTargets.Clear();
        cachedCamera = Camera.main;

        for (int i = 0; i < MaxRings; i++)
        {
            rings[i].active = false;
        }

        for (int i = 0; i < MaxHitFlashes; i++)
        {
            hitFlashes[i].active = false;
        }

    }

    protected override void OnDisable()
    {
        base.OnDisable();
        hitTargets.Clear();
        residualTicks = 0;
        remainingResidualTicks = 0;
        shotMultiplier = 1f;
        ObjectPooler.ReturnToPool(gameObject);
    }

    protected override void Update()
    {
        base.Update();
        if (isActiveAndEnabled == false)
        {
            return;
        }

        float deltaTime = Time.deltaTime;

        if (notifiedFire == false)
        {
            // SetDamageInfo가 끝난 뒤 첫 프레임에 시전자 정보가 확정된다.
            // 캐릭터마다 총구 높이·거리가 다르므로 실제 총구 위치에서 출발한다
            notifiedFire = true;
            SnapToMuzzle();
            AddRing(origin, muzzleRingSize);
            Fired?.Invoke(owner);
        }

        if (flying)
        {
            Fly(deltaTime);
        }
        else
        {
            stoppedTime += deltaTime;
            residualTimer -= deltaTime;
            while (remainingResidualTicks > 0 && residualTimer <= 0f)
            {
                residualTimer += residualInterval;
                remainingResidualTicks--;
                hitTargets.Clear();
                DamageAlong(origin, origin + direction * traveled, residualTickMultiplier);
                AddRing(origin + direction * traveled * 0.5f, ringEndSize);
            }
            if (remainingResidualTicks == 0 && stoppedTime >= Mathf.Max(trailFadeTime, ringLife))
            {
                gameObject.SetActive(false);
                return;
            }
        }

        DrawEffects(deltaTime);
    }

    private void SnapToMuzzle()
    {
        if (owner == null || owner.TryGetComponent<WeaponComponent>(out var weaponComponent) == false)
        {
            return;
        }

        IAttackOriginProvider originProvider = weaponComponent.GetCurrentWeapon() as IAttackOriginProvider;
        if (originProvider == null)
        {
            return;
        }

        var origins = originProvider.GetAttackOrigins();
        if (origins == null || origins.Count == 0 || origins[0] == null)
        {
            return;
        }

        origin = origins[0].position;
        transform.position = origin;
    }

    private void Fly(float deltaTime)
    {
        float step = speed * deltaTime;
        float remaining = maxDistance - traveled;
        bool reachedEnd = false;
        if (step >= remaining)
        {
            step = Mathf.Max(0f, remaining);
            reachedEnd = true;
        }

        Vector3 from = origin + direction * traveled;

        if (obstacleLayer.value != 0 && step > 0f)
        {
            if (Physics.SphereCast(from, obstacleRadius, direction, out RaycastHit obstacle, step, obstacleLayer, QueryTriggerInteraction.Ignore))
            {
                step = obstacle.distance;
                maxDistance = traveled + step;
                reachedEnd = true;
            }
        }

        Vector3 to = from + direction * step;
        DamageAlong(from, to);

        // 지나간 구간마다 충격파 고리를 남긴다
        float newTraveled = traveled + step;
        while (nextRingDistance <= newTraveled)
        {
            AddRing(origin + direction * nextRingDistance, ringEndSize);
            nextRingDistance += ringSpacing;
        }

        traveled = newTraveled;
        transform.position = to;

        if (reachedEnd)
        {
            flying = false;
            stoppedTime = 0f;
            AddRing(to, ringEndSize * 1.2f);
        }
    }

    /// <summary>
    /// from~to 구간을 충격파 반경의 캡슐로 검사해 처음 닿은 적에게만 피해를 준다.
    /// </summary>
    private void DamageAlong(Vector3 from, Vector3 to, float multiplier = -1f)
    {
        int count = Physics.OverlapCapsuleNonAlloc(from, to, boomRadius, overlapBuffer, hitLayer, QueryTriggerInteraction.UseGlobal);
        for (int i = 0; i < count; i++)
        {
            Collider hit = overlapBuffer[i];
            if (hit == null)
            {
                continue;
            }

            Component damagable = hit.GetComponentInParent<IDamagable>() as Component;
            if (damagable == null)
            {
                continue;
            }

            GameObject target = damagable.gameObject;
            if (hitTargets.Contains(target))
            {
                continue;
            }
            if (ownerObject != null && target == ownerObject)
            {
                continue;
            }
            if (IsFriendlyFire(target))
            {
                continue;
            }

            hitTargets.Add(target);
            Vector3 hitPoint = hit.bounds.center;
            DealDamage(target, hitPoint, damageMultiplier * (multiplier < 0f ? shotMultiplier : multiplier));
            AddHitFlash(hitPoint);
        }
    }

    private void AddRing(Vector3 position, float size)
    {
        rings[nextRing].position = position;
        rings[nextRing].age = 0f;
        rings[nextRing].size = size;
        rings[nextRing].active = true;
        nextRing = (nextRing + 1) % MaxRings;
    }

    private void AddHitFlash(Vector3 position)
    {
        hitFlashes[nextFlash].position = position;
        hitFlashes[nextFlash].age = 0f;
        hitFlashes[nextFlash].active = true;
        nextFlash = (nextFlash + 1) % MaxHitFlashes;
    }

    private void DrawEffects(float deltaTime)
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

        Transform cameraTransform = cachedCamera.transform;
        Quaternion billboard = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);
        Vector3 head = origin + direction * traveled;

        // 궤적: 총구에서 탄두까지 이어지는 빛줄기. 멈춘 뒤에는 가늘어지며 사라진다
        bool showCurrent = remainingResidualTicks > 0;
        float trailAlpha = flying || showCurrent ? 1f : Mathf.Clamp01(1f - stoppedTime / Mathf.Max(0.0001f, trailFadeTime));
        float thin = flying || showCurrent ? 1f : Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(stoppedTime / Mathf.Max(0.0001f, trailFadeTime)));
        if (traveled > 0.01f && trailAlpha > 0f)
        {
            DrawStreak(head, traveled, trailGlowWidth * thin, ModeSpark, trailAlpha * 0.45f, cameraTransform);
            DrawStreak(head, traveled, trailWidth * thin, ModeSpark, trailAlpha, cameraTransform);
        }

        if (flying)
        {
            Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(head, billboard, Vector3.one * headGlowSize), ModeGlow, 1f, 0f);
            Draw(MuzzleFlashMeshes.Star, Matrix4x4.TRS(head, billboard * Quaternion.Euler(0f, 0f, Time.time * 720f), Vector3.one * headGlowSize * 0.6f), ModeStar, 1f, 0f);
            if (coneMesh != null)
            {
                // 탄두 뒤로 퍼지는 원뿔 충격파 (메시의 +Z가 꼬리 방향)
                Quaternion coneRotation = Quaternion.LookRotation(-direction, Vector3.up) * Quaternion.Euler(0f, 0f, Time.time * 900f);
                Draw(coneMesh, Matrix4x4.TRS(head, coneRotation, coneScale), ModePetal, 0.8f, 0f);
            }
        }

        Quaternion ringRotation = Quaternion.LookRotation(direction, Vector3.up);
        for (int i = 0; i < MaxRings; i++)
        {
            if (rings[i].active == false)
            {
                continue;
            }

            rings[i].age += deltaTime;
            float t = rings[i].age / Mathf.Max(0.0001f, ringLife);
            if (t >= 1f)
            {
                rings[i].active = false;
                continue;
            }

            float ease = 1f - (1f - t) * (1f - t);
            float size = Mathf.Lerp(ringStartSize, rings[i].size, ease);
            Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(rings[i].position, ringRotation, Vector3.one * size), ModeRing, 1f - t, i);
        }

        for (int i = 0; i < MaxHitFlashes; i++)
        {
            if (hitFlashes[i].active == false)
            {
                continue;
            }

            hitFlashes[i].age += deltaTime;
            float t = hitFlashes[i].age / Mathf.Max(0.0001f, hitFlashLife);
            if (t >= 1f)
            {
                hitFlashes[i].active = false;
                continue;
            }

            float alpha = (1f - t) * (1f - t);
            Vector3 position = hitFlashes[i].position;
            Draw(MuzzleFlashMeshes.Star, Matrix4x4.TRS(position, billboard * Quaternion.Euler(0f, 0f, i * 41f), Vector3.one * hitFlashSize * (1f - t * 0.3f)), ModeStar, alpha, i);
            Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(position, billboard, Vector3.one * hitFlashSize * 1.4f), ModeGlow, alpha, i);
        }
    }

    /// <summary>
    /// 탄두(head)에서 뒤로 length만큼 늘어난 카메라를 향한 띠. UV.y 0 = 꼬리, 1 = 머리
    /// </summary>
    private void DrawStreak(Vector3 head, float length, float width, float mode, float alpha, Transform cameraTransform)
    {
        Vector3 facing = Vector3.ProjectOnPlane(-cameraTransform.forward, direction);
        if (facing.sqrMagnitude < 0.0001f)
        {
            return;
        }

        Quaternion rotation = Quaternion.LookRotation(-facing.normalized, direction);
        Vector3 center = head - direction * length * 0.5f;
        Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(center, rotation, new Vector3(width, length, 1f)), mode, alpha, 0f);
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

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.9f, 1f, 0.6f);
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * range);
    }
#endif
}
