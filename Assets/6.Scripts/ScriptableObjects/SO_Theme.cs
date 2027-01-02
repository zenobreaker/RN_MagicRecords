using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "SO_Theme", menuName = "Scriptable Objects/SO_Theme")]
public class SO_Theme : ScriptableObject
{
    [SerializeField] private string themeName = "";
    [SerializeField] private Sprite themeBgSpt;

    [Header("이 테마에서 나올 수 있는 맵 구조들")]
    [SerializeField] private List<GameObject> possibleRoomPrefabs;
    [Tooltip("보스전에서만 사용하는 맵입니다. 비워 두면 위 목록에서 무작위로 고릅니다.")]
    [SerializeField] private GameObject bossRoomPrefab;

    public GameObject BossRoomPrefab => bossRoomPrefab;

    public string GetThemeName
    {
        get
        {
            return themeName;
        }
    }
    public Sprite GetThemeSprite
    {
        get
        {
            return themeBgSpt;
        }
    }

    public List<GameObject> GetPossiblePrefabs
    {
        get
        {
            return possibleRoomPrefabs;
        }
    }

    public GameObject GetRoom(int idx)
    {
        if (idx >= possibleRoomPrefabs.Count)
        {
            return null;
        }

        return possibleRoomPrefabs[idx];
    }
}
