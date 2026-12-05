using System.Collections.Generic;
using UnityEngine;

public class RuntimeHomingBehaviour : MonoBehaviour
{
    private float radius;
    private float turnSpeed;
    private LayerMask enemyLayer;
    private HashSet<GameObject> ignores;

    private Rigidbody rb;
    private PiercingDrillProjectile drillProjectile;
    private Transform targetEnemy;
    private Transform targetSearchOrigin;
    private float currentSpeed;
    private bool prioritizeHighestGrade;
    private bool isInitialized = false;
    private bool useFixedTargetPosition;
    private Vector3 fixedTargetPosition;
    private Vector3 fixedApproachDirection;
    private Vector3 previousPosition;

    // 💡 패시브 모듈이 풀에서 꺼낼 때마다 호출해주는 초기화 함수
    public void Setup(float radius, float turnSpeed, LayerMask enemyLayer, HashSet<GameObject> ignores,
        Transform targetSearchOrigin = null, bool prioritizeHighestGrade = false,
        bool useFixedTargetPosition = false)
    {
        this.radius = radius;
        this.turnSpeed = turnSpeed;
        this.enemyLayer = enemyLayer;
        this.ignores = ignores; // 부모 투사체의 실시간 무시 목록 참조
        this.targetSearchOrigin = targetSearchOrigin;
        this.prioritizeHighestGrade = prioritizeHighestGrade;
        this.useFixedTargetPosition = useFixedTargetPosition;

        if (rb == null)
        {
            rb = GetComponent<Rigidbody>();
        }

        drillProjectile = GetComponent<PiercingDrillProjectile>();

        currentSpeed = 0f; // 속도는 FixedUpdate에서 지연 캐싱
        targetEnemy = null;

        FindClosestEnemy();
        isInitialized = true;
        if (useFixedTargetPosition)
        {
            // 최초 대상의 지점만 기억하며, 대상이 없어도 이후 재탐색하지 않습니다.
            isInitialized = targetEnemy != null;
            if (targetEnemy != null)
            {
                fixedTargetPosition = targetEnemy.position;
                fixedTargetPosition.y = 0f;
                previousPosition = transform.position;
                previousPosition.y = 0f;
                fixedApproachDirection = (fixedTargetPosition - previousPosition).normalized;
            }
            targetEnemy = null;
        }
    }

    private void FixedUpdate()
    {
        if (isInitialized == false || rb == null)
        {
            return;
        }

        if (useFixedTargetPosition)
        {
            GuideToFixedPosition();
            return;
        }

        // 드릴의 감속/부착 상태를 무시하고 캐시된 속도를 복원하지 않습니다.
        if (drillProjectile != null)
        {
            if (drillProjectile.IsAttached)
            {
                return;
            }

            currentSpeed = drillProjectile.MovementSpeed;
        }

        // 🎯 1. 속도 지연 캐싱 (물리 프레임이 돌아 linearVelocity가 적용된 직후에 캐싱)
        if (drillProjectile == null && currentSpeed <= 0.1f)
        {
            currentSpeed = rb.linearVelocity.magnitude;
            if (currentSpeed <= 0.1f)
            {
                return;
            }
        }

        // 🎯 2. 타겟 갱신 조건: 타겟이 없거나, 죽었거나, 이미 부모가 때려서 무시 목록에 들어간 경우
        if (targetEnemy == null ||
            targetEnemy.gameObject.activeInHierarchy == false ||
            (ignores != null && ignores.Contains(targetEnemy.gameObject)))
        {
            FindClosestEnemy(); // 새로운 타겟 탐색
        }

        // 🎯 3. 유도 기동
        if (targetEnemy != null)
        {
            float dist = Vector3.Distance(transform.position, targetEnemy.position);

            // [위성 현상 방지] 거리가 3.0 이내로 가까워지면 회전 속도를 대폭 증폭시킵니다.
            float dynamicTurnSpeed = turnSpeed;
            if (dist < 3.0f)
            {
                // 분모가 0이 되는 것을 방지하기 위해 Mathf.Max 사용
                dynamicTurnSpeed = turnSpeed * (3.0f / Mathf.Max(dist, 0.1f));
            }

            Vector3 targetDir = (targetEnemy.position - transform.position).normalized;
            targetDir.y = 0; // 2.5D 탑다운 평면 유지

            Vector3 currentDir = rb.linearVelocity.normalized;
            Vector3 newDir = Vector3.Slerp(currentDir, targetDir, Time.fixedDeltaTime * dynamicTurnSpeed).normalized;

            rb.linearVelocity = newDir * currentSpeed;
            transform.rotation = Quaternion.LookRotation(newDir);
        }
    }

