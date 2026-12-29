using System;
using Unity.Behavior;
using UnityEngine;
using UnityEngine.AI;
using Action = Unity.Behavior.Action;
using Unity.Properties;

[Serializable, GeneratePropertyBag]
[NodeDescription(
    name: "Navigate With Movement",
    story: "[Agent] navigates to [Target] using [Movement]",
    category: "Action/Navigation",
    id: "CustomNavigateToTarget_MagicalRecords")]
public partial class NavigateWithMovementAction : Action
{
    [SerializeReference] public BlackboardVariable<GameObject> Agent;
    [SerializeReference] public BlackboardVariable<GameObject> Target;
    [SerializeReference] public BlackboardVariable<MovementComponent> Movement;
    [SerializeReference] public BlackboardVariable<float> DistanceThreshold = new BlackboardVariable<float>(1.5f);

    private NavMeshAgent m_NavMeshAgent;
    private Vector3 lastTargetPos; // 💡 타겟이 움직였는지 확인하기 위한 변수
    private AIController monsterAI;
    private float originalStoppingDistance;
    private bool changedStoppingDistance;

    protected override Status OnStart()
    {
        if (Agent.Value == null || Target.Value == null || Movement.Value == null)
        {
            return Status.Failure;
        }

        changedStoppingDistance = false;
        monsterAI = Agent.Value.GetComponent<AIController>();
        if (monsterAI != null && monsterAI.IsMonsterAI == false)
        {
            monsterAI = null;
        }
        if (monsterAI != null && monsterAI.UsesGroupMovement)
        {
            // 무리 전투 중에는 AIController가 이동을 지시합니다.
            m_NavMeshAgent = null;
            return Status.Success;
        }
        if (monsterAI != null && monsterAI.IsCombatMovementBlocked)
        {
            Movement.Value.SetDirection(Vector2.zero);
            return Status.Success;
        }

        m_NavMeshAgent = Agent.Value.GetComponent<NavMeshAgent>();
        if (m_NavMeshAgent == null)
        {
            return Status.Failure;
        }

        m_NavMeshAgent.enabled = true;
        if (m_NavMeshAgent.isOnNavMesh == false)
        {
            Movement.Value.SetDirection(Vector2.zero);
            return Status.Failure;
        }
        m_NavMeshAgent.updatePosition = false;
        m_NavMeshAgent.updateRotation = false;
        if (monsterAI != null)
        {
            originalStoppingDistance = m_NavMeshAgent.stoppingDistance;
            changedStoppingDistance = true;
            // 에이전트는 경로 방향만 제공합니다. 실제 공격 거리 정지는 아래 거리 판정이 담당합니다.
            m_NavMeshAgent.stoppingDistance = 0.1f;
        }

        // 시작할 때 타겟의 위치를 저장하고 목적지로 설정
        lastTargetPos = Target.Value.transform.position;
        m_NavMeshAgent.SetDestination(lastTargetPos);

        return Status.Running;
    }

    protected override Status OnUpdate()
    {
        if (Agent.Value == null || Target.Value == null || Movement.Value == null ||
            m_NavMeshAgent == null || m_NavMeshAgent.isActiveAndEnabled == false || m_NavMeshAgent.isOnNavMesh == false)
        {
            return Status.Failure;
        }

        if (monsterAI != null && (monsterAI.IsCombatMovementBlocked || Target.Value.activeInHierarchy == false))
        {
            Movement.Value.SetDirection(Vector2.zero);
            return Status.Success;
        }

        Vector3 currentAgentPos = Agent.Value.transform.position;
        Vector3 currentTargetPos = Target.Value.transform.position;

        // 1. 내 위치 동기화
        m_NavMeshAgent.nextPosition = currentAgentPos;

        // 💡 2. 함정 회피: 타겟이 0.1 이상 움직였을 때만 경로 재탐색 (매 프레임 재계산 방지!)
        if (Vector3.Distance(lastTargetPos, currentTargetPos) > 0.1f)
        {
            lastTargetPos = currentTargetPos;

            if (m_NavMeshAgent.isStopped == false)
            {
                m_NavMeshAgent.SetDestination(currentTargetPos);
            }
        }

        // 💡 3. 함정 회피: 3D 거리가 아닌 X, Z축(바닥 평면) 거리만 계산! (높이 차이 무시)
        Vector3 agentPos2D = new Vector3(currentAgentPos.x, 0, currentAgentPos.z);
        Vector3 targetPos2D = new Vector3(currentTargetPos.x, 0, currentTargetPos.z);
        float distance = Vector3.Distance(agentPos2D, targetPos2D);

        // 4. 사정거리 안에 들어오면 정지
        if (distance <= GetApproachDistance())
        {
            Movement.Value.SetDirection(Vector2.zero); // 브레이크 콱!
            return Status.Success;
        }

        // 5. 경로 계산 중 대기
        if (m_NavMeshAgent.pathPending)
        {
            if (monsterAI != null)
            {
                Movement.Value.SetDirection(Vector2.zero);
            }
            return Status.Running;
        }

        // 6. 다음 이동할 곳으로 방향 지시
        Vector3 directionToTarget = m_NavMeshAgent.steeringTarget - currentAgentPos;
        directionToTarget.y = 0; // 평면 이동

        if (directionToTarget.sqrMagnitude > 0.01f)
        {
            Vector2 inputDir = new Vector2(directionToTarget.x, directionToTarget.z).normalized;
            Movement.Value.SetDirection(inputDir);
        }

        return Status.Running;
    }

    /// <summary>몬스터는 현재 공격 사거리 안쪽까지 접근해 경계에서 멈추는 오차를 방지합니다.</summary>
    private float GetApproachDistance()
    {
        return monsterAI != null ? Mathf.Max(0.1f, monsterAI.GetEngagementRange() - 0.15f) : DistanceThreshold.Value;
    }

    protected override void OnEnd()
    {
        if (monsterAI != null && monsterAI.UsesGroupMovement)
        {
            changedStoppingDistance = false;
            return;
        }

        if (Movement.Value != null)
        {
            Movement.Value.SetDirection(Vector2.zero);
        }

        if (m_NavMeshAgent != null && m_NavMeshAgent.isActiveAndEnabled && m_NavMeshAgent.isOnNavMesh)
        {
            m_NavMeshAgent.ResetPath();
            if (changedStoppingDistance)
            {
                m_NavMeshAgent.stoppingDistance = originalStoppingDistance;
            }
        }
        changedStoppingDistance = false;
    }
}
