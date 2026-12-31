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

        List<int> spawnList = data.CreateSpawnList();
        if (spawnList.Count == 0)
        {
            return;
        }

        var tcs = new UniTaskCompletionSource();
        int totalToSpawn = spawnList.Count;
        int spawnedCount = 0;
        var spawnedPerPoint = new int[spawnPoints.Count];

        foreach (var id in spawnList)
        {
            token.ThrowIfCancellationRequested();
            int idx = PickLeastUsedPoint(spawnedPerPoint);
            int orderAtPoint = spawnedPerPoint[idx]++;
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

                    npc.transform.position = GetSpreadPosition(spawnPoints[idx].position, orderAtPoint);
                    SetupSpawnedNPC(npc, id, isEnemy, data.healthMultiplier);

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

    /// <summary>가장 적게 쓴 스폰 지점 중 하나를 무작위로 고릅니다. 덩치 큰 보스들이 한곳에 몰리지 않게 합니다.</summary>
    private static int PickLeastUsedPoint(int[] spawnedPerPoint)
    {
        int minimum = Mathf.Min(spawnedPerPoint);
        int candidateCount = 0;
        int picked = 0;
        for (int i = 0; i < spawnedPerPoint.Length; i++)
        {
            if (spawnedPerPoint[i] != minimum)
            {
                continue;
            }

            candidateCount++;
            if (Random.Range(0, candidateCount) == 0)
            {
                picked = i;
            }
        }

        return picked;
    }

    /// <summary>같은 지점에 여러 마리가 나올 때 겹치지 않도록 주변으로 벌립니다. 벽 너머나 이동할 수 없는 곳은 쓰지 않습니다.</summary>
    private static Vector3 GetSpreadPosition(Vector3 origin, int order)
    {
        if (order == 0 || NavMesh.SamplePosition(origin, out NavMeshHit center, 1f, NavMesh.AllAreas) == false)
        {
            return origin;
        }

        // 황금각으로 돌리면 몇 마리가 나와도 고르게 퍼집니다.
        const float goldenAngle = 137.5f;
        const float spacing = 1.1f;
        Vector3 offset = Quaternion.Euler(0f, goldenAngle * order, 0f) * Vector3.forward * (spacing * Mathf.Sqrt(order));
        if (NavMesh.SamplePosition(center.position + offset, out NavMeshHit spread, 0.5f, NavMesh.AllAreas) == false ||
            NavMesh.Raycast(center.position, spread.position, out _, NavMesh.AllAreas))
        {
            return origin;
        }

        return spread.position;
    }

    /// <summary>스폰한 NPC에 능력치와 등급을 적용하고 전투 목록에 등록한 뒤 활성화합니다.</summary>
    private Enemy SetupSpawnedNPC(GameObject npc, int id, bool isEnemy, float healthMultiplier, float healthOverride = 0f)
    {
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        if (enemyLayer != -1 && isEnemy)
        {
            SetLayerRecursively(npc, enemyLayer);
        }

        MonsterStatData statData = AppManager.Instance.SafeInvoke(v => v.GetMonsterStatData(id));
        if (isEnemy && statData != null)
        {
            // 능력치 조회는 복사본을 반환하므로 이번 스폰에만 적용됩니다.
            statData.hp = healthOverride > 0f ? healthOverride : statData.hp * healthMultiplier;
        }

        if (npc.TryGetComponent<Enemy>(out Enemy enemy))
        {
            spawnedEnemies.Add(enemy);
            enemy.SetSpawner(this);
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
        return enemy;
    }

    /// <summary>
    /// 전투 중 적 한 기를 추가로 등장시킵니다. 웨이브 종료 조건에 포함되며, 등장시키지 못하면 null을 반환합니다.
    /// healthOverride가 0보다 크면 데이터의 체력 대신 사용합니다.
    /// </summary>
    public Enemy SpawnReinforcement(int monsterID, Vector3 position, Quaternion rotation, float healthOverride = 0f)
    {
        // 마지막 적이 쓰러져 웨이브가 끝난 뒤에는 추가하지 않습니다.
        if (ActivePlayerCount == 0 || ActiveEnemyCount == 0)
        {
            return null;
        }

        if (NavMesh.SamplePosition(position, out NavMeshHit hit, 2f, NavMesh.AllAreas) == false)
        {
            return null;
        }

        GameObject npc = ObjectPooler.DeferredSpawnFromPool($"NPC_{monsterID}", hit.position, rotation);
        if (npc == null)
        {
            return null;
        }

        return SetupSpawnedNPC(npc, monsterID, true, 1f, healthOverride);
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
