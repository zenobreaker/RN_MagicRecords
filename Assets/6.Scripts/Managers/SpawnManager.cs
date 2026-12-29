using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

public class SpawnObject
{
    public string spawnTag;
    public Vector3 spawnPos;
    public Quaternion spawnQuat;

    public void Spawn()
    {
        ObjectPooler.DeferredSpawnFromPool(spawnTag, spawnPos, spawnQuat);
    }
}


public sealed class SpawnManager : MonoBehaviour
{
    public SO_PlayerObjects soPlayerObject;
    public SO_NPCObjects soNpcObject;

    private List<Character> spawnedPlayers = new();
    private List<Character> spawnedEnemies = new();

    public event Action OnAllPlayersDead;
    public event Action OnAllEnemiesDead;

    // 💡 StageManager가 대기할 때 사용할 프로퍼티 추가
    public int ActivePlayerCount
    {
        get
        {
            return spawnedPlayers.Count;
        }
    }
    public int ActiveEnemyCount
    {
        get
        {
            return spawnedEnemies.Count;
        }
    }

    /// <summary>이번 스테이지에서 마지막으로 처치한 보스</summary>
    public Enemy LastDefeatedBoss
    {
        get;
        private set;
    }

    private void Awake()
    {
        if (soPlayerObject != null)
        {
            soPlayerObject.Init();
        }

        if (soNpcObject != null)
        {
            soNpcObject.Init();
        }
    }

    // 플레이어 스폰 비동기 래퍼
    public UniTask SpawnCharacterAsync(int id, List<Transform> points, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        SpawnCharacter(id, points);

        return UniTask.CompletedTask;
    }
    public void SpawnCharacter(int id, List<Transform> spawnPoints)
    {
        if (spawnPoints == null || spawnPoints.Count <= 0)
        {
#if UNITY_EDITOR
            Debug.Log($"<color=red>Spawn Point Don't exist</color>");
#endif
            return;
        }

#if UNITY_EDITOR
        Debug.Log($"Spawn Player");
#endif

        //TODO : 여러 캐릭터를 조작해야하면 여기를 수정
        GameObject playerObj = soPlayerObject.GetPlayerObject(id);
        if (playerObj != null)
        {
            var playerGO = Instantiate(playerObj, spawnPoints[0].position, spawnPoints[0].rotation);

            // Connect Camera
            if (Camera.main != null && Camera.main.TryGetComponent<CinemachineCamera>(out var cc))
            {
                cc.Target.TrackingTarget = playerGO.transform;
            }

            if (playerGO.TryGetComponent<Player>(out var player))
            {
                var tutorialExplore = AppManager.Instance.SafeInvoke(app => app.GetExploreManager());
                if (tutorialExplore.SafeInvoke(explore => explore.IsTutorialStage))
                {
                    player.GetComponent<WeaponComponent>().SafeInvoke(weapon => weapon.SuppressInitialEquip());
                    player.SetCombatInputEnabled(false);
                }

                // Char ID
                player.CharID = id;
                PlayerManager.Instance.SafeInvoke(v => v.SetCurrentPlayer(player));

                var setup = AppManager.Instance.GetExploreManager().CurrentSetupData;
                int jobID = setup.SelectedClassId;
                player.JobID = jobID;
                playerGO.AddComponent<ExplorePassiveOwner>().JobID = jobID;

                // Setting Skills
                player.SetActiveSkills();

                // Setting Status
                player.SetStatus();

                // 장전 패시브가 현재 무기의 공격 이벤트에 연결될 수 있도록 먼저 장착합니다.
                player.SetEquipments();
                AppManager.Instance.SafeInvoke(v => v.OnAcquire(jobID, player));
                AppManager.Instance.SafeInvoke(v => v.OnAcquire(Constants.GLOBAL_RECORD_JOB_ID, player));

                // Setting Passive Status
                AppManager.Instance.SafeInvoke(v => v.OnApplyStaticEffct(jobID, player));
                AppManager.Instance.SafeInvoke(v => v.OnApplyStaticEffct(Constants.GLOBAL_RECORD_JOB_ID, player));

                // 기본 능력치와 레코드 적용 후 이번 탐사에서 선택한 드론 효과를 추가합니다.
                AppManager.Instance.SafeInvoke(app => app.GetExploreManager())
                    .SafeInvoke(explore => explore.ApplyMemoryDrone(player));

                // Recalculate Status
                if (player.TryGetComponent<StatusComponent>(out var status))
                {
                    status.RefreshAllStatus();
                }

                // Add to List
                spawnedPlayers.Add(player);

                // Dead Event
                player.OnDead += OnPlayerDead;

                BattleManager.Instance.SafeInvoke(v => v.RegistPlayer(player));
            }
        }
    }

