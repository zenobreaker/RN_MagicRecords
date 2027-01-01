using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

public class MovementComponent : MonoBehaviour
{
    public enum DashDirection
    {
        Forward, Backward, Left, Right
    }

    [Header("Speed Settings")]
    [SerializeField] private SO_Movement SO_Movement;
    private SO_Movement movement;

    [Header("Layer Settings")]
    [SerializeField] private float dashCollisionSearchPadding = 0.5f;
    [SerializeField] private LayerMask characterLayer;

    // Retained for serialized legacy prefabs. Dash skill data now owns these values.
    [SerializeField, HideInInspector] private float dashSpeed = 5.0f;
    [SerializeField, HideInInspector] private float dashDistance = 5.0f;

    private float speed;
    private float originSpeed;
    public float Speed
    {
        get
        {
            return speed;
        }
    }
    public float DeltaSpeed
    {
        get;
        private set;
    }
    private const float CombatTurnSpeed = 540f;
    private float combatSpeedRatio = 1f;
    private Vector3 combatFacing;
    private Vector3 groundDrift;
    private Vector3 slideVelocity;
    private float groundSpeedRatio = 1f;
    private float slideAcceleration;
    private float groundEffectTime = float.NegativeInfinity;
    private bool bRun = false;
    private bool bCanMove = true;

    private PlayerInputComponent playerInput;
    private Vector2 targetDirection;
    public Vector2 TargetDirection
    {
        get
        {
            return targetDirection;
        }
    }

    #region COMPONENTS
    private CharacterVisual visual;
    private StatusEffectComponent statusEffect;
    private StateComponent state;
    private Rigidbody rigid;
    private LaunchComponent launch;
    private SkillComponent skills;
    private StatusComponent status;
    private float ChargeMovementMultiplier => skills.SafeInvoke(value => value.ChargingMovementSpeedMultiplier);
    private bool IsStateMovementBlocked
    {
        get
        {
            return (state != null &&
                ((state.ActionMode && ChargeMovementMultiplier <= 0f) || state.DamagedMode || state.DeadMode || state.StopMode)) ||
                skills.SafeInvoke(value => value.IsCurrentSkillCasting);
        }
    }
    #endregion


    private bool bIsExternalMoving = false;
    private Collider[] ownerColliders;

    /// <summary>
    /// 대시 중 충돌을 무시한 Collider 쌍.
    /// 대시 종료 시 반드시 원복한다.
    /// </summary>
    private readonly List<(Collider owner, Collider target)> ignoredCharacterCollisions = new();

    private CancellationTokenSource dashCts;

    public event Action OnBeginDash;
    public event Action OnEndDash;

    private void Awake()
    {
        movement = SO_Movement.GetMovement();

        statusEffect = GetComponent<StatusEffectComponent>();
        state = GetComponent<StateComponent>();
        visual = GetComponentInChildren<CharacterVisual>();
        rigid = GetComponent<Rigidbody>();
        launch = GetComponent<LaunchComponent>();
        skills = GetComponent<SkillComponent>();
        status = GetComponent<StatusComponent>();
        playerInput = GetComponent<PlayerInputComponent>();

        ownerColliders = GetComponentsInChildren<Collider>();

        Debug.Assert(state != null && rigid != null);
    }

    private void OnEnable()
    {
        originSpeed = speed;
        if (statusEffect != null)
        {
            statusEffect.OnStatusEffectChanged += OnStatusEffectChanged;
        }

        if (state != null)
        {
            state.OnStateTypeChanged += OnStateChanged;
        }
    }

    private void OnDisable()
    {
        if (statusEffect != null)
        {
            statusEffect.OnStatusEffectChanged -= OnStatusEffectChanged;
        }

        if (state != null)
        {
            state.OnStateTypeChanged -= OnStateChanged;
        }

        CancelDashTimer();
    }

