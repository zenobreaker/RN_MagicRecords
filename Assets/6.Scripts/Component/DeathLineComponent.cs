using System.Collections.Generic;
using UnityEngine;

/// <summary>쓰러질 때 낮은 확률로 짧은 대사를 남깁니다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Enemy))]
public sealed class DeathLineComponent : MonoBehaviour
{
    [SerializeField] private string textKey;
    [SerializeField, Tooltip("첫 대사 뒤에 차례로 보여 줄 대사입니다.")]
    private string[] followingKeys = System.Array.Empty<string>();
    [SerializeField, Range(0f, 1f)] private float chance = 0.1f;
    private Enemy owner;

    private void Awake()
    {
        owner = GetComponent<Enemy>();
    }

    private void OnEnable()
    {
        owner.OnDead += Speak;
    }

    private void OnDisable()
    {
        owner.OnDead -= Speak;
    }

    private void Speak(Character deadCharacter)
    {
        if (string.IsNullOrEmpty(textKey) || Random.value >= chance)
        {
            return;
        }

        var keys = new List<string>
        {
            textKey,
        };
        keys.AddRange(followingKeys);
        ToastLines.Show(keys);
    }
}
