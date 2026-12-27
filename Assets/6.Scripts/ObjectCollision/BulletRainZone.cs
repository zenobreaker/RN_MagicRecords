using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 불릿레인 낙하 지역. 지정 좌표의 원형 범위에 하늘에서 탄환이 무작위로 쏟아지고, 땅에 닿으면 착탄 이펙트가 터진다.
/// 탄환과 착탄은 연출만 담당하며 피해를 주지 않는다. 피해는 유지되는 동안 범위 안의 적에게 일정 간격으로 준다.
/// Module_SpawnObject가 SetDamageInfo / SetTargetPosition / SetLifeTime을 호출하며,
/// 설치 후에는 시전자의 행동과 독립적으로 수명이 끝날 때까지 유지된다.
/// </summary>
public class BulletRainZone
    : BaseProjectile
    , ITargetableEffect
    , ILifetimeSetup
{
    private const int MaxBullets = 48;
    private const int MaxImpacts = 48;
    private const int SparksPerImpact = 3;
    private const float ModeStar = 1f;
    private const float ModeGlow = 2f;
    private const float ModeSpark = 3f;
    private const float ModeRing = 4f;

    [Header("Area")]
    [SerializeField] private float radius = 3.5f;
    private float radiusMultiplier = 1f;
    [Tooltip("SetLifeTime이 호출되지 않았을 때의 유지 시간")]
    [SerializeField] private float defaultDuration = 3f;
    [SerializeField] private LayerMask groundLayer = (1 << 0) | (1 << 7);
    [SerializeField] private BulletRainTargetMarker areaMarker;
    [SerializeField] private float markerFadeTime = 0.3f;
    [Tooltip("마지막 착탄 연출이 끝난 뒤 풀로 돌아가기 전 여유 시간")]
    [SerializeField] private float selfDisableGrace = 0.3f;

    [Header("Damage")]
    [SerializeField] private LayerMask hitLayer = (1 << 3) | (1 << 8);
    [Tooltip("첫 탄환이 땅에 닿을 즈음부터 피해를 준다")]
    [SerializeField] private float firstTickDelay = 0.25f;
    [SerializeField] private float tickInterval = 0.3f;
    [Tooltip("피해 1회 배율 (스킬 데미지 x 이 값)")]
    [SerializeField] private float tickDamageMultiplier = 0.3f;
    [SerializeField] private float heightBelow = 1.5f;
    [SerializeField] private float heightAbove = 4f;

    [Header("Rain")]
    [SerializeField] private Material effectMaterial;
    [SerializeField, ColorUsage(true, true)] private Color coreColor = new Color(1.6f, 1.5f, 1.3f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color tintColor = new Color(1.7f, 0.85f, 0.3f, 1f);
    [SerializeField] private float bulletsPerSecond = 26f;
    [SerializeField] private float fallHeight = 9f;
    [SerializeField] private float fallSpeed = 42f;
    [Tooltip("하늘에서 비스듬히 떨어지는 수평 거리")]
    [SerializeField] private float slant = 1.6f;
    [SerializeField] private float bulletLength = 1.8f;
    [SerializeField] private float bulletWidth = 0.13f;
    [SerializeField] private float bulletGlowSize = 0.45f;

    [Header("Impact")]
    [SerializeField] private float impactDuration = 0.28f;
    [SerializeField] private float impactRingSize = 1.7f;
    [SerializeField] private float impactFlashSize = 1.1f;
    [SerializeField] private float impactGlowSize = 1.8f;
    [SerializeField] private float sparkSpeed = 7f;
    [SerializeField] private float sparkGravity = 22f;
    [SerializeField] private float sparkLength = 0.35f;
    [SerializeField] private float sparkWidth = 0.06f;

    [Header("Feedback")]
    [SerializeField] private string impactSoundName = "Gun_04";
    [SerializeField] private float impactSoundInterval = 0.2f;
    [Tooltip("일반 상태의 틱 피해마다 약한 진동을 재생한다")]
    [SerializeField] private bool shakeOnTick = false;
    [Tooltip("응집된 마나로 한 발이 되었을 때 착탄 순간의 카메라 셰이크")]
    [SerializeField] private SO_CameraShakePreset concentratedShake;

    private struct FallingBullet
    {
        public Vector3 start;
        public Vector3 end;
        public float time;
        public float duration;
        public bool active;
    }

    private struct Impact
    {
        public Vector3 position;
        public float age;
        public float seed;
        public bool active;
        public Vector3 spark0;
        public Vector3 spark1;
        public Vector3 spark2;
    }

    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
    private static readonly int ModeId = Shader.PropertyToID("_Mode");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static MaterialPropertyBlock block;

    private readonly FallingBullet[] bullets = new FallingBullet[MaxBullets];
    private readonly Impact[] impacts = new Impact[MaxImpacts];
    private readonly HashSet<GameObject> hitThisTick = new HashSet<GameObject>();
    private readonly Collider[] overlapBuffer = new Collider[128];
    private Camera cachedCamera;
    private Vector3 slantDirection;
    private float duration;
    private float lifeTimeOverride = -1f;
    private float elapsed;
    private float spawnAccumulator;
    private float tickTimer;
    private float soundTimer;
    private int nextImpact;
    private bool followTarget;
    private Character trackedTarget;
    private bool concentrated;
    private float warningDuration;
    private bool concentratedFired;
    private bool concentratedHit;

    public void ConfigureTracking()
    {
        followTarget = true;
    }

    public void ConfigureConcentrated(float warningTime)
    {
        concentrated = true;
        warningDuration = Mathf.Max(0.1f, warningTime);
    }

    public float Radius
    {
        get
        {
            return radius * radiusMultiplier;
        }
    }

    /// <summary>이번 시전의 탄환 소모량에 따른 반경 배율을 설정한다.</summary>
    public void SetRadiusMultiplier(float multiplier)
    {
        radiusMultiplier = Mathf.Max(1f, multiplier);
    }

    /// <summary>연속 틱마다 화면이 흔들리지 않도록 공용 타격 진동을 끕니다. 응집 착탄은 전용 셰이크를 사용합니다.</summary>
    public override void SetDamageInfo(Character attacker, DamageData damageData, bool bExtraCrit = false, float multiplier = 1.0f)
    {
        base.SetDamageInfo(attacker, damageData, bExtraCrit, multiplier);
        if (cachedDamageData != null)
        {
            cachedDamageData.hitData.DisableHitShake = true;
        }
    }

    public void SetTargetPosition(Vector3 targetPosition)
    {
        transform.position = SnapToGround(targetPosition);
        transform.rotation = Quaternion.identity;

        // 풀 없이 생성되어 이미 활성화된 경우에도 범위 표식을 새 위치로 옮긴다
        if (isActiveAndEnabled && areaMarker != null)
        {
            areaMarker.SetPosition(transform.position);
        }
    }

    public void SetLifeTime(float time)
    {
        if (time > 0f)
        {
            lifeTimeOverride = time;
            if (isActiveAndEnabled)
            {
                duration = time;
            }
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (block == null)
        {
            block = new MaterialPropertyBlock();
        }

        duration = lifeTimeOverride > 0f ? lifeTimeOverride : defaultDuration;
        elapsed = 0f;
        spawnAccumulator = 0f;
        tickTimer = firstTickDelay;
        soundTimer = 0f;
        nextImpact = 0;
        cachedCamera = Camera.main;
        concentratedFired = false;
        concentratedHit = false;
        if (followTarget)
        {
            FindTrackingTarget();
        }

        float angle = Random.Range(0f, Mathf.PI * 2f);
        slantDirection = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

        for (int i = 0; i < MaxBullets; i++)
        {
            bullets[i].active = false;
        }

        for (int i = 0; i < MaxImpacts; i++)
        {
            impacts[i].active = false;
        }

        if (areaMarker != null)
        {
            areaMarker.Show(transform.position, Radius);
        }
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        radiusMultiplier = 1f;

        lifeTimeOverride = -1f;
        followTarget = false;
        trackedTarget = null;
        concentrated = false;
        hitThisTick.Clear();
        if (areaMarker != null)
        {
            areaMarker.Hide();
        }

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
        elapsed += deltaTime;
        if (followTarget && trackedTarget != null && trackedTarget.gameObject.activeInHierarchy &&
            trackedTarget.GetComponent<HealthPointComponent>().SafeInvoke(health => health.Dead) == false)
        {
            SetTargetPosition(trackedTarget.transform.position);
        }

        float endTime = concentrated ? warningDuration + GetFallTime() + impactDuration : duration + selfDisableGrace;

        UpdateMarker();
        if (concentrated)
        {
            UpdateConcentrated();
        }
        else
        {
            SpawnBullets(deltaTime);
            UpdateDamage(deltaTime);
        }

        if (elapsed >= endTime)
        {
            gameObject.SetActive(false);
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

        UpdateBullets(deltaTime);
        UpdateImpacts(deltaTime);
    }

    private void UpdateMarker()
    {
        if (areaMarker == null)
        {
            return;
        }

        float remaining = Mathf.Max(0f, (concentrated ? warningDuration + GetFallTime() : duration) - elapsed);
        areaMarker.Fade = markerFadeTime > 0f ? Mathf.Clamp01(remaining / markerFadeTime) : 1f;
    }

    /// <summary>
    /// 마지막 탄환이 유지 시간 안에 땅에 닿도록, 낙하 시간만큼 일찍 생성을 멈춘다.
    /// </summary>
    private void SpawnBullets(float deltaTime)
    {
        float fallTime = GetFallTime();
        if (elapsed > duration - fallTime)
        {
            return;
        }

        spawnAccumulator += bulletsPerSecond * deltaTime;
        while (spawnAccumulator >= 1f)
        {
            spawnAccumulator -= 1f;
            SpawnBullet(fallTime);
        }
    }

    private void SpawnBullet(float fallTime)
    {
        for (int i = 0; i < MaxBullets; i++)
        {
            if (bullets[i].active)
            {
                continue;
            }

            // 범위 원 안에 고르게 떨어진다
            Vector2 random = Random.insideUnitCircle * Radius;
            Vector3 ground = SnapToGround(transform.position + new Vector3(random.x, 0f, random.y));
            Vector3 offset = slantDirection * slant + Random.insideUnitSphere * 0.3f;

            bullets[i].end = ground;
            bullets[i].start = ground + Vector3.up * fallHeight - new Vector3(offset.x, 0f, offset.z);
            bullets[i].time = 0f;
            bullets[i].duration = fallTime * Random.Range(0.9f, 1.1f);
            bullets[i].active = true;
            return;
        }
    }

    private float GetFallTime()
    {
        return Mathf.Max(0.05f, fallHeight / Mathf.Max(1f, fallSpeed));
    }

    private void UpdateBullets(float deltaTime)
    {
        Vector3 cameraForward = cachedCamera.transform.forward;
        Quaternion billboard = Quaternion.LookRotation(cameraForward, cachedCamera.transform.up);

        for (int i = 0; i < MaxBullets; i++)
        {
            if (bullets[i].active == false)
            {
                continue;
            }

            bullets[i].time += deltaTime;
            float t = bullets[i].time / Mathf.Max(0.0001f, bullets[i].duration);
            if (t >= 1f)
            {
                bullets[i].active = false;
                if (concentrated == false)
                {
                    AddImpact(bullets[i].end);
                }
                continue;
            }

            Vector3 path = bullets[i].end - bullets[i].start;
            Vector3 head = bullets[i].start + path * t;
            Vector3 direction = path.normalized;

            // 진행 방향으로 늘어난 쿼드를 카메라 쪽으로 세운다. UV.y 0 = 꼬리, 1 = 머리
            Vector3 facing = Vector3.ProjectOnPlane(-cameraForward, direction);
            if (facing.sqrMagnitude < 0.0001f)
            {
                continue;
            }

            Quaternion rotation = Quaternion.LookRotation(-facing.normalized, direction);
            Vector3 center = head - direction * bulletLength * 0.5f;
            float size = concentrated ? 8f : 1f;
            Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(center, rotation, new Vector3(bulletWidth * size, bulletLength, 1f)), ModeSpark, 1f, i);
            Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(head, billboard, Vector3.one * bulletGlowSize * size), ModeGlow, 0.8f, i);
        }
    }

    private void AddImpact(Vector3 position)
    {
        int index = nextImpact;
        nextImpact = (nextImpact + 1) % MaxImpacts;

        impacts[index].position = position;
        impacts[index].age = 0f;
        impacts[index].seed = Random.Range(0f, 100f);
        impacts[index].active = true;
        impacts[index].spark0 = RandomSparkVelocity();
        impacts[index].spark1 = RandomSparkVelocity();
        impacts[index].spark2 = RandomSparkVelocity();

        if (soundTimer <= 0f && string.IsNullOrEmpty(impactSoundName) == false)
        {
            soundTimer = impactSoundInterval;
            SoundManager.Instance.SafeInvoke(manager => manager.PlaySFX(impactSoundName));
        }
    }

    private Vector3 RandomSparkVelocity()
    {
        Vector2 flat = Random.insideUnitCircle.normalized * Random.Range(0.4f, 1f);
        return new Vector3(flat.x, Random.Range(0.8f, 1.4f), flat.y) * sparkSpeed;
    }

    private void UpdateImpacts(float deltaTime)
    {
        soundTimer -= deltaTime;

        Transform cameraTransform = cachedCamera.transform;
        Quaternion billboard = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);
        Quaternion flat = Quaternion.Euler(90f, 0f, 0f);

        for (int i = 0; i < MaxImpacts; i++)
        {
            if (impacts[i].active == false)
            {
                continue;
            }

            impacts[i].age += deltaTime;
            float progress = impacts[i].age / Mathf.Max(0.0001f, impactDuration);
            if (progress >= 1f)
            {
                impacts[i].active = false;
                continue;
            }

            Vector3 position = impacts[i].position + Vector3.up * 0.05f;
            float alpha = 1f - progress;
            float ease = 1f - (1f - progress) * (1f - progress);

            // 바닥에 눕힌 충격파 고리
            float ringScale = (concentrated ? Radius * 2f : impactRingSize) * Mathf.Lerp(0.25f, 1f, ease);
            Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(position, flat, Vector3.one * ringScale), ModeRing, alpha, impacts[i].seed);

            // 짧은 섬광 (앞 40% 구간)
            float flashProgress = Mathf.Clamp01(progress / 0.4f);
            if (flashProgress < 1f)
            {
                float flashAlpha = (1f - flashProgress) * (1f - flashProgress);
                Quaternion starRotation = billboard * Quaternion.Euler(0f, 0f, impacts[i].seed * 37f);
                Vector3 flashPosition = position + Vector3.up * 0.25f;
                Draw(MuzzleFlashMeshes.Star, Matrix4x4.TRS(flashPosition, starRotation, Vector3.one * impactFlashSize * (1f - flashProgress * 0.4f)), ModeStar, flashAlpha, impacts[i].seed);
                Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(flashPosition, billboard, Vector3.one * impactGlowSize), ModeGlow, flashAlpha, impacts[i].seed);
            }

            DrawSpark(position, impacts[i].spark0, impacts[i].age, alpha);
            DrawSpark(position, impacts[i].spark1, impacts[i].age, alpha);
            DrawSpark(position, impacts[i].spark2, impacts[i].age, alpha);
        }
    }

    /// <summary>
    /// 착탄 지점에서 튀어 오르는 불티. 중력을 받아 포물선으로 떨어진다.
    /// </summary>
    private void DrawSpark(Vector3 origin, Vector3 initialVelocity, float age, float alpha)
    {
        Vector3 gravity = Vector3.down * sparkGravity;
        Vector3 position = origin + initialVelocity * age + 0.5f * gravity * age * age;
        Vector3 velocity = initialVelocity + gravity * age;
        float speed = velocity.magnitude;
        if (speed < 0.001f)
        {
            return;
        }

        Vector3 up = velocity / speed;
        Vector3 facing = Vector3.ProjectOnPlane(-cachedCamera.transform.forward, up);
        if (facing.sqrMagnitude < 0.0001f)
        {
            return;
        }

        Quaternion rotation = Quaternion.LookRotation(-facing.normalized, up);
        Vector3 center = position - up * sparkLength * 0.5f;
        Draw(MuzzleFlashMeshes.Quad, Matrix4x4.TRS(center, rotation, new Vector3(sparkWidth, sparkLength, 1f)), ModeSpark, alpha, 0f);
    }

    private void UpdateDamage(float deltaTime)
    {
        bool hitAny = false;
        // 프레임 속도와 관계없이 응집된 마나와 동일한 총 타격 횟수를 사용합니다.
        while (tickTimer <= Mathf.Min(elapsed, duration) + 0.0001f)
        {
            tickTimer += Mathf.Max(0.05f, tickInterval);
            hitAny |= CheckHit();
        }
        if (hitAny && shakeOnTick && MovableCameraShaker.Instance != null)
        {
            MovableCameraShaker.Instance.PlayHitImpulse(false);
        }
    }

    /// <summary>
    /// 원기둥 범위 안의 적에게 피해를 준다. 콜라이더가 여러 개인 대상도 피해 대상 기준으로 틱당 한 번만 맞는다.
    /// </summary>
    private bool CheckHit(float multiplier = 1f)
    {
        Vector3 center = transform.position;
        Vector3 sphereCenter = center + Vector3.up * ((heightAbove - heightBelow) * 0.5f);
        float sphereRadius = Mathf.Sqrt(Radius * Radius + Mathf.Pow((heightAbove + heightBelow) * 0.5f, 2f));
        int count = Physics.OverlapSphereNonAlloc(sphereCenter, sphereRadius, overlapBuffer, hitLayer, QueryTriggerInteraction.UseGlobal);
        hitThisTick.Clear();
        bool hitAny = false;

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
            if (hitThisTick.Add(target) == false)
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

            // ClosestPoint는 볼록하지 않은 MeshCollider에서 오류를 내므로 바운드 기준으로 판정한다
            Vector3 closest = hit.bounds.ClosestPoint(center);
            Vector3 flat = closest - center;
            float height = flat.y;
            flat.y = 0f;
            if (flat.sqrMagnitude > Radius * Radius)
            {
                continue;
            }
            if (height < -heightBelow || hit.bounds.min.y > center.y + heightAbove)
            {
                continue;
            }

            DealDamage(target, hit.bounds.center, tickDamageMultiplier * multiplier);
            hitAny = true;
        }

        return hitAny;
    }

    /// <summary>조준 범위에서 가장 가까운 적을 한 번 지정하며 대상 소멸 후에는 마지막 위치를 유지합니다.</summary>
    private void FindTrackingTarget()
    {
        int count = Physics.OverlapSphereNonAlloc(transform.position, Radius, overlapBuffer, hitLayer);
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Character target = overlapBuffer[i].GetComponentInParent<Character>();
            if (target == null || IsFriendlyFire(target.gameObject) ||
                target.GetComponent<HealthPointComponent>().SafeInvoke(health => health.Dead))
            {
                continue;
            }
            float distance = (target.transform.position - transform.position).sqrMagnitude;
            if (distance < nearest)
            {
                nearest = distance;
                trackedTarget = target;
            }
        }
    }

    /// <summary>예고 후 한 발만 낙하시키고 원래 지속시간의 모든 타격을 한 번에 합산합니다.</summary>
    private void UpdateConcentrated()
    {
        if (elapsed >= warningDuration && concentratedFired == false)
        {
            concentratedFired = true;
            bullets[0].start = transform.position + Vector3.up * fallHeight;
            bullets[0].end = transform.position;
            bullets[0].duration = GetFallTime();
            bullets[0].time = Mathf.Max(0f, elapsed - warningDuration);
            bullets[0].active = true;
        }
        if (elapsed >= warningDuration + GetFallTime() && concentratedHit == false)
        {
            concentratedHit = true;
            int ticks = duration < firstTickDelay ? 0 :
                Mathf.FloorToInt((duration - firstTickDelay) / Mathf.Max(0.05f, tickInterval) + 0.0001f) + 1;
            CheckHit(ticks);
            AddImpact(transform.position);
            MovableCameraShaker.Instance.SafeInvoke(shaker => shaker.PlayPreset(concentratedShake));
        }
    }

    private Vector3 SnapToGround(Vector3 position)
    {
        Vector3 rayOrigin = position + Vector3.up * 10f;
        if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 30f, groundLayer, QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }

        return position;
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
        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, Radius);
    }
#endif
}