    public void SetDirection(Vector2 direction, bool isRunning = false)
    {
        targetDirection = direction;
        bRun = isRunning;
        combatSpeedRatio = 1f;
        combatFacing = Vector3.zero;
    }

    /// <summary>무리 전투용 이동입니다. 대상을 바라본 채 느리게 옆이나 뒤로 움직일 수 있습니다.</summary>
    public void SetCombatDirection(Vector2 direction, float speedRatio, Vector3 facing)
    {
        SetDirection(direction);
        // 비켜 가는 힘이 약하면 그만큼 천천히 움직입니다.
        combatSpeedRatio = Mathf.Clamp01(speedRatio * Mathf.Min(1f, direction.magnitude));
        combatFacing = facing;
    }

    /// <summary>이번 물리 프레임에 밟고 있는 바닥 효과를 전달합니다. 겹치면 항목별로 가장 강한 효과만 적용합니다.</summary>
    public void ApplyGroundEffect(Vector3 drift, float speedRatio, float acceleration)
    {
        if (Mathf.Approximately(groundEffectTime, Time.fixedTime) == false)
        {
            groundEffectTime = Time.fixedTime;
            groundDrift = Vector3.zero;
            groundSpeedRatio = 1f;
            slideAcceleration = 0f;
        }

        if (drift.sqrMagnitude > groundDrift.sqrMagnitude)
        {
            groundDrift = drift;
        }
        groundSpeedRatio = Mathf.Min(groundSpeedRatio, speedRatio);
        if (acceleration > 0f)
        {
            slideAcceleration = slideAcceleration > 0f ? Mathf.Min(slideAcceleration, acceleration) : acceleration;
        }
    }

    /// <summary>걷기 속도에 바닥 효과를 더합니다. 효과가 없으면 기존처럼 즉시 목표 속도가 됩니다.</summary>
    private void SetWalkVelocity(Vector3 desired)
    {
        // 장판과 이 컴포넌트의 실행 순서가 바뀌어도 끊기지 않도록 직전 프레임의 효과까지 인정합니다.
        bool hasGroundEffect = Time.fixedTime - groundEffectTime <= Time.fixedDeltaTime * 1.5f &&
            (state == null || state.DeadMode == false);
        Vector3 velocity = desired;
        if (hasGroundEffect)
        {
            desired *= groundSpeedRatio;
            slideVelocity = slideAcceleration > 0f
                ? Vector3.MoveTowards(slideVelocity, desired, slideAcceleration * Time.fixedDeltaTime) : desired;
            velocity = slideVelocity + groundDrift;
        }
        else
        {
            slideVelocity = desired;
        }

        rigid.linearVelocity = new Vector3(velocity.x, rigid.linearVelocity.y, velocity.z);
    }

    public void SetMoveSpeed(float speed)
    {
        originSpeed = this.speed;
        this.speed = speed;
    }
    public void RecoverSpeed()
    {
        speed = originSpeed;
    }

    public void Move()
    {
        bCanMove = true;
    }
    public void Stop()
    {
        bCanMove = false;
        CancelDashTimer();
    }

