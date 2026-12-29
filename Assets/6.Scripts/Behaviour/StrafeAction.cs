using System;
using Unity.Behavior;
using UnityEngine;
using Action = Unity.Behavior.Action;
using Unity.Properties;
using UnityEngine.AI;
using System.Collections.Generic;
using System.Linq;

[Serializable, GeneratePropertyBag]
[NodeDescription(name: "StrafeAction", story: "[Self] Strafe to [Target] with [Radius] from between [MinCooldown] and [MaxCooldown]", category: "Action", id: "4199cff30d4c561053466e4fd716cab1")]
public partial class StrafeAction : Action
{
    [SerializeReference] public BlackboardVariable<GameObject> Self;
    [SerializeReference] public BlackboardVariable<GameObject> Target;
    [SerializeReference] public BlackboardVariable<float> Radius;
    [SerializeReference] public BlackboardVariable<float> MinCooldown;
    [SerializeReference] public BlackboardVariable<float> MaxCooldown;

    private NavMeshAgent agent;
    private List<Vector3> points = new List<Vector3>();
    private Vector3 closestPoint = Vector3.zero;
    private Vector3 selfPosition = Vector3.zero;
    private Vector3 targetPosition = Vector3.zero;
    private int prevIndex = -1;
    private int direction = -1; // 1 = 시계 방향, -1 = 반시계 방향
    private float cooldown = 0;

    private MovementComponent movement;
    private AIController monsterAI;
    private float strafeRadius;
    private float originalStoppingDistance;
    private bool changedStoppingDistance;

    protected override Status OnStart()
    {
        changedStoppingDistance = false;
        if (Self == null || Self.Value == null || Target == null || Target.Value == null)
        {
            return Status.Failure;
        }

        if (Self.Value.TryGetComponent<NavMeshAgent>(out agent) == false)
        {
            return Status.Failure;
        }
        if (agent.isActiveAndEnabled == false || agent.isOnNavMesh == false)
        {
            return Status.Failure;
        }

        movement = Self.Value.GetComponent<MovementComponent>();
        monsterAI = Self.Value.GetComponent<AIController>();
        if (monsterAI != null && monsterAI.IsMonsterAI == false)
        {
            monsterAI = null;
        }
        if (monsterAI != null && monsterAI.UsesGroupMovement)
        {
            // 무리 전투 중에는 AIController가 이동을 지시합니다.
            return Status.Success;
        }
        if (monsterAI != null && monsterAI.IsCombatMovementBlocked)
        {
            movement.SafeInvoke(value => value.SetDirection(Vector2.zero));
            return Status.Success;
        }

        targetPosition = Target.Value.transform.position;
        //TODO: 대상의 위치각도 기반으로 방향 변경 가능할 수 있다.
        direction = UnityEngine.Random.Range(0, 2) == 0 ? -1 : 1;
        cooldown = UnityEngine.Random.Range(MinCooldown.Value, MaxCooldown.Value);

        Vector3 center = Target.Value.transform.position;
        strafeRadius = monsterAI != null ? monsterAI.GetEngagementRange() : Radius.Value;
        points = PositionHelpers.GenerateCirclePoints(center, strafeRadius);
        prevIndex = -1;

        // 💡 1. Movement가 있다면 물리적 이동은 우리가 직접 제어한다고 선언!
        if (movement != null)
        {
            agent.updatePosition = false;
            agent.updateRotation = false;
        }

        // 🚨 핵심 해결 1: 원을 그리는 정밀한 이동을 위해 도착 인정 거리(Stopping Distance)를 팍 줄여줍니다!
        // 직전 추적 노드에서 설정된 넓은 범위를 무시하고, 포인트에 정확히 닿아야만 다음으로 넘어가게 합니다.
        if (agent.isActiveAndEnabled)
        {
            originalStoppingDistance = agent.stoppingDistance;
            changedStoppingDistance = monsterAI != null;
            agent.stoppingDistance = 0.1f;
        }

        return SetNextStep();
    }

