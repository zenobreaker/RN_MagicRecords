using System;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

/// <summary>무리 전투에서 대기 중인 몬스터의 포위 간격과 움직임입니다.</summary>
[Serializable]
public class MonsterGroupSettings
{
    [Min(0.5f), Tooltip("포위할 때 옆 개체와 두는 간격입니다.")]
    public float slotSpacing = 1.9f;
    [Min(0.1f), Tooltip("이 거리보다 가까운 동료를 비켜 갑니다.")]
    public float bodySpacing = 1.3f;
    [Range(0.05f, 1f), Tooltip("대상을 바라보며 옆으로 도는 속도 비율입니다.")]
    public float strafeSpeedRatio = 0.35f;
    [Range(0f, 1f), Tooltip("제자리 대기 대신 옆으로 움직일 확률입니다.")]
    public float strafeChance = 0.55f;
    [Tooltip("한 행동을 유지하는 최소, 최대 시간입니다.")]
    public Vector2 actionDuration = new Vector2(1.2f, 2.8f);
}

/// <summary>공격 토큰을 기다리는 몬스터의 포위, 대기, 스트레이프 이동을 담당합니다.</summary>
internal sealed class MonsterGroupMovement
{
    private const float PathInterval = 0.2f;
    private const float ArriveDistance = 0.3f;
    private const float LeaveDistance = 1.1f;
    private const float RunDistance = 2.5f;
    private const float MaxOrbitStep = 45f;
    private const float WallMargin = 0.5f;
    private const float FacingMargin = 3f;

    private readonly MonsterSurroundFormation.Member member = new();
    private readonly MonsterGroupSettings settings;
    private readonly Transform body;
    private readonly MovementComponent movement;
    private readonly NavMeshAgent agent;

    private MonsterSurroundFormation formation;
    private float nextPath;
    private float nextAction;
    private float strafeOffset;
    private bool strafing;
    private bool settled;

    public MonsterGroupMovement(Transform body, MovementComponent movement, NavMeshAgent agent, MonsterGroupSettings settings)
    {
        this.body = body;
        this.movement = movement;
        this.agent = agent;
        this.settings = settings;
        member.Body = body;
    }

    /// <summary>바깥 줄에 선 개체도 차례가 오면 공격할 수 있도록 배정된 거리를 알려 줍니다.</summary>
    public float SlotRadius => member.SlotRadius;

    /// <summary>대상의 무리에 참가하고 이전 무리에서는 빠집니다.</summary>
    public void Join(MonsterSurroundFormation next, float preferredRadius)
    {
        if (ReferenceEquals(formation, next) == false)
        {
            Leave();
            formation = next;
            member.SlotRadius = preferredRadius;
            member.PreferredRadius = preferredRadius;
            formation?.Join(member);
        }
    }

    /// <summary>자리를 비우고 재사용 시 남으면 안 되는 이동 상태를 초기화합니다.</summary>
    public void Leave()
    {
        formation?.Leave(member);
        formation = null;
        member.Holding = false;
        nextPath = 0f;
        nextAction = 0f;
        strafeOffset = 0f;
        strafing = false;
        settled = false;
    }

    /// <summary>공격, 피격, 회복 중에는 자리를 지켜 다른 개체가 비켜 가게 합니다.</summary>
    public void Hold()
    {
        member.Holding = true;
        settled = false;
    }

    /// <summary>토큰을 받은 개체는 대상에게 곧바로, 나머지는 배정된 자리로 움직입니다.</summary>
    public void Tick(Vector3 target, float preferredRadius, bool attacking)
    {
        if (formation == null || movement == null || agent == null)
        {
            return;
        }

        if (attacking == false)
        {
            formation.SetPreferredRadius(member, preferredRadius);
        }
        formation.Refresh(target, settings.slotSpacing);
        if (PrepareAgent() == false)
        {
            movement.SetDirection(Vector2.zero);
            return;
        }

        if (attacking)
        {
            Approach(target, preferredRadius);
            return;
        }

        TakeSlot(target);
    }

    /// <summary>경로는 에이전트가, 실제 이동은 MovementComponent가 맡습니다.</summary>
    private bool PrepareAgent()
    {
        agent.enabled = true;
        if (agent.isOnNavMesh == false)
        {
            return false;
        }

        agent.updatePosition = false;
        agent.updateRotation = false;
        agent.stoppingDistance = 0.1f;
        agent.nextPosition = body.position;
        return true;
    }

    /// <summary>공격 차례가 온 개체를 실제 공격 거리까지 붙입니다.</summary>
    private void Approach(Vector3 target, float attackRange)
    {
        settled = false;
        Vector3 toTarget = Flatten(target - body.position);
        if (toTarget.magnitude <= Mathf.Max(0.1f, attackRange - 0.15f))
        {
            member.Holding = true;
            movement.SetCombatDirection(Vector2.zero, 1f, toTarget);
            return;
        }

        member.Holding = false;
        Steer(target, 1f, toTarget.normalized);
    }

