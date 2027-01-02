using UnityEngine;
using UnityEngine.AI;

/// <summary>스스로 위치를 옮기는 몬스터 스킬 모듈이 함께 쓰는 대상 조회와 이동입니다.</summary>
internal static class MonsterSkillMotion
{
    public static GameObject GetTarget(Character owner)
    {
        return owner.SafeInvoke(value => value.GetComponent<AIBehaviourComponent>())
            .SafeInvoke(behaviour => behaviour.GetTarget());
    }

    /// <summary>이동 가능한 바닥 안에서만 옮깁니다. 벽에 막히면 벽 앞에서 멈추고 false를 반환합니다.</summary>
    public static bool TryMove(Character owner, Vector3 destination)
    {
        Vector3 position = owner.transform.position;
        if (NavMesh.SamplePosition(position, out NavMeshHit start, 2f, NavMesh.AllAreas) == false)
        {
            return false;
        }

        bool blocked = NavMesh.Raycast(start.position, destination, out NavMeshHit edge, NavMesh.AllAreas);
        Vector3 next = blocked ? edge.position : destination;
        next.y = position.y;
        owner.transform.position = next;
        if (owner.TryGetComponent<Rigidbody>(out var body) && body.isKinematic == false)
        {
            body.position = next;
            body.linearVelocity = Vector3.zero;
        }

        return blocked == false;
    }
}
