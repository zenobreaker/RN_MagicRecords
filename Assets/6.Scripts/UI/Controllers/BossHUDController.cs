using System;
using System.Collections.Generic;
using UnityEngine;

public class BossHUDController : MonoBehaviour
{
    [SerializeField] private SO_HUDHandler handler;
    [SerializeField] private GameObject hpbarPrefab;
    [SerializeField] private Transform container;

    private Dictionary<Character, BossGauageUI> bossHpMap = new();

    private void OnEnable()
    {
        handler.OnChangedBossHP_TowParam += UpdateBossHP;
        handler.OnChangedBossBreak += UpdateBossBreak;
    }


    private void OnDisable()
    {
        handler.OnChangedBossHP_TowParam -= UpdateBossHP;
        handler.OnChangedBossBreak -= UpdateBossBreak;
    }

    /// <summary>체력 게이지가 표시된 보스의 브레이크 게이지만 갱신합니다.</summary>
    private void UpdateBossBreak(Character boss, float ratio, bool isBroken)
    {
        if (boss != null && bossHpMap.TryGetValue(boss, out var gauge))
        {
            gauge.SafeInvoke(ui => ui.OnDrawBreakGauge(ratio, isBroken));
        }
    }

    private void UpdateBossHP(Character boss, float current, float max)
    {
        // 1. 등록되지 않은 보스라면 새로 생성
        if (bossHpMap.ContainsKey(boss) == false)
        {
            // 이미 쓰러져 체력바를 치운 보스는 다시 만들지 않습니다.
            if (current <= 0f)
            {
                return;
            }

            CreateNewBossHPBar(boss);
        }

        // 2. 해당 봇의 HP만 업데이트
        bossHpMap[boss].OnDrawBossGauge(boss, current, max);

        // 3. 다른 보스가 남아 있으면 쓰러진 보스의 체력바를 치웁니다. 마지막 보스는 연출이 끝날 때까지 유지합니다.
        if (current <= 0f && bossHpMap.Count > 1)
        {
            BossGauageUI gauge = bossHpMap[boss];
            bossHpMap.Remove(boss);
            gauge.SafeInvoke(ui => Destroy(ui.gameObject));
        }
    }

    private void CreateNewBossHPBar(Character boss)
    {
        var obj = Instantiate(hpbarPrefab, container);
        var hpBarUI = obj.GetComponent<BossGauageUI>();
        obj.GetComponentInChildren<BossEffectGroupUI>(true).SafeInvoke(ui => ui.SetBoss(boss));

        if (boss is Enemy enemy)
        {
            hpBarUI.SetName(boss.name);
        }

        bossHpMap.Add(boss, hpBarUI);
    }
}
