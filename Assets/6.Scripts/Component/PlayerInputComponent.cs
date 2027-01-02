using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(MovementComponent))]
public class PlayerInputComponent : MonoBehaviour
{
    private MovementComponent movement;
    [SerializeField, Range(0f, 0.2f), Tooltip("대각선 키를 차례로 뗄 때 시선을 유지할 시간입니다.")]
    private float diagonalGrace = 0.08f;
    [SerializeField, Tooltip("사선 검사를 차단할 지형과 장애물 레이어입니다.")]
    private LayerMask obstructionMask = (1 << 0) | (1 << 7);

    private Vector2 inputMove;
    private Vector2 facing;
    private float turnAt;
    private SkillComponent skills;
    private Player player;
    private ActiveSkill aiming;
    private Character target;
    private Vector3 shotDirection;
    private bool locked;

    public Vector2 Facing
    {
        get
        {
            if (inputMove != Vector2.zero && Time.time >= turnAt)
            {
                facing = inputMove;
            }

            return facing;
        }
    }

    /// <summary>현재 눌려 있는 이동 입력 (좌표 지정 스킬이 표식을 움직일 때 사용)</summary>
    public Vector2 MoveInput => inputMove;

    public Character PreviewTarget
    {
        get;
        private set;
    }

    private void Awake()
    {
        movement = GetComponent<MovementComponent>();
        skills = GetComponent<SkillComponent>();
        player = GetComponent<Player>();
        Awake_PlayerBindInput();
    }

    private void Awake_PlayerBindInput()
    {
        PlayerInput input = GetComponent<PlayerInput>();
        InputActionMap actionMap = input.actions.FindActionMap("Player");
        InputAction moveAction = actionMap.FindAction("Move");

        moveAction.performed += ctx => SetMoveInput(ctx.ReadValue<Vector2>(), ctx.control.device is Keyboard);
        moveAction.canceled += ctx => SetMoveInput(Vector2.zero, false);
    }

    /// <summary>이동과 회피는 원래 입력을 쓰고, 대각선에서 한 키만 뗀 경우에만 회전을 잠시 유예합니다.</summary>
    private void SetMoveInput(Vector2 next, bool keyboard)
    {
        Vector2 previous = Facing;
        bool releasedAxis = keyboard && inputMove.x != 0f && inputMove.y != 0f &&
            ((next.x == 0f && next.y * inputMove.y > 0f) || (next.y == 0f && next.x * inputMove.x > 0f));
        turnAt = releasedAxis ? Time.time + diagonalGrace : 0f;
        inputMove = next;
        facing = releasedAxis || next == Vector2.zero ? previous : next;
        movement.SetDirection(next);
    }

    /// <summary>풀 재사용 시 이전 전투의 입력과 조준 대상을 해제합니다.</summary>
    private void OnDisable()
    {
        inputMove = Vector2.zero;
        facing = Vector2.zero;
        aiming = null;
        PreviewTarget = null;
        target = null;
        movement.SafeInvoke(value => value.SetDirection(Vector2.zero));
    }

    /// <summary>자동 보정된 회전을 다음 사격의 수동 입력으로 누적하지 않습니다.</summary>
    private Vector3 ManualDirection()
    {
        Vector2 direction = Facing;
        if (direction == Vector2.zero)
        {
            return transform.forward;
        }

        return new Vector3(direction.x, 0f, direction.y).normalized;
    }

    /// <summary>시전 시작 시 조준할 스킬을 교체합니다. 즉시 확정하는 광선은 이때 방향을 저장합니다.</summary>
    public void BeginAim(ActiveSkill skill)
    {
        aiming = skill;
        locked = false;
        if (facing == Vector2.zero)
        {
            facing = new Vector2(transform.forward.x, transform.forward.z);
        }

        ResolveAim(skill.AimSettings);
        if (skill.AimSettings.aimTiming == AimTiming.CastStart)
        {
            LockDirection();
        }
    }

    /// <summary>충전 중 이동은 계속 차단하고 키를 놓은 순간의 시선만 확정합니다.</summary>
    public void LockChargeAim(ActiveSkill skill)
    {
        if (skill == aiming && skill.AimSettings.aimTiming == AimTiming.ChargeRelease)
        {
            ResolveAim(skill.AimSettings);
            LockDirection();
        }
    }

