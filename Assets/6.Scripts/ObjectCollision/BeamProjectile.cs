using System.Collections.Generic;
using UnityEngine;

public class BeamProjectile
    : BaseProjectile, ISpawnActivationHandler
{
    [Header("Beam Settings")]
    [SerializeField] private float beamRadius = 1.5f; // 레이저 두께 (반지름)
    [SerializeField] private float beamLength = 30f;  // 레이저 사거리
    [SerializeField] private LayerMask hitLayer;      // 타격할 레이어 (Enemy 전용으로 설정하여 벽 관통!)

    // 💡 추가된 부분: 파티클 연출과 데미지 타이밍을 맞추기 위한 딜레이!
    [Header("Timing Settings")]
    [SerializeField] private float hitDelay = 0.2f; //초 뒤에 실제 데미지 판정 시작
    [SerializeField] private float lifeTime = 0.2f; // 이펙트가 켜져 있는 총 시간

    [Header("Hit Settings")]
    [SerializeField] private bool isMultiHit = false; // 체크 끄면 단발, 켜면 다단히트
    [SerializeField] private float tickRate = 0.2f;   // 다단히트 시 데미지 들어가는 간격(초)
    [SerializeField] private string impactSoundName = "";

    private float currentDelayTimer = 0f;
    private float currentLifeTimer = 0f;
    private float tickTimer = 0f;
    private bool isBeamActive = false;
    private bool spawnActivated;


    // =========================================================
    // 💡 1. 풀링 복구를 위한 '원본(Base)' 데이터 저장용 변수 추가
    // =========================================================
    private float baseBeamRadius;
    private Vector3 baseScale;

    // =========================================================
    // 💡 2. 프로퍼티 수정: 값이 바뀔 때 오브젝트 스케일도 같이 키움!
    // =========================================================
    public float BeamRadius
    {
        get
        {
            return beamRadius;
        }
        set
        {
            if (beamRadius <= 0)
            {
                return; // 0 나누기 방지
            }

            // 기존 두께 대비 얼마나 커졌는지 비율 계산 (예: 1.5 -> 3.0 이면 2배)
            float ratio = value / beamRadius;

            beamRadius = value;

            // 시각적 크기(Scale) 적용!
            // 레이저의 길이(Z축)는 놔두고, 두께(X, Y축)만 뻥튀기합니다.
            transform.localScale = new Vector3(
                transform.localScale.x * ratio,
                transform.localScale.y * ratio,
                transform.localScale.z
            );
        }
    }

    /// <summary>
    /// 레이저 사거리. 연출 컴포넌트가 빔 끝 위치를 계산할 때 사용한다.
    /// </summary>
    public float BeamLength
    {
        get
        {
            return beamLength;
        }
    }

    /// <summary>
    /// 스폰 후 실제 데미지 판정이 시작되기까지의 딜레이.
    /// </summary>
    public float HitDelay
    {
        get
        {
            return hitDelay;
        }
    }

    /// <summary>
    /// 이펙트가 켜져 있는 총 시간.
    /// </summary>
    public float LifeTime
    {
        get
        {
            return lifeTime;
        }
    }

    // 💡 단발 모드일 때 한 번 맞은 적이 또 맞는 걸 방지하는 리스트
    private HashSet<Collider> hitTargets = new HashSet<Collider>();
    private void Awake()
    {
        // 💡 3. 최초 생성 시, 인스펙터에 입력된 원본 두께와 스케일을 기억해 둡니다.
        baseBeamRadius = beamRadius;
        baseScale = transform.localScale;
    }
    protected override void OnEnable()
    {
        spawnActivated = false;

        // 빔이 켜질 때마다 초기화
        hitTargets.Clear();
        tickTimer = 0f;
        isBeamActive = false;
        // 타이머 초기화
        currentDelayTimer = hitDelay;
        currentLifeTimer = lifeTime;

    }

    public void OnSpawnActivated()
    {
        if (spawnActivated || isActiveAndEnabled == false)
        {
            return;
        }

        spawnActivated = true;
        base.OnEnable();
        // 실제 스폰이 완료된 후에만 타격 및 효과음을 실행합니다.
        if (hitDelay <= 0f)
        {
            ActivateBeam();
        }
    }

    protected override void OnDisable()
    {
        spawnActivated = false;
        base.OnDisable();
        ObjectPooler.ReturnToPool(gameObject);    // 한 객체에 한번만

        // 💡 4. 풀에서 넣을 때, 이전 생애(다른 스킬)에서 커졌던 크기를 원래대로 세탁합니다.
        beamRadius = baseBeamRadius;
        transform.localScale = baseScale;

        CancelInvoke();    // Monobehaviour에 Invoke가 있다면
    }

    protected override void Update()
    {
        if (spawnActivated == false)
        {
            return;
        }

        base.Update();

        // 1. 수명 관리
        if (currentLifeTimer > 0f)
        {
            currentLifeTimer -= Time.deltaTime;
            if (currentLifeTimer <= 0f)
            {
                this.gameObject.SetActive(false);
                return;
            }
        }

        // 2. 딜레이 관리
        if (isBeamActive == false)
        {
            currentDelayTimer -= Time.deltaTime;
            if (currentDelayTimer <= 0f)
            {
                ActivateBeam();
            }
        }
        // 3. 빔이 활성화된 상태
        else if (isMultiHit)
        {
            tickTimer -= Time.deltaTime;
            if (tickTimer <= 0f)
            {
                FireBeamCast();
                tickTimer = tickRate; // 타이머 초기화 (예: 0.2초마다 타격)
            }
        }
    }

    private void ActivateBeam()
    {
        isBeamActive = true;

        if (isMultiHit == false)
        {
            FireBeamCast();
        }
        else
        {
            tickTimer = 0f;
        }
    }

    // 핵심 충돌 판정 로직
    private void FireBeamCast()
    {
        // 두꺼운 빔(SphereCast)을 쏴서 경로에 있는 모든 대상(All)을 긁어옵니다.
        RaycastHit[] hits = Physics.SphereCastAll(
            transform.position,    // 시작 위치 (총구)
            beamRadius,            // 두께
            transform.forward,     // 발사 방향 (앞)
            beamLength,            // 사거리
            hitLayer               // 적 레이어만 타격 (이걸로 벽 관통 구현!)
        );

        foreach (RaycastHit hit in hits)
        {
            if (IsFriendlyFire(hit.collider.gameObject))
            {
                continue;
            }

            // 단발 모드일 때 이미 때린 적이면 무시 (다단히트는 무시 안 함)
            if (isMultiHit == false && hitTargets.Contains(hit.collider))
            {
                continue;
            }

            // Play Sound
            {
                SoundManager.Instance.SafeInvoke(v => v.PlaySFX(impactSoundName));
            }

            // Damage 처리
            Vector3 localHitPoint = hit.collider.transform.InverseTransformPoint(hit.point);
            DealDamage(hit.collider.gameObject, localHitPoint);

            // 단발용: 맞은 적 기록
            if (isMultiHit == false)
            {
                hitTargets.Add(hit.collider);
            }

        }
    }

    // 🎁 보너스: 유니티 에디터에서 빔의 두께와 길이를 빨간색 선으로
    // 보여줍니다! (디버깅용)
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Vector3 endPosition = transform.position + transform.forward * beamLength;
        Gizmos.DrawLine(transform.position, endPosition);
        Gizmos.DrawWireSphere(transform.position, beamRadius);
        Gizmos.DrawWireSphere(endPosition, beamRadius);
    }


}