    /// <summary>최초 목표의 수평 위치까지만 유도하고 통과 후에는 현재 방향으로 진행합니다.</summary>
    private void GuideToFixedPosition()
    {
        if (drillProjectile != null && drillProjectile.IsAttached)
        {
            isInitialized = false;
            return;
        }

        Vector3 position = transform.position;
        position.y = 0f;
        Vector3 offset = fixedTargetPosition - position;
        Vector3 traveled = position - previousPosition;
        float progress = traveled.sqrMagnitude > 0f
            ? Mathf.Clamp01(Vector3.Dot(fixedTargetPosition - previousPosition, traveled) / traveled.sqrMagnitude)
            : 0f;
        Vector3 closest = previousPosition + traveled * progress;
        previousPosition = position;

        // 한 물리 프레임에 목표를 지나쳐도 되돌아가거나 목표 주위를 선회하지 않습니다.
        if ((fixedTargetPosition - closest).sqrMagnitude <= 0.0625f ||
            Vector3.Dot(offset, fixedApproachDirection) <= 0f)
        {
            isInitialized = false;
            return;
        }

        Vector3 velocity = rb.linearVelocity;
        Vector3 horizontalVelocity = new Vector3(velocity.x, 0f, velocity.z);
        float speed = horizontalVelocity.magnitude;
        if (speed <= 0.001f)
        {
            return;
        }

        Vector3 direction = Vector3.Slerp(horizontalVelocity / speed, offset.normalized,
            Time.fixedDeltaTime * turnSpeed).normalized;
        // 기존 탄속 및 관통 감속을 그대로 유지하고 수직 운동에는 개입하지 않습니다.
        rb.linearVelocity = direction * speed + Vector3.up * velocity.y;
        transform.rotation = Quaternion.LookRotation(direction);
    }

    private void FindClosestEnemy()
    {
        Vector3 searchOrigin = targetSearchOrigin != null
            ? targetSearchOrigin.position
            : transform.position;
        Collider[] cols = Physics.OverlapSphere(searchOrigin, radius, enemyLayer);
        float closestDist = float.MaxValue;
        MonsterGrade highestGrade = MonsterGrade.NONE;
        Transform closest = null;

        foreach (var col in cols)
        {
            // 무시 목록에 있는 녀석은 탐색 대상에서 원천 제외
            if (ignores != null && ignores.Contains(col.gameObject))
            {
                continue;
            }

            Transform candidate = col.transform;
            MonsterGrade grade = MonsterGrade.NONE;
            if (prioritizeHighestGrade)
            {
                Character character = col.GetComponentInParent<Character>();
                if (character == null)
                {
                    continue;
                }

                candidate = character.transform;
                grade = character.GetGrade();
            }

            float dist = Vector3.Distance(searchOrigin, candidate.position);
            if ((prioritizeHighestGrade == false && dist < closestDist) ||
                (prioritizeHighestGrade &&
                 (grade > highestGrade || (grade == highestGrade && dist < closestDist))))
            {
                closestDist = dist;
                highestGrade = grade;
                closest = candidate;
            }
        }

        targetEnemy = closest;
    }

    // 🎯 4. 오브젝트 풀링 호환 (Destroy 대신 변수 초기화)
    private void OnDisable()
    {
        isInitialized = false;
        targetEnemy = null;
        targetSearchOrigin = null;
        ignores = null; // 참조 해제
        currentSpeed = 0f;
        useFixedTargetPosition = false;
        fixedTargetPosition = Vector3.zero;
        fixedApproachDirection = Vector3.zero;
        previousPosition = Vector3.zero;
    }
}