    // 💡 풀러 콜백을 기다려주는 진짜 비동기 NPC 스폰 함수!
    public async UniTask SpawnNPCAsync(int groupID, List<Transform> spawnPoints, bool isEnemy, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (spawnPoints == null || spawnPoints.Count <= 0)
        {
            throw new InvalidOperationException("NPC spawn points are missing.");
        }

        MonsterGroupData data = AppManager.Instance.GetGroupData(groupID);
        if (data == null)
        {
            throw new InvalidOperationException($"Monster group {groupID} is missing.");
        }

        if (data.monsterIDs.Count == 0)
        {
            return;
        }

        var tcs = new UniTaskCompletionSource();
        int totalToSpawn = data.monsterIDs.Count;
        int spawnedCount = 0;

        foreach (var id in data.monsterIDs)
        {
            token.ThrowIfCancellationRequested();
            int idx = Random.Range(0, spawnPoints.Count);
            string tag = $"NPC_{id}";

            ObjectPooler.DeferredSpawnWithCallback(tag, spawnPoints[idx], (npc) =>
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (npc == null)
                    {
                        throw new InvalidOperationException($"Pool {tag} returned no NPC.");
                    }

                    int enemyLayer = LayerMask.NameToLayer("Enemy");
                    if (enemyLayer != -1 && isEnemy)
                    {
                        SetLayerRecursively(npc, enemyLayer);
                    }

                    MonsterStatData statData = AppManager.Instance.SafeInvoke(v => v.GetMonsterStatData(id));
                    if (isEnemy && statData != null)
                    {
                        // 능력치 조회는 복사본을 반환하므로 이 그룹의 스폰에만 적용됩니다.
                        statData.hp *= data.healthMultiplier;
                    }
                    if (npc.TryGetComponent<Enemy>(out Enemy enemy))
                    {
                        spawnedEnemies.Add(enemy);
                        enemy.SetStatData(statData);

                        if (AppManager.Instance != null)
                        {
                            enemy.SetGrade(AppManager.Instance.SafeInvoke(v => v.GetMonsterData(id)));
                        }

                        enemy.OnDead += OnEnemyDead;

                        if (enemy.TryGetComponent<NavMeshAgent>(out var agent))
                        {
                            agent.enabled = true;
                        }

                        BattleManager.Instance.SafeInvoke(v => v.ResistEnemy(enemy));

                    }

                    if (npc.TryGetComponent<StateComponent>(out StateComponent component))
                    {
                        component.SetIdleMode();
                    }

                    ObjectPooler.FinishSpawn(npc);

                    spawnedCount++;
                    if (spawnedCount >= totalToSpawn)
                    {
                        tcs.TrySetResult(); // 스폰 완료!
                    }
                }
                catch (OperationCanceledException)
                {
                    tcs.TrySetCanceled(token);

                }
                catch (Exception error)
                {
                    tcs.TrySetException(error);

                }
            });
        }

        await tcs.Task.AttachExternalCancellation(token);
    }

    public void ResetStageSpawns()
    {
        foreach (var player in spawnedPlayers)
        {
            if (player != null)
            {
                player.OnDead -= OnPlayerDead;
            }
        }

        foreach (var enemy in spawnedEnemies)
        {
            if (enemy != null)
            {
                enemy.OnDead -= OnEnemyDead;
            }
        }

        LastDefeatedBoss = null;
        spawnedPlayers.Clear();
        spawnedEnemies.Clear();
    }

    public void OnEndSpawn()
    {
    }

    private void OnPlayerDead(Character player)
    {
        spawnedPlayers.Remove(player);

        if (spawnedPlayers.Count == 0)
        {
            OnAllPlayersDead?.Invoke();
        }
    }

    private void OnEnemyDead(Character enemy)
    {
        spawnedEnemies.Remove(enemy);
        if (enemy is Enemy defeated && defeated.Boss)
        {
            LastDefeatedBoss = defeated;
        }

        if (spawnedEnemies.Count == 0)
        {
            OnAllEnemiesDead?.Invoke();
        }
    }

    // 자식 오브젝트들까지 모조리 레이어를 바꿔주는 마법의 헬퍼 함수
    private void SetLayerRecursively(GameObject obj, int newLayer)
    {
        if (obj == null)
        {
            return;
        }

        obj.layer = newLayer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, newLayer);
        }
    }
}