    /// <summary>최초 사격 또는 연속발사의 매 사격에서만 조준을 갱신합니다.</summary>
    public void PrepareShot(ActiveSkill skill)
    {
        if (skill != aiming)
        {
            return;
        }

        if (locked == false || skill.AimSettings.aimTiming == AimTiming.EachShot)
        {
            ResolveAim(skill.AimSettings);
        }

        LockDirection();
    }

    /// <summary>산탄과 총구가 공통으로 사용할 중심축을 확정합니다.</summary>
    private void LockDirection()
    {
        locked = true;
        transform.rotation = Quaternion.LookRotation(shotDirection);
    }

    /// <summary>평소에는 기본 공격, 시전 중에는 현재 기술의 조준 대상을 표시합니다.</summary>
    private void LateUpdate()
    {
        PreviewTarget = UpdateAim();
    }

    /// <summary>표시 유무와 독립적으로 충전 중의 방향과 현재 후보를 갱신합니다.</summary>
    private Character UpdateAim()
    {
        if (player == null || player.CombatInputEnabled == false || skills == null ||
            BattleManager.Instance.SafeInvoke(manager => manager.IsInBattle) == false ||
            player.GetComponent<HealthPointComponent>().SafeInvoke(hp => hp.Dead, true))
        {
            return null;
        }

        if (aiming != null && aiming.IsActive)
        {
            if (locked == false || aiming.AimSettings.aimTiming == AimTiming.EachShot)
            {
                ResolveAim(aiming.AimSettings);
                if (aiming.isWaitingForRelease)
                {
                    transform.rotation = Quaternion.LookRotation(shotDirection);
                }
            }

            return IsAlive(target) ? target : null;
        }

        if (skills.InAction)
        {
            return null;
        }

        ResolveAim(skills.BasicAttackForAim?.AimSettings);
        return target;
    }

    /// <summary>조준은 수평면에서 입력 방향과 가장 가까운 적을 우선하며 같은 각도에서는 거리를 비교합니다.</summary>
    private void ResolveAim(SO_ActiveSkillData settings)
    {
        target = null;
        shotDirection = ManualDirection();
        var battle = BattleManager.Instance;
        if (settings == null || settings.aimAngle <= 0f || settings.aimDistance <= 0f ||
            battle == null || battle.IsInBattle == false)
        {
            return;
        }

        Vector3 origin = transform.position + Vector3.up;
        float minimumDot = Mathf.Cos(settings.aimAngle * Mathf.Deg2Rad);
        float bestDot = -1f;
        float bestDistance = float.PositiveInfinity;
        Camera view = Camera.main;
        var candidates = battle.AimCandidates;
        for (int i = 0; i < candidates.Count; i++)
        {
            Character enemy = candidates[i];
            if (IsAlive(enemy) == false || CombatHelper.IsFriendly(player, enemy.gameObject, null) ||
                (enemy is Enemy monster && monster.IsBurrowed))
            {
                continue;
            }

            Vector3 delta = enemy.transform.position - transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < 0.001f || distance > settings.aimDistance)
            {
                continue;
            }

            float dot = Vector3.Dot(shotDirection, delta / distance);
            bool sameAngle = Mathf.Approximately(dot, bestDot);
            if (dot + 0.000001f < minimumDot || (sameAngle ? distance >= bestDistance : dot < bestDot))
            {
                continue;
            }

            if (view != null)
            {
                Vector3 point = view.WorldToViewportPoint(origin + delta);
                if (point.z <= 0f || point.x < 0f || point.x > 1f || point.y < 0f || point.y > 1f)
                {
                    continue;
                }
            }
            if (Physics.Linecast(origin, origin + delta, obstructionMask, QueryTriggerInteraction.Ignore))
            {
                continue;
            }

            bestDot = dot;
            bestDistance = distance;
            target = enemy;
        }

        if (target != null)
        {
            Vector3 offset = target.transform.position - transform.position;
            offset.y = 0f;
            shotDirection = offset.normalized;
        }
    }

    /// <summary>사망 연출 중이거나 풀로 돌아간 적은 제외합니다.</summary>
    private static bool IsAlive(Character enemy)
    {
        return enemy != null && enemy.isActiveAndEnabled &&
            enemy.GetComponent<HealthPointComponent>().SafeInvoke(hp => hp.Dead, true) == false;
    }
}