    protected override Status OnUpdate()
    {
        if (agent == null || agent.isActiveAndEnabled == false || agent.isOnNavMesh == false ||
            Target == null || Target.Value == null)
        {
            return Status.Failure;
        }
        if (monsterAI != null && (monsterAI.IsCombatMovementBlocked || Target.Value.activeInHierarchy == false ||
            Mathf.Abs(monsterAI.GetEngagementRange() - strafeRadius) > 0.1f))
        {
            movement.SafeInvoke(value => value.SetDirection(Vector2.zero));
            return Status.Success;
        }

        // 💡 2. Movement가 이동시킨 내 실제 위치를 GPS(agent)에 실시간 동기화
        if (movement != null)
        {
            agent.nextPosition = Self.Value.transform.position;
        }

        // 적이 해당 자리를 많이 벗어난 경우 스트레이프 종료
        if (ChangedTargetPosition(Target.Value.transform.position))
        {
            return Status.Success;
        }

        // 타임 아웃되면 스트레이프 종료
        cooldown -= Time.deltaTime;
        if (cooldown <= 0.0f)
        {
            return Status.Success;
        }

        // 목표에 도달하면 다음 목표로
        if (agent.isActiveAndEnabled && agent.pathPending == false && agent.remainingDistance <= agent.stoppingDistance)
        {
            return SetNextStep();
        }

        // 💡 4. 아직 이동 중이라면? GPS의 방향을 읽어와서 다리(Movement)에게 지시
        if (movement != null && agent.pathPending == false)
        {
            Vector3 dir = agent.steeringTarget - Self.Value.transform.position;
            dir.y = 0;

            // 🚨 핵심 해결 2: 미세하게 남은 거리에서는 덜덜거리지 않도록 확실하게 브레이크!
            if (dir.sqrMagnitude > 0.05f) // 떨림 방지를 위해 허용 오차를 조금 키웠습니다.
            {
                movement.SetDirection(new Vector2(dir.x, dir.z).normalized);
            }
            else
            {
                movement.SetDirection(Vector2.zero); // 다리 멈춰!
            }
        }

        return Status.Running;
    }

    private bool ChangedTargetPosition(Vector3 targetPosition)
    {
        float minDiff = 1.25f * 1.25f;
        if (Vector3.SqrMagnitude(this.targetPosition - targetPosition) >= minDiff)
        {
            return true;
        }

        return false;
    }

    private Status SetNextStep()
    {
        selfPosition = Self.Value.transform.position;


        //각 지점 중 갈 수 없는 곳이 있으면 탈락
        points = points.Where(p =>
        {
            NavMeshHit hit;
            return NavMesh.SamplePosition(p, out hit, 0.5f, NavMesh.AllAreas);
        }).ToList();
        if (points.Count == 0)
        {
            return Status.Failure;
        }

        //자신이랑 너무 가까운 (이전에 도착해버린) 값이면 빼고 다시 구하기
        //float minDistanceFormSelfSqr = 0.5f * 0.5f;
        //var candidatePoints = points.Where(p => (p - selfPosition).sqrMagnitude >= minDistanceFormSelfSqr).ToList();
        //if (candidatePoints.Count == 0) return Status.Failure;

        SetClosestPoint(points);
        return Status.Running;
    }

    private void SetClosestPoint(List<Vector3> points)
    {
#if UNITY_EDITOR
        Cheater.Instance?.DrawSphereWithPoints(points);
#endif
        // Self로부터 가장 가까운 point 검색
        int nextIndex;

        if (prevIndex == -1)
        {
            float minDist = float.MaxValue;
            for (int i = 0; i < points.Count; i++)
            {
                float dist = (points[i] - selfPosition).sqrMagnitude;
                if (dist < minDist)
                {
                    minDist = dist;
                    prevIndex = i;
                }
            }
        }

        // 다음 인덱스 계산
        nextIndex = (prevIndex + direction + points.Count) % points.Count;
        closestPoint = points[nextIndex];
        prevIndex = nextIndex;


        // 💡 5. Movement 존재 여부와 상관없이, GPS(agent)에게 목적지는 무조건 찍어줘야 합니다!
        if (agent != null && agent.isActiveAndEnabled)
        {
            agent.SetDestination(closestPoint);
        }
    }

    // 💡 6. 노드가 끝날 때 멈춰주는 안전장치 추가!
    protected override void OnEnd()
    {
        if (monsterAI != null && monsterAI.UsesGroupMovement)
        {
            changedStoppingDistance = false;
            return;
        }

        if (movement != null)
        {
            movement.SetDirection(Vector2.zero); // 다리 멈춰!
        }

        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            agent.ResetPath(); // GPS 초기화
            if (changedStoppingDistance)
            {
                agent.stoppingDistance = originalStoppingDistance;
            }
        }
        changedStoppingDistance = false;
    }
}

