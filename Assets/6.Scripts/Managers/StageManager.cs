using Cysharp.Threading.Tasks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

public struct StageResult
{
    public bool IsSuccess;
    public bool IsPlayerDead;
    public bool IsExploreFinished;
    public int ClearedWave;
    public Enemy DefeatedBoss;
}


public sealed class StageManager : MonoBehaviour
{
    public enum StageState
    {
        None,
        Preparing,
        Battle,
        Result
    };

    public StageState stageState;

    private int currentStageChapter;
    public int CurStageChapter
    {
        get
        {
            return currentStageChapter;
        }
    }

    private StageInfo currentStage;
    public StageInfo CurrentStageInfo
    {
        get
        {
            return currentStage;
        }
    }

    [SerializeField, Range(0f, 1f), Tooltip("남은 적이 이 비율 이하가 되면 다음 웨이브가 겹쳐 등장합니다. 0이면 전멸 후 등장합니다.")]
    private float waveOverlapRatio = 0.3f;

    private SpawnManager spawnManager;
    private RoomMaker roomMaker;


    public event Action OnProcessBattle;

    private void Awake()
    {
        spawnManager = GetComponent<SpawnManager>();
        roomMaker = new RoomMaker();
    }

    private void OnEnable()
    {
        ObjectPooler.OnPoolInitialized += OnPoolReady;
    }

    private void OnDisable()
    {
        ObjectPooler.OnPoolInitialized -= OnPoolReady;
    }

    private void OnPoolReady()
    {
        Debug.Log("[StageManager] Pool Ready! 스테이지 생성을 시작합니다.");
    }

    public void ResetStageData()
    {
        stageState = StageState.None;
    }

