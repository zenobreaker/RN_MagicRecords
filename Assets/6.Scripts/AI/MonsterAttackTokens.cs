using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

/// <summary>같은 대상을 노리는 일반 몬스터의 근접 접근과 돌진 시작 간격을 관리합니다.</summary>
internal sealed class MonsterAttackTokens
{
    private const int Capacity = 2;
    private const float AttackInterval = 0.85f;
    private const int FocusedCapacity = 4;
    private const float FocusedAttackInterval = 0.4f;
    private const float RushLeadTime = 1.65f;
    private const float RushInterval = 3.5f;
    private static readonly ConditionalWeakTable<GameObject, MonsterAttackTokens> groups = new();

    /// <summary>같은 대상을 둘러싸는 자리도 공격 권한과 함께 관리합니다.</summary>
    public MonsterSurroundFormation Formation
    {
        get;
    } = new();

    private readonly List<AIController> waiting = new();
    private AIController approaching;
    private readonly List<AIController> attacking = new(Capacity);
    private float nextAttack;
    private float nextRush;
    private float focusUntil;

    /// <summary>대상이 사라지면 해당 대기열도 함께 정리됩니다.</summary>
    public static MonsterAttackTokens ForTarget(GameObject target)
    {
        return groups.GetOrCreateValue(target);
    }

    public bool CanRush => Time.time >= nextRush;

    /// <summary>대상이 발각되어 공격이 집중되는 중인지 여부입니다.</summary>
    public bool IsFocused => Time.time < focusUntil;

    /// <summary>지정한 시간 동안 동시에 공격하는 수를 늘리고 공격 간격을 줄입니다.</summary>
    public void Focus(float duration)
    {
        focusUntil = Mathf.Max(focusUntil, Time.time + duration);
    }

    /// <summary>한 번에 한 마리만 대기선 안쪽으로 들여보내고 먼저 요청한 순서를 지킵니다.</summary>
    public bool TryReserve(AIController owner)
    {
        if (approaching == owner)
        {
            return true;
        }

        if (waiting.Contains(owner) == false)
        {
            waiting.Add(owner);
        }

        if (waiting[0] != owner || approaching != null || attacking.Count >= (IsFocused ? FocusedCapacity : Capacity) || Time.time < nextAttack)
        {
            return false;
        }

        waiting.RemoveAt(0);
        approaching = owner;
        return true;
    }

    /// <summary>실제 예고가 시작되는 시점을 기준으로 다음 공격 간격을 계산합니다.</summary>
    public void BeginAttack(AIController owner, bool rush)
    {
        approaching = null;
        attacking.Add(owner);
        // 돌진 경고 직후 근접 타격까지 같은 순간에 겹치지 않도록 합니다.
        nextAttack = Time.time + (rush ? RushLeadTime : IsFocused ? FocusedAttackInterval : AttackInterval);
        if (rush)
        {
            nextRush = Time.time + RushInterval;
        }
    }

    /// <summary>접근 취소, 행동 종료, 풀 반환 시 대기 순번과 점유를 모두 해제합니다.</summary>
    public void Release(AIController owner)
    {
        waiting.Remove(owner);
        attacking.Remove(owner);
        if (approaching == owner)
        {
            approaching = null;
        }
    }
}
