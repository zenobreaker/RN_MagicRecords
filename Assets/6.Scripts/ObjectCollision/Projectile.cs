using System;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Projectile
    : AbstractProjectile
    , IProjectile
{
    [Header("Pierce Settings")]
    [Tooltip("0이면 1명 맞고 소멸, 1이면 1명 관통")]
    [SerializeField] private int basePierceCount = 0;

    // 💡 날아가는 동안 깎일 실제 관통 횟수 (프로퍼티와 연결)
    private int currentPierceCount;
    private bool pierceInitialized;
    private readonly HashSet<Collider> spawnOverlaps = new();

    /// <summary>분열 자탄이 생성될 때 이미 겹친 대상은 빠져나온 뒤부터 타격합니다.</summary>
    public void IgnoreSpawnOverlaps()
    {
        spawnOverlaps.Clear();
        if (collider == null || collider.enabled == false || isActiveAndEnabled == false)
        {
            return;
        }

        Bounds bounds = collider.bounds;
        Collider[] nearby = Physics.OverlapBox(bounds.center, bounds.extents, Quaternion.identity,
            ~0, QueryTriggerInteraction.Collide);
        foreach (Collider other in nearby)
        {
            if (other == collider || other.gameObject == gameObject ||
                other.gameObject.TryGetComponent<IDamagable>(out _) == false)
            {
                continue;
            }
            if (Physics.ComputePenetration(collider, transform.position, transform.rotation,
                other, other.transform.position, other.transform.rotation, out _, out _))
            {
                spawnOverlaps.Add(other);
            }
        }
    }

    protected override void OnTriggerEnter(Collider other)
    {
        if (isActiveAndEnabled == false || spawnOverlaps.Contains(other))
        {
            return;
        }
        base.OnTriggerEnter(other);
    }

    private void OnTriggerExit(Collider other)
    {
        spawnOverlaps.Remove(other);
    }

    private void FixedUpdate()
    {
        // 첫 물리 판정 전에 겹침을 벗어난 경우에는 Exit 이벤트가 없을 수도 있습니다.
        spawnOverlaps.RemoveWhere(HasLeftSpawnOverlap);
    }

    /// <summary>비활성화된 대상과 이미 빠져나온 생성 시 겹침을 해제합니다.</summary>
    private bool HasLeftSpawnOverlap(Collider other)
    {
        return other == null || other.enabled == false || other.gameObject.activeInHierarchy == false ||
            Physics.ComputePenetration(collider, transform.position, transform.rotation,
                other, other.transform.position, other.transform.rotation, out _, out _) == false;
    }

    private int index;
    public int Index
    {
        get
        {
            return index;
        }
        set
        {
            index = value;
        }
    }

    public int PierceCount
    {
        get
        {
            InitializePierce();
            return currentPierceCount;
        }
        set
        {
            InitializePierce();
            currentPierceCount = value;
        }
    }

    // 💡 1. 세상에 처음 태어났을 때 최초 1회 초기화
    protected override void Awake()
    {
        base.Awake(); // 부모의 Awake(리지드바디, 콜라이더 캐싱) 호출 필수!
        InitializePierce();
    }

    private void InitializePierce()
    {
        if (pierceInitialized)
        {
            return;
        }

        pierceInitialized = true;
        currentPierceCount = basePierceCount;
    }

    protected override void OnProjectileDespawned()
    {
        spawnOverlaps.Clear();
        currentPierceCount = basePierceCount;
        index = 0;
    }

    protected override void ProcessHit(Collider other)
    {
        // 무시 목록 추가 및 데미지
        AddIgnore(other.gameObject);

        Vector3 hitPoint = collider.ClosestPoint(other.transform.position);
        DealDamage(other.gameObject, other.transform.InverseTransformPoint(hitPoint));

        // 관통 로직
        if (currentPierceCount == -1)
        {
            return;
        }

        if (currentPierceCount > 0)
        {
            currentPierceCount--;
        }
        else
        {
            this.gameObject.SetActive(false);
        }
    }
}
