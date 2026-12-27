using UnityEngine;

/// <summary>효과(보호막, 빙결 등)가 유지되는 동안 대상을 따라다니고, 효과가 사라지면 풀로 돌아가는 연출입니다.</summary>
[DisallowMultipleComponent]
public sealed class EffectBoundVisual : MonoBehaviour
{
    private EffectComponent effects;
    private BaseEffect effect;

    /// <summary>풀에서 연출을 꺼내 대상에게 이미 적용된 효과에 묶습니다.</summary>
    public static void Spawn(string poolTag, GameObject target, BaseEffect effect)
    {
        if (string.IsNullOrEmpty(poolTag) || target == null || effect == null ||
            target.TryGetComponent<EffectComponent>(out var component) == false ||
            component.HasEffect(effect.ID) != effect)
        {
            return;
        }

        GameObject instance = ObjectPooler.DeferredSpawnFromPool(poolTag, target.transform.position, Quaternion.identity);
        if (instance == null)
        {
            return;
        }

        if (instance.TryGetComponent<EffectBoundVisual>(out var visual))
        {
            visual.effects = component;
            visual.effect = effect;
        }
        ObjectPooler.FinishSpawn(instance);
    }

    /// <summary>대상의 위치를 따라가며 효과의 종료를 확인합니다.</summary>
    private void LateUpdate()
    {
        if (effects == null || effects.gameObject.activeInHierarchy == false || effects.HasEffect(effect.ID) != effect)
        {
            gameObject.SetActive(false);
            return;
        }

        transform.position = effects.transform.position;
    }

    private void OnDisable()
    {
        effects = null;
        effect = null;
        ObjectPooler.ReturnToPool(gameObject);
    }
}