    /// <summary>
    /// 외부(ExploreManager)에서 이 함수를 await로 호출하여 스테이지를 진행합니다.
    /// </summary>
    public async UniTask<StageResult> RunStageFlowAsync(CancellationToken token)
    {
        try
        {
            if (currentStage == null || roomMaker == null || spawnManager == null)
            {
                throw new InvalidOperationException("Stage preparation dependencies are missing.");
            }

            stageState = StageState.Preparing;
            SoundManager.Instance.SafeInvoke(sound => sound.PlayStageBGM(currentStage.battleBGM));
            int currentWave = 1;

            // 풀러 대기
            while (ObjectPooler.Instance == null || ObjectPooler.Instance.IsInitialized == false)
            {
                if (ObjectPooler.Instance != null && ObjectPooler.Instance.InitializationError != null)
                {
                    throw new InvalidOperationException("Object pool initialization failed.", ObjectPooler.Instance.InitializationError);
                }

                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken: token);
            }

            // 맵 로드
            spawnManager.ResetStageSpawns();
            RoomData roomData = roomMaker.CreateRoom(currentStage);
            // Room Start methods may build the NavMesh used by character agents.
            await UniTask.NextFrame(cancellationToken: token);

            // 플레이어 스폰 대기
            var explore = AppManager.Instance?.GetExploreManager();
            if (explore == null)
            {
                throw new InvalidOperationException("Exploration manager is missing.");
            }

            explore.Init(false);
            if (explore.EnsureStartingPassives(out var passiveError) == false)
            {
                throw new InvalidOperationException(passiveError);
            }

            var node = explore.GetReplacedNodeInfo();
            if (explore.IsTutorialStage || explore.IsEventCombat || node == null ||
                node.type != StageType.Combat || node.contentId != currentStage.id)
            {
                node = null;
            }
            spawnManager.SetCombatNode(node);

            await spawnManager.SpawnCharacterAsync(explore.CurrentSetupData.SelectedCharacterId,
                            roomData.MainSpawnPoints, token);
            if (spawnManager.ActivePlayerCount == 0)
            {
                throw new InvalidOperationException("Stage player could not be spawned.");
            }

            bool isPlayerDead = false;

            var tutorial = FindFirstObjectByType<TutorialSequence>();
            if (explore.IsTutorialStage)
            {
                if (tutorial == null)
                {
                    throw new InvalidOperationException("Tutorial sequence is missing from Stage.");
                }

                UIManager.Instance.SafeInvoke(ui => ui.SetGameplayHUDVisible(false));
                await UniTask.NextFrame(cancellationToken: token);
                await SceneLoadingController.CompleteStagePreparationAsync(token);
                stageState = StageState.Battle;
                OnProcessBattle?.Invoke();
                StageResult tutorialResult = await tutorial.RunStageAsync(spawnManager, roomData, token);
                stageState = StageState.Result;
                return tutorialResult;
            }

            if (explore.TutorialStep == TutorialStep.RecordEffect && tutorial != null)
            {
                tutorial.ObserveRecordEffect();
            }

            bool isEliteStage = node != null && node.IsElite;
            if (explore.IsEventCombat)
            {
                // 이벤트가 직접 지정한 엘리트 전투는 기존처럼 스폰 시 수식어를 정합니다.
                isEliteStage = SO_GameSettings.Instance.SafeInvoke(game => game.ExploreNodeSettings)
                    .SafeInvoke(settings => settings.GetChapterSettings(currentStage.chapter).IsEliteStage(currentStage.id));
            }

            // 웨이브 루프 시작!
            while (currentWave <= currentStage.wave)
            {
                bool isOverlapping = spawnManager.ActiveEnemyCount > 0;
                var groupIds = currentStage.groupIds;
                if (groupIds != null && groupIds.Count > 0)
                {
                    // 적 스폰 대기
                    if (currentWave > groupIds.Count)
                    {
                        throw new InvalidOperationException("Missing monster group for stage wave.");
                    }

                    await spawnManager.SpawnNPCAsync(groupIds[currentWave - 1], roomData.EnemySpawnPoints, true, token,
                        isEliteStage && currentWave == 1);
                }

                if (currentWave == 1)
                {
                    await UniTask.NextFrame(cancellationToken: token);
                    await SceneLoadingController.CompleteStagePreparationAsync(token);

                    // 탐사 이벤트에서 예약한 버프·디버프는 로딩이 끝난 첫 웨이브부터 적용합니다.
                    explore.ApplyReservedBattleEffects(
                        PlayerManager.Instance.SafeInvoke(manager => manager.GetCurrentPlayer()));
                }
                stageState = StageState.Battle;
                // 겹쳐 나온 적은 등록될 때 전투에 합류하므로, 이미 싸우던 적의 행동을 다시 초기화하지 않습니다.
                if (isOverlapping == false)
                {
                    OnProcessBattle?.Invoke();
                }

                // 튜토리얼은 같은 무리를 다시 제시할 수 있어 전멸을 기다립니다.
                bool canOverlap = currentWave < currentStage.wave && explore.TutorialStep != TutorialStep.RecordEffect;
                int nextWaveThreshold = canOverlap
                    ? GetNextWaveThreshold(spawnManager.ActiveEnemyCount, waveOverlapRatio) : 0;

                // 💡 [핵심] 마지막 웨이브는 전멸까지, 그 전에는 남은 적이 기준 이하가 될 때까지 대기합니다.
                await UniTask.WaitUntil(() =>
                    spawnManager.ActiveEnemyCount <= nextWaveThreshold || spawnManager.ActivePlayerCount == 0,
                    cancellationToken: token);

                if (spawnManager.ActivePlayerCount == 0)
                {
                    isPlayerDead = true;
                    break; // 사망 시 즉시 루프 탈출
                }

                if (explore.TutorialStep == TutorialStep.RecordEffect && tutorial != null &&
                    tutorial.HasRecordEffectHit == false)
                {
                    // 레코드가 적용된 스킬을 적에게 사용하도록 같은 연습 무리를 다시 제시합니다.
                    continue;
                }

                currentWave++;
            }

            if (currentStage.wave <= 0)
            {
                await SceneLoadingController.CompleteStagePreparationAsync(token);
            }

            stageState = StageState.Result;
            if (isPlayerDead == false && explore.TutorialStep == TutorialStep.RecordEffect && tutorial != null)
            {
                await tutorial.WaitForRecordEffectAsync(token);
            }
            var player = PlayerManager.Instance.SafeInvoke(manager => manager.GetCurrentPlayer());
            if (player != null)
            {
                player.GetComponent<SkillComponent>().SafeInvoke(skills => skills.CancelCurrentSkill());
                EffectManager.Instance.SafeInvoke(manager => manager.UnregisterAllEffects(player));
            }

            // 결과 포장해서 던지기
            return new StageResult
            {
                IsSuccess = (isPlayerDead == false),
                IsPlayerDead = isPlayerDead,
                ClearedWave = currentWave - 1,
                DefeatedBoss = spawnManager.LastDefeatedBoss
            };
        }
        catch (OperationCanceledException)
        {
            Debug.Log("[StageManager] 스테이지 진행 취소됨");
            throw;
        }
    }

    /// <summary>
    /// 다음 웨이브를 부를 남은 적 수를 계산합니다. 소규모 웨이브도 겹치도록 최소 1기를 보장하되,
    /// 등장하자마자 다음 웨이브가 나오지 않게 전체 수보다는 작게 제한합니다.
    /// </summary>
    internal static int GetNextWaveThreshold(int enemyCount, float ratio)
    {
        if (ratio <= 0f || enemyCount <= 1)
        {
            return 0;
        }

        return Mathf.Clamp(Mathf.FloorToInt(enemyCount * ratio), 1, enemyCount - 1);
    }

    public void SetEnteredStage(StageInfo stage)
    {
        if (stage == null)
        {
            return;
        }

        currentStage = stage;
    }

}