    // --------------------------------------------------------
    // 💡 1. [로직 분리] Update: 회전과 애니메이션만 담당
    // --------------------------------------------------------
    private void Update()
    {
        // 이동 불가거나 대시 중(EvadeMode)일 때는 일반 애니메이션 속도를 0으로!
        if (bCanMove == false || IsStateMovementBlocked || (launch != null && launch.IsLaunching) ||
            bIsExternalMoving ||
            (state != null && state.EvadeMode))
        {
            DeltaSpeed = 0f;
            if (visual != null)
            {
                visual.SetMovementAnimation(DeltaSpeed);
            }

            return;
        }

        speed = bRun ? movement.RunSpeed : movement.WalkSpeed;
        if (ChargeMovementMultiplier > 0f)
        {
            speed *= ChargeMovementMultiplier;
        }
        // 이동속도 스탯의 증감을 실제 이동에 반영합니다. 플레이어의 기존 이동 밸런스는 유지합니다.
        if (playerInput == null && status != null)
        {
            speed *= status.GetStatusRatio(StatusType.MOVESPEED);
        }
        speed *= combatSpeedRatio;
        if (skills != null)
        {
            speed *= skills.StageActionRate;
        }
        Vector3 moveDir = Vector3.zero;
        bool facesTarget = combatFacing.sqrMagnitude > 0.0001f;
        if (facesTarget)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(combatFacing), CombatTurnSpeed * Time.deltaTime);
        }

        if (targetDirection.magnitude > 1e-3f)
        {
            moveDir = (Vector3.right * targetDirection.x) + (Vector3.forward * targetDirection.y);
            moveDir.y = 0;

            Vector2 facing = targetDirection;
            if (playerInput != null && playerInput.Facing.sqrMagnitude > 0f)
            {
                facing = playerInput.Facing;
            }
            if (facesTarget == false && facing.sqrMagnitude > 0.000001f)
            {
                transform.localRotation = Quaternion.LookRotation(new Vector3(facing.x, 0f, facing.y));
            }
            moveDir = moveDir.normalized * speed;
        }

        DeltaSpeed = moveDir.magnitude / movement.WalkSpeed * movement.Ratio;
        if (visual != null)
        {
            visual.SetMovementAnimation(DeltaSpeed);
        }
    }

    // --------------------------------------------------------
    // 💡 2. [물리 통합] FixedUpdate: 오직 일반 걷기/뛰기만 담당
    // --------------------------------------------------------
    private void FixedUpdate()
    {
        // 외부 이동 중이면 일반 이동 로직을 실행하지 않는다.
        if (bIsExternalMoving || (launch != null && launch.IsLaunching))
        {
            // 미끄러운 바닥에서 회피를 마치면 걷기 속도만큼은 이어서 미끄러집니다.
            Vector3 external = rigid.linearVelocity;
            external.y = 0f;
            slideVelocity = Vector3.ClampMagnitude(external, movement.WalkSpeed);
            return;
        }

        if (rigid.isKinematic)
        {
            return;
        }

        // 대시 중(EvadeMode)이거나 이동 불가면 일반 걷기 물리 연산을 완벽 차단!
        if (bCanMove == false || IsStateMovementBlocked || (state != null && state.EvadeMode))
        {
            // 대시 중이 아닐 때만 멈춤 처리 (대시 중에는 DashRoutine이 물리를 통제함)
            if (state == null || state.EvadeMode == false)
            {
                SetWalkVelocity(Vector3.zero);
            }
            return;
        }

        if (targetDirection.magnitude <= 0.001f)
        {
            SetWalkVelocity(Vector3.zero);
            return;
        }

        Vector3 moveDir = (Vector3.right * targetDirection.x) + (Vector3.forward * targetDirection.y);
        moveDir.y = 0;
        moveDir = moveDir.normalized * speed;

        // 벽에 파고들지 않는 안전한 이동(Velocity)
        SetWalkVelocity(moveDir);
    }

    // --------------------------------------------------------
    // 💡 3. 대시(Dash) 로직 통합
    // --------------------------------------------------------
    [Obsolete("Player input uses SkillComponent.UseSkill(SkillSlot.SubAction).")]
    public void TryDash()
    {
        // Compatibility entry point; animation and movement remain skill-driven.
        GetComponent<SkillComponent>()?.UseSkill(SkillSlot.SubAction);
    }

    public bool CanStartExternalMovement
    {
        get
        {
            return isActiveAndEnabled && rigid != null &&
        rigid.isKinematic == false && state != null && state.EvadeMode == false &&
        state.DeadMode == false && state.DamagedMode == false && state.StopMode == false && bIsExternalMoving == false;
        }
    }

    public void Dash(Vector3 direction, float distance, float duration,
        AnimationCurve speedCurve = null, Action onStarted = null,
        Action<float> onProgress = null, Action<bool> onFinished = null,
        CancellationToken cancellationToken = default)
    {
        StartMovement(direction, distance, duration, speedCurve, true, true,
            onStarted, onProgress, onFinished, cancellationToken);
    }

    public void MoveOverTime(Vector3 direction, float distance, float duration,
        bool ghostMode = false, Action onStarted = null,
        Action<float> onProgress = null, Action<bool> onFinished = null,
        CancellationToken cancellationToken = default)
    {
        StartMovement(direction, distance, duration, null, false, ghostMode,
            onStarted, onProgress, onFinished, cancellationToken);
    }

    private void StartMovement(Vector3 direction, float distance, float duration,
        AnimationCurve curve, bool evade, bool ghost, Action onStarted,
        Action<float> onProgress, Action<bool> onFinished, CancellationToken lifetime)
    {
        direction.y = 0f;
        if (CanStartExternalMovement == false || lifetime.IsCancellationRequested ||
            float.IsFinite(direction.x) == false || float.IsFinite(direction.z) == false ||
            direction.sqrMagnitude <= 0.001f || float.IsFinite(distance) == false || distance <= 0f ||
            float.IsFinite(duration) == false || duration <= 0f)
        {
            onFinished?.Invoke(false);
            return;
        }
        var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime, this.GetCancellationTokenOnDestroy());
        dashCts = source;
        bIsExternalMoving = true;
        MovementRoutine(direction.normalized, distance, duration, curve, evade, ghost,
            source, onStarted, onProgress, onFinished).Forget();
    }

    private async UniTaskVoid MovementRoutine(Vector3 direction, float distance, float duration,
        AnimationCurve curve, bool evade, bool ghost, CancellationTokenSource source,
        Action onStarted, Action<float> onProgress, Action<bool> onFinished)
    {
        bool completed = false;
        CancellationToken token = source.Token;
        try
        {
            if (evade)
            {
                state.SetEvadeMode();
            }

            token.ThrowIfCancellationRequested();
            Vector3 start = rigid.position;
            Vector3 end = start + direction * distance;
            if (ghost)
            {
                BeginDashCollisionIgnore(start, end);
            }

            if (evade)
            {
                OnBeginDash?.Invoke();
            }

            token.ThrowIfCancellationRequested();
            onStarted?.Invoke();
            token.ThrowIfCancellationRequested();
            float elapsed = 0f;
            Vector3 previousTarget = start;
            while (elapsed < duration)
            {
                token.ThrowIfCancellationRequested();
                elapsed += Time.fixedDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float fraction = curve != null ? curve.Evaluate(t) : t;
                Vector3 target = Vector3.Lerp(start, end, fraction);
                // A blocked move must not accumulate catch-up velocity against a wall.
                Vector3 velocity = (target - previousTarget) / Time.fixedDeltaTime;
                previousTarget = target;
                float verticalVelocity = evade ? rigid.linearVelocity.y : (start.y - rigid.position.y) / Time.fixedDeltaTime;
                rigid.linearVelocity = new Vector3(velocity.x, verticalVelocity, velocity.z);
                // Immediate cancellation restores physics before a new phase can start a move.
                // Enter the next physics step first, even when started from LastFixedUpdate.
                await UniTask.Yield(PlayerLoopTiming.FixedUpdate, token, cancelImmediately: true);
                await UniTask.WaitForFixedUpdate(token, cancelImmediately: true);
                token.ThrowIfCancellationRequested();
                if (elapsed < duration)
                {
                    onProgress?.Invoke(elapsed);
                }
            }
            completed = true;
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(dashCts, source))
            {
                dashCts = null;
                RestoreDashCollision();
                if (rigid != null && rigid.isKinematic == false)
                {
                    rigid.linearVelocity = new Vector3(0f, rigid.linearVelocity.y, 0f);
                }

                bIsExternalMoving = false;
                if (evade == false)
                {
                    targetDirection = Vector2.zero;
                }

                if (evade && state != null && state.EvadeMode)
                {
                    state.SetIdleMode();
                }
            }
            source.Dispose();
            try
            {
                if (evade)
                {
                    OnEndDash?.Invoke();
                }
            }
            finally
            {
                onFinished?.Invoke(completed);

            }
        }
    }

    private void OnStateChanged(StateType previous, StateType current)
    {
        if (current == StateType.Dead || current == StateType.Damaged || current == StateType.Stop ||
            (previous == StateType.Evade && current != StateType.Evade))
        {
            CancelDashTimer();
        }
    }

    private void BeginDashCollisionIgnore(Vector3 start, Vector3 end)
    {
        RestoreDashCollision();

        if (ownerColliders == null || ownerColliders.Length == 0)
        {
            return;
        }

        // 현재 주변의 Collider를 찾는다.
        Bounds bounds = ownerColliders[0].bounds;

        for (int i = 1; i < ownerColliders.Length; i++)
        {
            bounds.Encapsulate(ownerColliders[i].bounds);
        }

        // 캐릭터의 크기를 기준으로 탐색 반경 결정
        float radius =
            Mathf.Max(bounds.extents.x, bounds.extents.z)
            + dashCollisionSearchPadding;

        Vector3 castStart = start;
        Vector3 castEnd = end;

        // 대시 시작 시 주변 캐릭터 탐색
        Collider[] nearbyColliders =
            Physics.OverlapCapsule(
                castStart,
                castEnd,
                radius, characterLayer,
                QueryTriggerInteraction.Ignore);

        foreach (Collider targetCollider in nearbyColliders)
        {
            if (targetCollider == null)
            {
                continue;
            }

            // 자기 자신의 Collider
            if (targetCollider.transform.IsChildOf(transform))
            {
                continue;
            }

            Character targetCharacter =
                targetCollider.GetComponentInParent<Character>();

            // Character가 아니면 무시하지 않는다.
            if (targetCharacter == null)
            {
                continue;
            }

            // 자기 자신이면 무시
            if (targetCharacter == null)
            {
                continue;
            }

            foreach (Collider ownerColiider in ownerColliders)
            {
                if (ownerColiider == null)
                {
                    continue;
                }

                if (Physics.GetIgnoreCollision(ownerColiider, targetCollider))
                {
                    continue;
                }

                if (IsAlreadyIgnored(
                    ownerColiider,
                    targetCollider))
                {
                    continue;
                }

                Physics.IgnoreCollision(
                    ownerColiider,
                    targetCollider,
                    true);

                ignoredCharacterCollisions.Add((ownerColiider, targetCollider));
            }
        }

    }

    private bool IsAlreadyIgnored(
        Collider ownerCollider,
        Collider targetCollider)
    {
        for (int i = 0; i < ignoredCharacterCollisions.Count; i++)
        {
            var pair = ignoredCharacterCollisions[i];

            if (pair.owner == ownerCollider &&
                pair.target == targetCollider)
            {
                return true;
            }
        }

        return false;
    }

    private void RestoreDashCollision()
    {
        for (int i = 0; i < ignoredCharacterCollisions.Count; i++)
        {
            var pair = ignoredCharacterCollisions[i];

            if (pair.owner == null ||
                pair.target == null)
            {
                continue;
            }

            Physics.IgnoreCollision(
                pair.owner, pair.target, false);
        }

        ignoredCharacterCollisions.Clear();
    }

    private void CancelDashTimer()
    {
        // The owning routine disposes its source after synchronous cleanup.
        var source = dashCts;
        if (source != null && source.IsCancellationRequested == false)
        {
            source.Cancel();
        }
    }

    private void OnStatusEffectChanged(StatusEffectType prevType, StatusEffectType newType)
    {
        bool bNotMovable = statusEffect != null && statusEffect.GetMovableCondition() == false;
        if (bNotMovable)
        {
            Stop();
        }
        else
        {
            Move();
        }
    }
}
