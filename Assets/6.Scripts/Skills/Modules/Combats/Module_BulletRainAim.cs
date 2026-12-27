using System;
using UnityEngine;

/// <summary>
/// 불릿레인 좌표 지정. 짧게 누르면 범위 안의 가장 가까운 적 위치에, 꾹 누르면 데칼 표식이 나타나고
/// 방향키로 표식을 움직여 원하는 좌표를 지정한다. 키를 떼는 순간(또는 최대 조준 시간이 지나면) 좌표가 확정되고
/// 다음 페이즈로 넘어간다. 확정 좌표는 Runtime.Spawn.TargetPosition에 저장되어 Module_SpawnObject가 사용한다.
/// </summary>
[ModuleCategory("Combat/Bullet Rain Aim")]
[Serializable]
public class Module_BulletRainAim : SkillModule
{
    private const float GroundRayHeight = 10f;
    private const float GroundRayLength = 30f;

    [Header("Auto Target (Tap)")]
    [Tooltip("짧게 눌렀을 때 가장 가까운 적을 찾을 반경")]
    public float autoTargetRadius = 10f;

    [Tooltip("적 탐색 레이어 (Character 3, Enemy 8). 같은 편은 별도로 제외한다")]
    public LayerMask enemyLayer = (1 << 3) | (1 << 8);

    [Tooltip("범위 안에 적이 없을 때 시전자 앞쪽 거리")]
    public float fallbackForwardDistance = 4f;

    [Header("Manual Aim (Hold)")]
    [Tooltip("이 시간 이상 누르고 있으면 좌표 지정 모드로 전환")]
    public float holdThreshold = 0.25f;

    [Tooltip("방향키로 표식을 옮기는 속도 (초당 거리)")]
    public float cursorSpeed = 11f;

    [Tooltip("시전자로부터 표식을 둘 수 있는 최대 거리")]
    public float maxAimDistance = 12f;

    [Tooltip("좌표 지정 최대 시간. 지나면 자동으로 확정한다")]
    public float maxAimTime = 4f;

    [Tooltip("바닥 높이를 찾을 레이어 (Default 0, Land 7)")]
    public LayerMask groundLayer = (1 << 0) | (1 << 7);

    [Header("Marker")]
    [Tooltip("좌표 표식 데칼 프리팹 (BulletRainTargetMarker)")]
    public GameObject markerPrefab;

    [Tooltip("표식 반경. 낙하 범위(BulletRainZone.radius)와 맞춘다")]
    public float markerRadius = 3.5f;

    [Min(0f), Tooltip("소모한 탄환 한 발당 불릿 레인 반경 증가율")]
    public float radiusBonusPerBullet;

    private BulletRainTargetMarker marker;
    private PlayerInputComponent input;
    private Vector3 aimPosition;
    private float holdTime;
    private bool isManual;

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (owner == null || skill == null)
        {
            return;
        }

        skill.Runtime.Spawn.BulletRainRadiusMultiplier =
            1f + skill.Runtime.Combat.ConsumedBulletCount * Mathf.Max(0f, radiusBonusPerBullet);
        input = owner.GetComponent<PlayerInputComponent>();
        holdTime = 0f;
        isManual = false;
        aimPosition = FindAutoTarget(owner);
        skill.Runtime.Spawn.TargetPosition = aimPosition;
        FaceTowards(owner, aimPosition);

