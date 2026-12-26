using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class BattleManager
    : Singleton<BattleManager>
{
    public event Action<GameObject, GameObject, DamageEvent> OnAnyAttackHit;
    public event Action<GameObject, GameObject, float> OnAnyAttackHitFinish;
    public event Action OnBattleStarted;
    public event Action OnBattleEnded;
    public event Action<GameObject, GameObject, BaseEffect> OnEffectApplied;

    public void NotifyEffectApplied(GameObject target, GameObject caster, BaseEffect effect)
    {
        OnEffectApplied?.Invoke(target, caster, effect);
    }
    public event Action<GameObject, GameObject, DamageEvent, float> OnAttackResolved;
    public bool IsInBattle
    {
        get
        {
            return bInBattle;
        }
    }
    public IReadOnlyList<Character> CurrentEnemies
    {
        get
        {
            return enemies.AsReadOnly();
        }
    }

    private event Action OnFinishBeginBattle;

    private List<Character> players = new List<Character>();
    private List<Character> enemies = new List<Character>();
    internal IReadOnlyList<Character> AimCandidates => enemies;
    private Dictionary<Character, List<Character>> battleTable;

    private bool bInBattle = false;
    protected override void Awake()
    {
        base.Awake();

        if (IsDuplicate)
        {
            return;
        }
    }

    protected override void Start()
    {
        battleTable = new Dictionary<Character, List<Character>>();

        base.Start();
    }

    protected override void SyncDataFromSingleton()
    {
        base.SyncDataFromSingleton();

        players = Instance.players;
        enemies = Instance.enemies;
        OnAnyAttackHit = Instance.OnAnyAttackHit;
        OnAnyAttackHitFinish = Instance.OnAnyAttackHitFinish;
        OnBattleStarted = Instance.OnBattleStarted;
        OnBattleEnded = Instance.OnBattleEnded;
        OnEffectApplied = Instance.OnEffectApplied;
        OnAttackResolved = Instance.OnAttackResolved;
        OnFinishBeginBattle = Instance.OnFinishBeginBattle;

        bInBattle = Instance.bInBattle;
        battleTable = Instance.battleTable;
    }

    private void OnEnable()
    {
        GameManager.Instance.OnBattleStage += OnBattle;
        GameManager.Instance.OnFinishStage += OutBattle;
    }

    private void OnDisable()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnBattleStage -= OnBattle;
            GameManager.Instance.OnFinishStage -= OutBattle;
        }
    }

    public void ResistEnemy(Character character)
    {
        enemies.Unique(character);

        // 이미 전투 중인 상태라면 등록하자마자 공격할 타겟을 지정한다.
        if (bInBattle)
        {
            TryAiToJoinBattle(character);
        }
    }

    public void UnreistEnemy(Character character)
    {
        enemies.Remove(character);
    }

    public int KillCurrentEnemiesForCheat()
    {
        int count = 0;
        // Death callbacks can unregister enemies while we are iterating.
        foreach (var character in enemies.ToArray())
        {
            if (character is Enemy enemy && enemy.KillForCheat())
            {
                count++;
            }
        }

        return count;
    }

    public void RegistPlayer(Character character)
    {
        players.Unique(character);
    }

    public void UnreistPlayer(Character character)
    {
        players.Remove(character);
    }

    public bool JoinBattle(Character player, Character enemy)
    {
        if (player == null || enemy == null)
        {
            Debug.LogError("JoinBattle 실패: player나 enemy가 null임");
            return false;
        }

        // 플레이어가 등록이 되지 않았다면 플레이어 등록
        if (battleTable != null && battleTable.ContainsKey(player) == false)
        {
            battleTable.Add(player, new List<Character>());
        }

        // 등록된 플레이어에 적들 리스트에서 추가
        if (battleTable != null && battleTable.TryGetValue(player, out List<Character> list))
        {
            list.Unique(enemy);
            return true;
        }

        return false;
    }

    public void OutBattle()
    {
        battleTable?.Clear();

        bInBattle = false;
        OnBattleEnded?.Invoke();
    }


    private Character GetPrioritizedPlayer()
    {
        return players.FirstOrDefault();
    }

    public void OnBattle()
    {
        bool starting = bInBattle == false;
        foreach (var p in players)
        {
            Debug.Log($"Player = {p}");
        }

        bInBattle = true;

        foreach (var enemy in enemies)
        {
            TryAiToJoinBattle(enemy);
        }

        if (starting)
        {
            OnBattleStarted?.Invoke();
        }
    }


    private void TryAiToJoinBattle(Character target)
    {
        if (target.TryGetComponent<AIBehaviourComponent>(out var ai))
        {
            ai.SetCanMove(false);

            Character player = GetPrioritizedPlayer();
            if (player == null)
            {
                return;
            }

            ai.SetTarget(player.gameObject);
            // 성공적으로 등록했으면 처리
            bool bResult = JoinBattle(player, target);
            if (bResult)
            {
                ai.SetCanMove(true);
            }
        }
    }

    public void NotifyAttackHit(GameObject attacker, GameObject target, DamageEvent evt)
    {
        OnAnyAttackHit?.Invoke(attacker, target, evt);
    }

    public void NotifyAttackHitFinish(GameObject attacker, GameObject target, float damage, DamageEvent damageEvent = null)
    {
        OnAnyAttackHitFinish?.Invoke(attacker, target, damage);
        OnAttackResolved?.Invoke(attacker, target, damageEvent, damage);
    }
}
