using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

public class MovableStopper : MonoBehaviour
{
    private static MovableStopper instance;

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            // 💡 싱글톤 중복 생성 방지
            Destroy(gameObject);
        }
    }

    public static MovableStopper Instance
    {
        get
        {
            return instance;
        }
    }

    // /////////////////////////////////////////////////////////////////////////

    private List<IStoppable> stoppers = new List<IStoppable>();

    [Header("Hit Stop (물리 프레임 단위)")]
    [SerializeField, Min(0), Tooltip("치명타가 적중한 적이 멈추는 프레임 수입니다. 0이면 적용하지 않습니다.")]
    private int criticalStopFrame = 3;
    [SerializeField, Min(0), Tooltip("처치한 적이 사망 동작 전에 멈추는 프레임 수입니다. 0이면 적용하지 않습니다.")]
    private int killStopFrame = 4;
    [SerializeField, Min(0), Tooltip("엘리트와 보스가 브레이크되는 순간 멈추는 프레임 수입니다. 0이면 적용하지 않습니다.")]
    private int breakStopFrame = 8;
    [SerializeField, Min(0f), Tooltip("같은 적에게 역경직을 다시 적용하기까지의 최소 간격(초)입니다. 처치는 제외합니다.")]
    private float hitStopInterval = 0.25f;

    // 💡 1. 전체 Hit-Stop(역경직)을 통제할 중앙 취소 토큰!
    private CancellationTokenSource delayCts;

    public void Regist(IStoppable stopper)
    {
        // 💡 2. 추가 등록방지!
        stoppers.Unique(stopper);
    }

    public void Delete(IStoppable stopper)
    {
        stoppers.Remove(stopper);
    }

    /// <summary>플레이어의 직접 타격을 맞은 적 한 명만 멈춥니다. 지속 피해와 자주 적중하는 장판은 제외합니다.</summary>
    public void PlayHitStop(Enemy target, DamageEvent damageEvent)
    {
        if (target == null || damageEvent == null || damageEvent.IsDOTEffect() || damageEvent.IsStatusEffectDamage)
        {
            return;
        }

        HitData hitData = damageEvent.hitData;
        if (damageEvent.KilledTarget)
        {
            // 보스 처치는 종료 연출의 슬로 모션이 담당합니다.
            if (target.Boss == false)
            {
                target.TryApplyHitStop(Mathf.Max(killStopFrame, hitData?.StopFrame ?? 0), hitStopInterval, true);
            }
            return;
        }

        if (hitData != null && hitData.DisableHitShake)
        {
            return;
        }

        // 엘리트와 보스의 시전 동작이 멈춰 공격 예고와 어긋나지 않게 합니다.
        if (target.TryGetComponent<StateComponent>(out var state) && state.ProtectsCurrentPattern)
        {
            return;
        }

        int frame = Mathf.Max(hitData?.StopFrame ?? 0, damageEvent.isCrit ? criticalStopFrame : 0);
        target.TryApplyHitStop(frame, hitStopInterval);
    }

    /// <summary>브레이크 순간은 최소 간격과 관계없이 길게 멈춥니다.</summary>
    public void PlayBreakStop(Enemy target)
    {
        target.SafeInvoke(enemy => enemy.TryApplyHitStop(breakStopFrame, hitStopInterval, true));
    }

    public void Start_Delay(int frame)
    {
        if (frame < 1)
        {
            return;
        }

        // 💡 3. (주석 해결) 딜레이 중에 딜레이가 오면 기존 것을 취소!
        // 코루틴을 일일이 끌 필요 없이 토큰 하나만 캔슬하면 전원이 멈춥니다.
        if (delayCts != null)
        {
            delayCts.Cancel();
            delayCts.Dispose();
        }

        // 새로운 지시(토큰) 발급
        delayCts = new CancellationTokenSource();

        // 💡 4. 파괴된(Null) 오브젝트가 리스트에 남아있어 에러를 뿜는 것을 방지
        stoppers.RemoveAll(s => s == null || (s is MonoBehaviour mb && mb == null));

        // 모든 대상에게 새로운 역경직 명령 하달
        foreach (var stopper in stoppers)
        {
            // StartCoroutine 대신, 토큰을 넘겨주고 .Forget() 으로 던져버립니다!
            stopper.Start_FrameDelay(frame, delayCts.Token).Forget();
        }
    }

    // 💡 5. 씬이 넘어가거나 파괴될 때 메모리 누수 방지
    private void OnDestroy()
    {
        if (delayCts != null)
        {
            delayCts.Cancel();
            delayCts.Dispose();
            delayCts = null;
        }
    }
}