        // 키를 뗄 때까지 이 페이즈에 머무른다. 플레이어 입력이 없는 시전자(AI)와 캐스팅 중에 이미 키를 뗀 경우는 바로 확정한다
        skill.isWaitingForRelease = true;
        if (input == null || skill.ReleasedDuringCast)
        {
            skill.OnReleaseKey();
        }
    }

    public override void Update(Character owner, ActiveSkill skill, PhaseSkill phase, float deltaTime)
    {
        if (owner == null || skill == null || skill.isWaitingForRelease == false)
        {
            return;
        }

        holdTime += deltaTime;
        if (holdTime < holdThreshold)
        {
            return;
        }

        if (isManual == false)
        {
            isManual = true;
            ShowMarker(skill.Runtime.Spawn.BulletRainRadiusMultiplier);
        }

        Vector2 move = input != null ? input.MoveInput : Vector2.zero;
        aimPosition += new Vector3(move.x, 0f, move.y) * cursorSpeed * deltaTime;
        aimPosition = ClampToRange(owner, aimPosition);
        aimPosition = SnapToGround(aimPosition, owner.transform.position.y);

        if (marker != null)
        {
            marker.SetPosition(aimPosition);
        }

        FaceTowards(owner, aimPosition);
        skill.Runtime.Spawn.TargetPosition = aimPosition;

        if (holdTime >= maxAimTime)
        {
            skill.OnReleaseKey();
        }
    }

    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        // 짧게 누른 경우: 키를 뗀 시점의 가장 가까운 적으로 다시 계산한다
        if (isManual == false && owner != null)
        {
            aimPosition = FindAutoTarget(owner);
        }

        if (skill != null)
        {
            skill.Runtime.Spawn.TargetPosition = aimPosition;
        }

        if (owner != null)
        {
            FaceTowards(owner, aimPosition);
        }

        HideMarker();
        isManual = false;
        holdTime = 0f;
        input = null;
    }

    public override bool ControlsPhaseLifecycle()
    {
        return true;
    }

    public override SkillModule Clone()
    {
        Module_BulletRainAim clone = (Module_BulletRainAim)base.Clone();
        clone.marker = null;
        clone.input = null;
        return clone;
    }

    /// <summary>
    /// 범위 안의 살아 있는 적 중 가장 가까운 적의 발밑 좌표. 없으면 시전자 앞쪽.
    /// </summary>
    private Vector3 FindAutoTarget(Character owner)
    {
        Vector3 origin = owner.transform.position;
        Vector3 forward = owner.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.forward;
        }

        Vector3 best = origin + forward.normalized * fallbackForwardDistance;
        float bestDistance = float.MaxValue;
        Collider[] hits = Physics.OverlapSphere(origin, autoTargetRadius, enemyLayer, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hit = hits[i];
            if (hit == null || hit.transform.IsChildOf(owner.transform))
            {
                continue;
            }

            Component damagable = hit.GetComponentInParent<IDamagable>() as Component;
            if (damagable == null)
            {
                continue;
            }

            GameObject target = damagable.gameObject;
            if (CombatHelper.IsFriendly(owner, target, null))
            {
                continue;
            }

            HealthPointComponent health = target.GetComponent<HealthPointComponent>();
            if (health != null && health.Dead)
            {
                continue;
            }

            Vector3 delta = target.transform.position - origin;
            delta.y = 0f;
            float distance = delta.sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = target.transform.position;
            }
        }

        return SnapToGround(best, origin.y);
    }

    private Vector3 ClampToRange(Character owner, Vector3 position)
    {
        Vector3 origin = owner.transform.position;
        Vector3 offset = position - origin;
        offset.y = 0f;
        if (offset.magnitude > maxAimDistance)
        {
            offset = offset.normalized * maxAimDistance;
        }

        return new Vector3(origin.x + offset.x, position.y, origin.z + offset.z);
    }

    private Vector3 SnapToGround(Vector3 position, float fallbackHeight)
    {
        Vector3 rayOrigin = new Vector3(position.x, position.y + GroundRayHeight, position.z);
        if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, GroundRayLength, groundLayer, QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }

        return new Vector3(position.x, fallbackHeight, position.z);
    }

    private static void FaceTowards(Character owner, Vector3 position)
    {
        Vector3 direction = position - owner.transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            return;
        }

        owner.transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
    }

    private void ShowMarker(float radiusMultiplier)
    {
        if (markerPrefab == null)
        {
            return;
        }

        if (marker == null)
        {
            GameObject instance = UnityEngine.Object.Instantiate(markerPrefab);
            instance.name = markerPrefab.name;
            marker = instance.GetComponent<BulletRainTargetMarker>();
            if (marker == null)
            {
                UnityEngine.Object.Destroy(instance);
                return;
            }
        }

        marker.Show(aimPosition, markerRadius * radiusMultiplier);
    }

    /// <summary>
    /// 좌표 지정이 끝나면 표식을 제거한다. 꾹 누를 때만 생성되므로 매번 만들어도 부담이 적고, 시전자가 사라져도 남지 않는다.
    /// </summary>
    private void HideMarker()
    {
        if (marker != null)
        {
            UnityEngine.Object.Destroy(marker.gameObject);
        }

        marker = null;
    }
}
