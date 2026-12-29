using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>같은 대상을 노리는 일반 몬스터에게 대상 주변의 자리를 겹치지 않게 나누어 줍니다.</summary>
internal sealed class MonsterSurroundFormation
{
    /// <summary>한 마리가 배정받은 자리와 이동에 필요한 현재 상태입니다.</summary>
    public sealed class Member
    {
        public Transform Body;
        public float PreferredRadius;
        public float SlotAngle;
        public float SlotRadius;
        public float SlotArc;
        /// <summary>자리를 지키거나 공격 중인 개체입니다. 이동 중인 개체가 비켜 갑니다.</summary>
        public bool Holding;
        public float CurrentAngle;
    }

    private sealed class Ring
    {
        public float Radius;
        public int Capacity;
        public readonly List<Member> Members = new();
    }

    private const float LayoutInterval = 0.75f;
    private const float RadiusTolerance = 0.75f;
    // 인원이 적을 때는 대상을 가로질러 반대편으로 가지 않고 한쪽에서 벌려 섭니다.
    private const float MaxSlotStep = 70f;

    private readonly List<Member> members = new();
    private readonly List<Ring> rings = new();
    private float nextLayout;
    private bool layoutDirty;

    public IReadOnlyList<Member> Members => members;

    /// <summary>무리에 참가합니다. 자리는 다음 배치 때 정해집니다.</summary>
    public void Join(Member member)
    {
        if (members.Contains(member))
        {
            return;
        }

        members.Add(member);
        layoutDirty = true;
    }

    /// <summary>사망, 풀 반환, 대상 변경 시 자리를 비웁니다.</summary>
    public void Leave(Member member)
    {
        if (members.Remove(member))
        {
            layoutDirty = true;
        }
    }

    /// <summary>선호 거리가 바뀐 개체가 있으면 자리를 다시 나눕니다.</summary>
    public void SetPreferredRadius(Member member, float radius)
    {
        if (Mathf.Abs(member.PreferredRadius - radius) < 0.05f)
        {
            return;
        }

        member.PreferredRadius = radius;
        layoutDirty = true;
    }

    /// <summary>인원이나 거리가 바뀌었거나 일정 시간이 지나면 현재 위치에서 가까운 순서로 자리를 갱신합니다.</summary>
    public void Refresh(Vector3 center, float spacing)
    {
        if (layoutDirty == false && Time.time < nextLayout)
        {
            return;
        }

        layoutDirty = false;
        nextLayout = Time.time + LayoutInterval;
        members.RemoveAll(member => member.Body == null);
        rings.Clear();

        foreach (Member member in members)
        {
            Vector3 offset = member.Body.position - center;
            member.CurrentAngle = Mathf.Repeat(Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg, 360f);
        }

        // 안쪽 자리가 차면 다음 개체는 한 줄 바깥에 섭니다.
        members.Sort(CompareRadius);
        foreach (Member member in members)
        {
            FindRing(member.PreferredRadius, spacing).Members.Add(member);
        }

        foreach (Ring ring in rings)
        {
            AssignSlots(ring);
        }
    }

    /// <summary>선호 거리가 짧은 개체를 먼저 배치하고, 같으면 기존 안쪽 자리를 유지합니다.</summary>
    private static int CompareRadius(Member left, Member right)
    {
        int result = left.PreferredRadius.CompareTo(right.PreferredRadius);
        return result != 0 ? result : left.SlotRadius.CompareTo(right.SlotRadius);
    }

    /// <summary>선호 거리와 가까운 빈 줄을 찾고, 없으면 마지막 줄 바깥에 새 줄을 만듭니다.</summary>
    private Ring FindRing(float preferredRadius, float spacing)
    {
        float radius = preferredRadius;
        foreach (Ring ring in rings)
        {
            if (ring.Radius < preferredRadius - RadiusTolerance)
            {
                continue;
            }
            if (ring.Members.Count < ring.Capacity)
            {
                if (ring.Radius <= radius + RadiusTolerance)
                {
                    return ring;
                }
                continue;
            }

            radius = Mathf.Max(radius, ring.Radius + spacing);
        }

        Ring created = new Ring
        {
            Radius = radius,
            Capacity = Mathf.Max(1, Mathf.FloorToInt(2f * Mathf.PI * radius / spacing))
        };
        rings.Add(created);
        rings.Sort((left, right) => left.Radius.CompareTo(right.Radius));
        return created;
    }

    /// <summary>현재 각도 순서를 지켜 배정하므로 자리를 잡는 동안 서로 엇갈리지 않습니다.</summary>
    private static void AssignSlots(Ring ring)
    {
        List<Member> list = ring.Members;
        int count = list.Count;
        list.Sort((left, right) => left.CurrentAngle.CompareTo(right.CurrentAngle));

        // 가장 넓게 빈 방향 다음 개체부터 순서대로 자리를 나눕니다.
        int first = 0;
        float widestGap = -1f;
        for (int i = 0; i < count; i++)
        {
            float previous = list[(i + count - 1) % count].CurrentAngle;
            float gap = count == 1 ? 360f : Mathf.Repeat(list[i].CurrentAngle - previous, 360f);
            if (gap > widestGap)
            {
                widestGap = gap;
                first = i;
            }
        }

        float step = Mathf.Min(360f / count, MaxSlotStep);
        float start = list[first].CurrentAngle;
        float offset = 0f;
        for (int i = 0; i < count; i++)
        {
            float relative = Mathf.Repeat(list[(first + i) % count].CurrentAngle - start, 360f);
            offset += relative - i * step;
        }
        offset /= count;

        for (int i = 0; i < count; i++)
        {
            Member member = list[(first + i) % count];
            member.SlotAngle = Mathf.Repeat(start + offset + i * step, 360f);
            member.SlotRadius = ring.Radius;
            member.SlotArc = step;
        }
    }
}
