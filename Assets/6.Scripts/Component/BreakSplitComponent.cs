using UnityEngine;

/// <summary>엉겨 붙은 기체가 첫 브레이크에 둘로 나뉘게 합니다. 본체는 남은 체력을 떼어 주고 단독 패턴으로 바뀝니다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(StateComponent))]
public sealed class BreakSplitComponent : MonoBehaviour
{
    [SerializeField, Tooltip("본체와 한 메시로 합쳐진 두 번째 기체의 최상위 뼈입니다. 분리되면 크기를 0으로 줄여 숨깁니다.")]
    private Transform attachedRoot;
    [SerializeField, Tooltip("떨어져 나와 따로 움직이는 몬스터 ID입니다.")]
    private int detachedMonsterID = 106;
    [SerializeField, Range(0.05f, 0.9f), Tooltip("본체의 현재 체력 중 떨어져 나가는 기체가 가져가는 비율입니다.")]
    private float healthShare = 0.35f;
    [SerializeField, Min(0f)] private float detachDistance = 2.2f;
    [SerializeField, Min(0f), Tooltip("떨어져 나온 기체가 무력화된 동안 더 받는 피해 비율입니다.")]
    private float detachedDamageBonus = 0.3f;
    [SerializeField, Range(0.05f, 1f)] private float detachedAnimationSpeed = 0.25f;

    private Enemy owner;
    private StateComponent state;
    private HealthPointComponent health;
    private AIController controller;
    private bool hasSplit;
    private bool splitPending;
    private float breakEndTime;
    private Enemy pendingStunTarget;

    private void Awake()
    {
        owner = GetComponent<Enemy>();
        state = GetComponent<StateComponent>();
        health = GetComponent<HealthPointComponent>();
        controller = GetComponent<AIController>();
    }

    /// <summary>풀에서 다시 등장할 때 붙어 있는 모습으로 되돌립니다.</summary>
    private void OnEnable()
    {
        hasSplit = false;
        splitPending = false;
        pendingStunTarget = null;
        SetAttachedVisible(true);
        state.OnBroken += RequestSplit;
    }

    private void OnDisable()
    {
        state.OnBroken -= RequestSplit;
    }

    /// <summary>광역 공격이 적 목록을 순회하는 중일 수 있어 실제 분리는 다음 갱신에서 처리합니다.</summary>
    private void RequestSplit(float breakDuration)
    {
        if (hasSplit)
        {
            return;
        }

        splitPending = true;
        breakEndTime = Time.time + breakDuration;
    }

    private void Update()
    {
        // 처음 사용하는 풀 개체는 다음 프레임의 Start에서 상태 이상이 초기화되므로 그 뒤에 무력화합니다.
        if (pendingStunTarget != null)
        {
            StunDetachedBody(pendingStunTarget);
            pendingStunTarget = null;
        }

        if (splitPending == false)
        {
            return;
        }

        splitPending = false;
        if (state.DeadMode || health == null || health.Dead)
        {
            return;
        }

        Split();
    }

    /// <summary>애니메이션이 매 프레임 뼈 크기를 되돌리므로 애니메이션 적용 뒤에 다시 숨깁니다.</summary>
    private void LateUpdate()
    {
        if (hasSplit)
        {
            SetAttachedVisible(false);
        }
    }

    private void SetAttachedVisible(bool visible)
    {
        if (attachedRoot != null)
        {
            attachedRoot.localScale = visible ? Vector3.one : Vector3.zero;
        }
    }

    /// <summary>현재 체력을 나눠 두 번째 기체를 등장시키고 본체를 단독 패턴으로 전환합니다.</summary>
    private void Split()
    {
        SpawnManager spawner = owner.SafeInvoke(value => value.Spawner);
        if (spawner == null)
        {
            return;
        }

        float sharedHealth = health.GetCurrentHP * healthShare;
        Enemy detached = spawner.SpawnReinforcement(
            detachedMonsterID, GetDetachPosition(), transform.rotation, Mathf.Max(1f, sharedHealth));
        if (detached == null)
        {
            return;
        }

        hasSplit = true;
        health.Damage(sharedHealth);
        controller.SafeInvoke(value => value.SwitchToLatePatterns());
        pendingStunTarget = detached;
    }

    /// <summary>붙어 있던 쪽을 우선하고, 벽에 막혀 있으면 반대쪽에 내려놓습니다.</summary>
    private Vector3 GetDetachPosition()
    {
        Vector3 side = transform.right * detachDistance;
        if (UnityEngine.AI.NavMesh.SamplePosition(
            transform.position + side, out _, 1f, UnityEngine.AI.NavMesh.AllAreas))
        {
            return transform.position + side;
        }

        return transform.position - side;
    }

    /// <summary>떨어져 나온 기체도 본체와 같은 시점까지 무력화해 브레이크 보상을 유지합니다.</summary>
    private void StunDetachedBody(Enemy detached)
    {
        float duration = breakEndTime - Time.time;
        if (duration <= 0f || detached.isActiveAndEnabled == false ||
            detached.TryGetComponent<StateComponent>(out var detachedState) == false || detachedState.DeadMode ||
            detached.TryGetComponent<EffectComponent>(out var effects) == false)
        {
            return;
        }

        var breakEffect = new BreakEffect(duration, detachedDamageBonus);
        effects.ApplyEffect(breakEffect, detached.gameObject, gameObject);
        if (breakEffect.HasStunAnimation == false)
        {
            detached.ApplySlow(duration, detachedAnimationSpeed);
        }
    }
}