    /// <summary>자리에 도착하면 대기와 스트레이프를 섞고, 멀어지면 다시 자리를 찾아갑니다.</summary>
    private void TakeSlot(Vector3 target)
    {
        UpdateIdleAction();
        Vector3 toTarget = Flatten(target - body.position);
        Vector3 slot = GetSlotPosition(target, -toTarget);
        Vector3 toSlot = Flatten(slot - body.position);
        float distance = toSlot.magnitude;

        settled = distance <= (settled && strafing == false ? LeaveDistance : ArriveDistance);
        if (settled)
        {
            member.Holding = true;
            Vector3 push = GetSeparation(true);
            movement.SetCombatDirection(new Vector2(push.x, push.z), settings.strafeSpeedRatio, toTarget);
            return;
        }

        member.Holding = false;
        bool near = distance <= RunDistance;
        bool faceTarget = near && toTarget.magnitude <= member.SlotRadius + FacingMargin;
        float speed = near ? Mathf.Lerp(settings.strafeSpeedRatio, 1f, (distance - 1f) / (RunDistance - 1f)) : 1f;
        Steer(slot, speed, faceTarget ? toTarget : Vector3.zero);
    }

    /// <summary>무리가 한꺼번에 움직이지 않도록 개체마다 다른 시간에 행동을 바꿉니다.</summary>
    private void UpdateIdleAction()
    {
        if (Time.time < nextAction)
        {
            return;
        }

        nextAction = Time.time + Random.Range(settings.actionDuration.x, settings.actionDuration.y);
        strafing = Random.value < settings.strafeChance;
        if (strafing)
        {
            // 자기 구역의 반대쪽으로 움직여 옆 개체의 자리를 침범하지 않습니다.
            float side = strafeOffset > 0f ? -1f : 1f;
            strafeOffset = side * Random.Range(0.2f, 0.4f);
        }
    }

    /// <summary>대상을 뚫고 지나가지 않도록 원을 따라 도는 다음 지점을 구합니다.</summary>
    private Vector3 GetSlotPosition(Vector3 target, Vector3 fromTarget)
    {
        float slotAngle = member.SlotAngle + strafeOffset * member.SlotArc;
        float currentAngle = Mathf.Atan2(fromTarget.x, fromTarget.z) * Mathf.Rad2Deg;
        float turn = Mathf.Clamp(Mathf.DeltaAngle(currentAngle, slotAngle), -MaxOrbitStep, MaxOrbitStep);
        Vector3 direction = Quaternion.Euler(0f, currentAngle + turn, 0f) * Vector3.forward;
        Vector3 slot = target + direction * member.SlotRadius;

        // 자리가 벽 너머라면 대상과 같은 쪽의 벽 앞까지만 갑니다.
        if (NavMesh.SamplePosition(target, out NavMeshHit origin, 2f, NavMesh.AllAreas) &&
            NavMesh.Raycast(origin.position, slot, out NavMeshHit edge, NavMesh.AllAreas))
        {
            slot = target + direction * Mathf.Max(1f, edge.distance - WallMargin);
        }
        return slot;
    }

    /// <summary>경로 방향에 동료를 비켜 가는 방향을 더합니다.</summary>
    private void Steer(Vector3 destination, float speed, Vector3 facing)
    {
        if (Time.time >= nextPath)
        {
            nextPath = Time.time + PathInterval;
            agent.SetDestination(destination);
        }

        // 꺾어야 하는 경로에서는 다음 모퉁이로, 막힌 것이 없으면 목적지로 향합니다.
        Vector3 direction = Flatten(destination - body.position);
        if (agent.hasPath && (agent.steeringTarget - agent.destination).sqrMagnitude > 0.01f)
        {
            direction = Flatten(agent.steeringTarget - body.position);
        }

        direction = direction.normalized + GetSeparation(false);
        direction = Vector3.ClampMagnitude(direction, 1f);
        movement.SetCombatDirection(new Vector2(direction.x, direction.z), speed, facing);
    }

    /// <summary>자리를 지키는 개체는 몸이 겹쳤을 때만, 이동 중인 개체는 부딪히기 전에 비켜 갑니다.</summary>
    private Vector3 GetSeparation(bool holding)
    {
        Vector3 result = Vector3.zero;
        float range = holding ? settings.bodySpacing * 0.65f : settings.bodySpacing;
        foreach (MonsterSurroundFormation.Member other in formation.Members)
        {
            if (other == member || other.Body == null || (holding && other.Holding == false))
            {
                continue;
            }

            Vector3 away = Flatten(body.position - other.Body.position);
            float distance = away.magnitude;
            if (distance >= range)
            {
                continue;
            }

            if (distance < 0.01f)
            {
                // 같은 지점에서 생성된 개체도 서로 다른 방향으로 갈라집니다.
                away = Quaternion.Euler(0f, member.SlotAngle, 0f) * Vector3.forward;
            }
            result += away.normalized * (1f - distance / range);
        }
        return Vector3.ClampMagnitude(result * 1.5f, 0.9f);
    }

    /// <summary>높이 차이를 뺀 바닥 평면의 방향입니다.</summary>
    private static Vector3 Flatten(Vector3 value)
    {
        value.y = 0f;
        return value;
    }
}
