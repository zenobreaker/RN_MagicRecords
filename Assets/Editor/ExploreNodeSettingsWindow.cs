#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>탐사 노드 설정 에디터에 표시하는 이벤트 한 건의 정보입니다.</summary>
internal sealed class ExploreNodeEventRow
{
    public int id;
    public int chapter;
    public string displayName;
}

/// <summary>탐사 노드 설정 에디터에 표시하는 일반 전투 스테이지 한 건의 정보입니다.</summary>
internal sealed class ExploreNodeStageRow
{
    public int id;
    public int chapter;
    public string theme;
    public string groupText;
    public int wave;
    public MonsterGrade highestGrade;
}

/// <summary>탐사 노드 설정 에디터가 참고하는 스테이지, 이벤트, 몬스터 JSON 데이터를 읽어 보관합니다.</summary>
internal sealed class ExploreNodeEditorData
{
    private const string StageJsonPath = "Assets/98.Datas/stageInfoJson.json";
    private const string EventJsonPath = "Assets/98.Datas/eventList.json";
    private const string MonsterGroupJsonPath = "Assets/98.Datas/monsterGroupJson.json";
    private const string MonsterJsonPath = "Assets/98.Datas/monsterJsonData.json";
    private const string StringJsonPath = "Assets/98.Datas/stringData.json";

    private readonly List<ExploreNodeStageRow> combatStages = new();
    private readonly List<ExploreNodeEventRow> events = new();
    private readonly SortedSet<int> chapters = new();
    private readonly Dictionary<int, string> chapterNames = new();
    private readonly List<string> errors = new();

    public IReadOnlyCollection<int> Chapters
    {
        get
        {
            return chapters;
        }
    }

    public IReadOnlyList<string> Errors
    {
        get
        {
            return errors;
        }
    }

    /// <summary>JSON 데이터를 다시 읽습니다. 읽지 못한 파일은 오류 목록에 기록합니다.</summary>
    public void Load()
    {
        combatStages.Clear();
        events.Clear();
        chapters.Clear();
        chapterNames.Clear();
        errors.Clear();

        Dictionary<string, string> strings = LoadStrings();
        Dictionary<int, MonsterGrade> monsterGrades = LoadMonsterGrades();
        Dictionary<int, List<int>> groupMonsters = LoadMonsterGroups();
        LoadStages(monsterGrades, groupMonsters);
        LoadEvents(strings);
        LoadChapterNames();
    }

    /// <summary>챕터 이름을 반환합니다. 이름이 없으면 빈 문자열입니다.</summary>
    public string GetChapterName(int chapter)
    {
        if (chapterNames.TryGetValue(chapter, out string chapterName))
        {
            return chapterName;
        }

        return string.Empty;
    }

    /// <summary>챕터의 일반 전투 스테이지 목록을 반환합니다. chapter가 null이면 전체 목록입니다.</summary>
    public List<ExploreNodeStageRow> GetCombatStages(int? chapter)
    {
        List<ExploreNodeStageRow> result = new();
        foreach (ExploreNodeStageRow row in combatStages)
        {
            if (chapter.HasValue == false || row.chapter == chapter.Value)
            {
                result.Add(row);
            }
        }

        return result;
    }

    /// <summary>
    /// 챕터에서 등장 가능한 활성 이벤트 목록을 반환합니다. 공통 이벤트(챕터 0)를 포함하며 chapter가 null이면 전체 목록입니다.
    /// </summary>
    public List<ExploreNodeEventRow> GetEventPool(int? chapter)
    {
        List<ExploreNodeEventRow> result = new();
        foreach (ExploreNodeEventRow row in events)
        {
            if (chapter.HasValue == false)
            {
                result.Add(row);
                continue;
            }

            // EventDataBase.GetRandomEventID와 같은 규칙으로 후보를 구성한다.
            bool isCommon = row.chapter == 0;
            bool isChapterEvent = chapter.Value > 0 && row.chapter == chapter.Value;
            if (isCommon || isChapterEvent)
            {
                result.Add(row);
            }
        }

        return result;
    }

    /// <summary>경로의 TextAsset을 불러오고 없으면 같은 이름의 에셋을 찾습니다.</summary>
    private static TextAsset LoadTextAsset(string path)
    {
        TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
        if (asset != null)
        {
            return asset;
        }

        // 데이터 폴더가 옮겨진 경우 파일 이름으로 다시 찾는다.
        string fileName = System.IO.Path.GetFileNameWithoutExtension(path);
        foreach (string guid in AssetDatabase.FindAssets($"{fileName} t:TextAsset"))
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(assetPath) == fileName)
            {
                return AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
            }
        }

        return null;
    }

    /// <summary>JSON 파일을 지정 타입으로 파싱하고 실패하면 오류 목록에 기록합니다.</summary>
    private T ParseJson<T>(string path) where T : class
    {
        TextAsset asset = LoadTextAsset(path);
        if (asset == null)
        {
            errors.Add($"{path} 파일을 찾을 수 없습니다.");
            return null;
        }

        try
        {
            return JsonUtility.FromJson<T>(asset.text);
        }
        catch (Exception exception)
        {
            errors.Add($"{path} 파싱 실패: {exception.Message}");
            return null;
        }
    }

    /// <summary>문자열 키와 한국어 텍스트 표를 만듭니다.</summary>
    private Dictionary<string, string> LoadStrings()
    {
        Dictionary<string, string> result = new();
        StringDataAllData root = ParseJson<StringDataAllData>(StringJsonPath);
        if (root?.stringData == null)
        {
            return result;
        }

        foreach (StringDataJson row in root.stringData)
        {
            if (row == null || string.IsNullOrEmpty(row.key))
            {
                continue;
            }

            string text = string.IsNullOrWhiteSpace(row.kr) ? row.en : row.kr;
            result.TryAdd(row.key, text);
        }

        return result;
    }

    /// <summary>몬스터 ID별 등급 표를 만듭니다.</summary>
    private Dictionary<int, MonsterGrade> LoadMonsterGrades()
    {
        Dictionary<int, MonsterGrade> result = new();
        MonsterJsonAllData root = ParseJson<MonsterJsonAllData>(MonsterJsonPath);
        if (root?.monsterJsonData == null)
        {
            return result;
        }

        foreach (MonsterJson row in root.monsterJsonData)
        {
            if (row == null)
            {
                continue;
            }

            result[(int)row.monsterID] = (MonsterGrade)row.monsterGrade;
        }

        return result;
    }

    /// <summary>몬스터 그룹 ID별 몬스터 ID 목록을 만듭니다.</summary>
    private Dictionary<int, List<int>> LoadMonsterGroups()
    {
        Dictionary<int, List<int>> result = new();
        MonsterGroupJsonAllData root = ParseJson<MonsterGroupJsonAllData>(MonsterGroupJsonPath);
        if (root?.monsterGroupJson == null)
        {
            return result;
        }

        foreach (MonsterGroupJson row in root.monsterGroupJson)
        {
            if (row == null)
            {
                continue;
            }

            if (result.TryGetValue(row.id, out List<int> monsterIds) == false)
            {
                monsterIds = new List<int>();
                result.Add(row.id, monsterIds);
            }

            monsterIds.AddRange(ParseIds(row.monsterID));
        }

        return result;
    }

    /// <summary>스테이지 데이터에서 챕터 목록과 일반 전투 스테이지 목록을 만듭니다.</summary>
    private void LoadStages(Dictionary<int, MonsterGrade> monsterGrades, Dictionary<int, List<int>> groupMonsters)
    {
        StageInfoJsonAllData root = ParseJson<StageInfoJsonAllData>(StageJsonPath);
        if (root?.stageInfoJson == null)
        {
            return;
        }

        foreach (StageInfoJson row in root.stageInfoJson)
        {
            if (row == null)
            {
                continue;
            }

            chapters.Add(row.chapter);

            // StageDataBase와 같이 보스가 아닌 스테이지는 일반 전투 후보로 취급한다.
            if ((StageType)row.stageType == StageType.Boss_Combat)
            {
                continue;
            }

            List<int> groupIds = ParseIds(row.groupIds);
            combatStages.Add(new ExploreNodeStageRow
            {
                id = row.id,
                chapter = row.chapter,
                theme = row.theme,
                groupText = string.Join(", ", groupIds),
                wave = row.wave,
                highestGrade = GetHighestGrade(groupIds, monsterGrades, groupMonsters)
            });
        }

        combatStages.Sort((left, right) => left.id.CompareTo(right.id));
    }

    /// <summary>이벤트 데이터에서 활성 이벤트 목록을 만듭니다.</summary>
    private void LoadEvents(Dictionary<string, string> strings)
    {
        EventInfoJsonRoot root = ParseJson<EventInfoJsonRoot>(EventJsonPath);
        if (root?.eventList == null)
        {
            return;
        }

        foreach (EventInfoJson row in root.eventList)
        {
            // EventDataBase와 같이 ID가 있는 행만 이벤트 본문으로 보고 활성 이벤트만 후보에 넣는다.
            if (row == null || row.id <= 0 || row.event_is_active == 0)
            {
                continue;
            }

            string displayName = row.name;
            if (string.IsNullOrEmpty(row.name) == false && strings.TryGetValue(row.name, out string text))
            {
                displayName = text;
            }

            events.Add(new ExploreNodeEventRow
            {
                id = row.id,
                chapter = row.chapter,
                displayName = displayName
            });
        }

        events.Sort((left, right) => left.id.CompareTo(right.id));
    }

    /// <summary>SO_ChapterData에서 챕터 이름을 읽습니다.</summary>
    private void LoadChapterNames()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:SO_ChapterData"))
        {
            SO_ChapterData chapterData = AssetDatabase.LoadAssetAtPath<SO_ChapterData>(AssetDatabase.GUIDToAssetPath(guid));
            if (chapterData == null)
            {
                continue;
            }

            foreach (int chapter in chapters)
            {
                string chapterName = chapterData.GetChapterName(chapter);
                if (string.IsNullOrEmpty(chapterName) == false)
                {
                    chapterNames.TryAdd(chapter, chapterName);
                }
            }
        }
    }

    /// <summary>몬스터 그룹에 포함된 몬스터 중 가장 높은 등급을 반환합니다.</summary>
    private static MonsterGrade GetHighestGrade(
        List<int> groupIds,
        Dictionary<int, MonsterGrade> monsterGrades,
        Dictionary<int, List<int>> groupMonsters)
    {
        MonsterGrade highest = MonsterGrade.NONE;
        foreach (int groupId in groupIds)
        {
            if (groupMonsters.TryGetValue(groupId, out List<int> monsterIds) == false)
            {
                continue;
            }

            foreach (int monsterId in monsterIds)
            {
                if (monsterGrades.TryGetValue(monsterId, out MonsterGrade grade) && grade > highest)
                {
                    highest = grade;
                }
            }
        }

        return highest;
    }

    /// <summary>쉼표로 구분된 ID 문자열을 정수 목록으로 변환합니다. 잘못된 값은 무시합니다.</summary>
    private static List<int> ParseIds(string csv)
    {
        List<int> result = new();
        if (string.IsNullOrWhiteSpace(csv))
        {
            return result;
        }

        foreach (string token in csv.Split(','))
        {
            if (int.TryParse(token.Trim(), out int value))
            {
                result.Add(value);
            }
        }

        return result;
    }
}

/// <summary>탐사 맵의 챕터별 노드 수, 이벤트 확률, 엘리트 확률을 편집하는 에디터 창입니다.</summary>
public sealed class ExploreNodeSettingsWindow : EditorWindow
{
    private const string WindowTitle = "Explore Node Settings";
    private const string DefaultAssetPath = "Assets/10.ScriptableObjects/ExploreNodeSettings.asset";
    private const int DefaultSelection = -1;
    private const float ChapterListWidth = 200f;

    // SO_ExploreNodeSettings, ExploreChapterNodeSettings의 직렬화 필드 이름
    private const string DefaultSettingsField = "defaultSettings";
    private const string ChaptersField = "chapters";
    private const string ChapterField = "chapter";
    private const string LevelCountField = "levelCount";
    private const string MinBranchField = "minBranchCount";
    private const string MaxBranchField = "maxBranchCount";
    private const string EventChanceField = "eventChance";
    private const string EventMinLevelField = "eventMinLevel";
    private const string EventWeightsField = "eventWeights";
    private const string EventIdField = "eventId";
    private const string WeightField = "weight";
    private const string EliteChanceField = "eliteChance";
    private const string EliteMinLevelField = "eliteMinLevel";
    private const string EliteStageIdsField = "eliteStageIds";
    private const string GameSettingsLinkField = "exploreNodeSettings";

    private static readonly Color StartColor = new(0.5f, 0.5f, 0.5f, 0.35f);
    private static readonly Color NormalColor = new(0.3f, 0.55f, 0.9f, 0.35f);
    private static readonly Color ShopColor = new(0.9f, 0.75f, 0.25f, 0.4f);
    private static readonly Color BossColor = new(0.9f, 0.3f, 0.3f, 0.4f);

    [SerializeField] private SO_ExploreNodeSettings settings;
    [SerializeField] private int selectedIndex = DefaultSelection;

    private readonly ExploreNodeEditorData data = new();
    private SerializedObject serializedSettings;
    private SO_GameSettings gameSettings;
    private Vector2 chapterScroll;
    private Vector2 detailScroll;
    private string eventSearch = string.Empty;
    private bool showStructure = true;
    private bool showEvents = true;
    private bool showElite = true;
    private bool showSummary = true;
    private GUIStyle previewLabelStyle;

    /// <summary>탐사 노드 설정 에디터 창을 엽니다.</summary>
    [MenuItem("Tools/Explore/Node Settings")]
    public static void Open()
    {
        ExploreNodeSettingsWindow window = GetWindow<ExploreNodeSettingsWindow>(WindowTitle);
        window.Show();
    }

    /// <summary>지정한 설정 에셋을 선택한 상태로 창을 엽니다.</summary>
    public static void Open(SO_ExploreNodeSettings target)
    {
        ExploreNodeSettingsWindow window = GetWindow<ExploreNodeSettingsWindow>(WindowTitle);
        window.SetSettings(target);
        window.Show();
    }

    /// <summary>창이 활성화될 때 데이터와 설정 에셋을 불러옵니다.</summary>
    private void OnEnable()
    {
        minSize = new Vector2(760f, 520f);
        Undo.undoRedoPerformed += OnUndoRedo;
        Reload();
    }

    /// <summary>창이 비활성화될 때 이벤트 구독을 해제합니다.</summary>
    private void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndoRedo;
    }

    /// <summary>실행 취소 후 바뀐 설정 값을 즉시 다시 그립니다.</summary>
    private void OnUndoRedo()
    {
        Repaint();
    }

    /// <summary>창에 포커스가 오면 SO_GameSettings 연결 상태를 갱신합니다.</summary>
    private void OnFocus()
    {
        gameSettings = FindGameSettings();
    }

    /// <summary>프로젝트 에셋이 바뀌면 SO_GameSettings 연결 상태를 갱신합니다.</summary>
    private void OnProjectChange()
    {
        gameSettings = FindGameSettings();
        Repaint();
    }

    /// <summary>JSON 데이터와 설정 에셋을 다시 불러옵니다.</summary>
    private void Reload()
    {
        data.Load();
        gameSettings = FindGameSettings();
        if (settings == null)
        {
            SetSettings(FindSettingsAsset());
        }
        else
        {
            SetSettings(settings);
        }
    }

    /// <summary>편집할 설정 에셋을 지정합니다.</summary>
    private void SetSettings(SO_ExploreNodeSettings target)
    {
        if (settings != target)
        {
            selectedIndex = DefaultSelection;
        }

        settings = target;
        serializedSettings = null;
        if (settings != null)
        {
            serializedSettings = new SerializedObject(settings);
        }
    }

    /// <summary>창 전체를 그립니다.</summary>
    private void OnGUI()
    {
        DrawToolbar();
        DrawDataErrors();

        if (settings == null)
        {
            DrawCreateGuide();
            return;
        }

        if (serializedSettings == null || serializedSettings.targetObject != settings)
        {
            serializedSettings = new SerializedObject(settings);
        }

        serializedSettings.Update();
        SerializedProperty chapters = serializedSettings.FindProperty(ChaptersField);
        if (selectedIndex >= chapters.arraySize)
        {
            selectedIndex = DefaultSelection;
        }

        EditorGUILayout.BeginHorizontal();
        DrawChapterList(chapters);
        DrawDetail(chapters);
        EditorGUILayout.EndHorizontal();

        serializedSettings.ApplyModifiedProperties();
    }

    #region Toolbar

    /// <summary>설정 에셋 선택, 연결 상태, 새로고침 툴바를 그립니다.</summary>
    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        EditorGUI.BeginChangeCheck();
        SO_ExploreNodeSettings picked = (SO_ExploreNodeSettings)EditorGUILayout.ObjectField(
            settings,
            typeof(SO_ExploreNodeSettings),
            false,
            GUILayout.Width(260f));
        if (EditorGUI.EndChangeCheck())
        {
            SetSettings(picked);
            CommitAndExitGUI();
        }

        GUILayout.FlexibleSpace();
        DrawLinkStatus();

        if (GUILayout.Button("데이터 새로고침", EditorStyles.toolbarButton, GUILayout.Width(100f)))
        {
            Reload();
            CommitAndExitGUI();
        }

        EditorGUILayout.EndHorizontal();
    }

    /// <summary>SO_GameSettings 연결 상태와 연결 버튼을 그립니다.</summary>
    private void DrawLinkStatus()
    {
        if (settings == null)
        {
            return;
        }

        if (gameSettings == null)
        {
            GUILayout.Label("SO_GameSettings 에셋 없음", EditorStyles.miniLabel);
            return;
        }

        if (gameSettings.ExploreNodeSettings == settings)
        {
            GUILayout.Label("게임에 적용 중 (SO_GameSettings 연결됨)", EditorStyles.miniLabel);
            return;
        }

        if (GUILayout.Button("SO_GameSettings에 연결", EditorStyles.toolbarButton, GUILayout.Width(140f)))
        {
            LinkToGameSettings(settings);
            GUIUtility.ExitGUI();
        }
    }

    /// <summary>JSON 데이터 로드 오류를 표시합니다.</summary>
    private void DrawDataErrors()
    {
        foreach (string error in data.Errors)
        {
            EditorGUILayout.HelpBox(error, MessageType.Warning);
        }
    }

    /// <summary>설정 에셋이 없을 때 생성 안내를 그립니다.</summary>
    private void DrawCreateGuide()
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.HelpBox(
            "탐사 노드 설정 에셋이 없습니다. 생성하면 스테이지 데이터의 챕터마다 기본 규칙(6단계, 단계당 2~3개, 이벤트 25%)이 추가되고 " +
            "SO_GameSettings에 연결됩니다. 연결 전에는 기존 고정 규칙으로 맵이 생성됩니다.",
            MessageType.Info);

        if (GUILayout.Button("설정 에셋 생성", GUILayout.Height(28f)))
        {
            CreateSettingsAsset();
            GUIUtility.ExitGUI();
        }
    }

    #endregion

    #region Chapter List

    /// <summary>왼쪽 챕터 목록과 추가/삭제 버튼을 그립니다.</summary>
    private void DrawChapterList(SerializedProperty chapters)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(ChapterListWidth));
        EditorGUILayout.LabelField("챕터", EditorStyles.boldLabel);

        chapterScroll = EditorGUILayout.BeginScrollView(chapterScroll);
        DrawChapterButton("기본값 (미지정 챕터)", DefaultSelection);

        HashSet<int> usedChapters = new();
        for (int i = 0; i < chapters.arraySize; i++)
        {
            int chapter = chapters.GetArrayElementAtIndex(i).FindPropertyRelative(ChapterField).intValue;
            string label = $"챕터 {chapter}";
            string chapterName = data.GetChapterName(chapter);
            if (string.IsNullOrEmpty(chapterName) == false)
            {
                label += $" - {chapterName}";
            }

            // 같은 챕터가 두 번 이상 있으면 런타임은 첫 항목만 사용한다.
            if (usedChapters.Add(chapter) == false)
            {
                label += " (중복)";
            }

            DrawChapterButton(label, i);
        }

        EditorGUILayout.EndScrollView();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("추가"))
        {
            selectedIndex = AddChapter(serializedSettings, GetNextChapterNumber(chapters));
            CommitAndExitGUI();
        }

        using (new EditorGUI.DisabledScope(selectedIndex == DefaultSelection))
        {
            if (GUILayout.Button("삭제"))
            {
                RemoveSelectedChapter(chapters);
            }
        }

        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("데이터의 챕터 모두 추가"))
        {
            AddMissingDataChapters(chapters);
            CommitAndExitGUI();
        }

        EditorGUILayout.EndVertical();
    }

    /// <summary>챕터 선택 버튼 하나를 그립니다.</summary>
    private void DrawChapterButton(string label, int index)
    {
        bool selected = selectedIndex == index;
        bool clicked = GUILayout.Toggle(selected, label, "Button");
        if (clicked && selected == false)
        {
            selectedIndex = index;
            GUI.FocusControl(null);
            CommitAndExitGUI();
        }
    }

    /// <summary>추가할 챕터 번호를 정합니다. 데이터에 있고 아직 없는 챕터를 우선합니다.</summary>
    private int GetNextChapterNumber(SerializedProperty chapters)
    {
        HashSet<int> used = GetUsedChapters(chapters);
        foreach (int chapter in data.Chapters)
        {
            if (used.Contains(chapter) == false)
            {
                return chapter;
            }
        }

        int next = 1;
        while (used.Contains(next))
        {
            next++;
        }

        return next;
    }

    /// <summary>이미 설정된 챕터 번호 목록을 반환합니다.</summary>
    private static HashSet<int> GetUsedChapters(SerializedProperty chapters)
    {
        HashSet<int> used = new();
        for (int i = 0; i < chapters.arraySize; i++)
        {
            used.Add(chapters.GetArrayElementAtIndex(i).FindPropertyRelative(ChapterField).intValue);
        }

        return used;
    }

    /// <summary>스테이지 데이터에 있지만 설정에 없는 챕터를 모두 추가합니다.</summary>
    private void AddMissingDataChapters(SerializedProperty chapters)
    {
        HashSet<int> used = GetUsedChapters(chapters);
        foreach (int chapter in data.Chapters)
        {
            if (used.Contains(chapter))
            {
                continue;
            }

            AddChapter(serializedSettings, chapter);
        }
    }

    /// <summary>기본값을 복사한 챕터 설정을 추가하고 추가된 인덱스를 반환합니다.</summary>
    private static int AddChapter(SerializedObject target, int chapter)
    {
        SerializedProperty chapters = target.FindProperty(ChaptersField);
        SerializedProperty source = target.FindProperty(DefaultSettingsField);
        int index = chapters.arraySize;
        chapters.InsertArrayElementAtIndex(index);

        SerializedProperty element = chapters.GetArrayElementAtIndex(index);
        element.boxedValue = source.boxedValue;
        element.FindPropertyRelative(ChapterField).intValue = chapter;
        return index;
    }

    /// <summary>선택한 챕터 설정을 확인 후 삭제합니다.</summary>
    private void RemoveSelectedChapter(SerializedProperty chapters)
    {
        if (selectedIndex < 0 || selectedIndex >= chapters.arraySize)
        {
            return;
        }

        int chapter = chapters.GetArrayElementAtIndex(selectedIndex).FindPropertyRelative(ChapterField).intValue;
        bool confirmed = EditorUtility.DisplayDialog(
            "챕터 설정 삭제",
            $"챕터 {chapter} 설정을 삭제할까요? 삭제하면 이 챕터는 기본값 규칙을 사용합니다.",
            "삭제",
            "취소");
        if (confirmed)
        {
            chapters.DeleteArrayElementAtIndex(selectedIndex);
            selectedIndex = Mathf.Min(selectedIndex, chapters.arraySize - 1);
            GUI.FocusControl(null);
        }

        // 모달 대화상자 이후 남은 GUI 패스를 중단해 레이아웃 그룹 불일치를 막는다.
        serializedSettings.ApplyModifiedProperties();
        GUIUtility.ExitGUI();
    }

    #endregion

    #region Detail

    /// <summary>선택한 챕터 설정의 상세 편집 영역을 그립니다.</summary>
    private void DrawDetail(SerializedProperty chapters)
    {
        EditorGUILayout.BeginVertical();
        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);

        bool isDefault = selectedIndex == DefaultSelection;
        SerializedProperty target = isDefault
            ? serializedSettings.FindProperty(DefaultSettingsField)
            : chapters.GetArrayElementAtIndex(selectedIndex);

        int? chapter = null;
        if (isDefault)
        {
            EditorGUILayout.LabelField("기본값", EditorStyles.largeLabel);
            EditorGUILayout.HelpBox(
                "챕터별 설정이 없는 챕터에 적용됩니다. 이벤트와 엘리트 목록은 전체 데이터를 표시하며, 실제 맵 생성 시에는 해당 챕터의 후보만 사용됩니다.",
                MessageType.None);
        }
        else
        {
            SerializedProperty chapterProperty = target.FindPropertyRelative(ChapterField);
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(chapterProperty, new GUIContent("챕터 번호"));
            if (EditorGUI.EndChangeCheck())
            {
                // 챕터가 바뀌면 아래 이벤트/스테이지 목록 행 수가 달라진다.
                CommitAndExitGUI();
            }

            chapter = chapterProperty.intValue;
        }

        DrawValidation(target, chapter, chapters);

        EditorGUILayout.Space(4f);
        showStructure = EditorGUILayout.BeginFoldoutHeaderGroup(showStructure, "노드 구성");
        if (showStructure)
        {
            DrawStructureSection(target);
        }

        EditorGUILayout.EndFoldoutHeaderGroup();

        showEvents = EditorGUILayout.BeginFoldoutHeaderGroup(showEvents, "이벤트 노드");
        if (showEvents)
        {
            DrawEventSection(target, chapter);
        }

        EditorGUILayout.EndFoldoutHeaderGroup();

        showElite = EditorGUILayout.BeginFoldoutHeaderGroup(showElite, "엘리트 스테이지");
        if (showElite)
        {
            DrawEliteSection(target, chapter);
        }

        EditorGUILayout.EndFoldoutHeaderGroup();

        showSummary = EditorGUILayout.BeginFoldoutHeaderGroup(showSummary, "단계별 예상 등장 비율");
        if (showSummary)
        {
            DrawSummarySection(target, chapter);
        }

        EditorGUILayout.EndFoldoutHeaderGroup();

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    /// <summary>설정과 데이터가 맞지 않는 항목을 경고로 표시합니다.</summary>
    private void DrawValidation(SerializedProperty target, int? chapter, SerializedProperty chapters)
    {
        int levelCount = target.FindPropertyRelative(LevelCountField).intValue;
        int lastNormalLevel = levelCount - ExploreChapterNodeSettings.FixedLevelCount;
        float eventChance = target.FindPropertyRelative(EventChanceField).floatValue;
        float eliteChance = target.FindPropertyRelative(EliteChanceField).floatValue;
        int eventMinLevel = target.FindPropertyRelative(EventMinLevelField).intValue;
        int eliteMinLevel = target.FindPropertyRelative(EliteMinLevelField).intValue;
        SerializedProperty eliteIds = target.FindPropertyRelative(EliteStageIdsField);

        if (chapter.HasValue)
        {
            int duplicateCount = 0;
            for (int i = 0; i < chapters.arraySize; i++)
            {
                if (chapters.GetArrayElementAtIndex(i).FindPropertyRelative(ChapterField).intValue == chapter.Value)
                {
                    duplicateCount++;
                }
            }

            if (duplicateCount > 1)
            {
                EditorGUILayout.HelpBox(
                    $"챕터 {chapter.Value} 설정이 {duplicateCount}개 있습니다. 맵 생성 시 목록의 첫 번째 항목만 사용됩니다.",
                    MessageType.Error);
            }

            if (data.GetCombatStages(chapter).Count == 0)
            {
                EditorGUILayout.HelpBox(
                    $"스테이지 데이터에 챕터 {chapter.Value}의 일반 전투 스테이지가 없습니다.",
                    MessageType.Warning);
            }
        }

        if (eventChance > 0f && GetEventPoolTotalWeight(target, chapter) <= 0f)
        {
            EditorGUILayout.HelpBox(
                "등장 가능한 이벤트가 없거나 모든 가중치가 0입니다. 이벤트로 뽑힌 노드는 일반 전투로 대체됩니다.",
                MessageType.Warning);
        }

        if (eventChance > 0f && eventMinLevel > lastNormalLevel)
        {
            EditorGUILayout.HelpBox(
                "이벤트 등장 시작 단계가 일반 단계 범위를 벗어나 이벤트 노드가 생성되지 않습니다.",
                MessageType.Info);
        }

        int eliteInPool = CountEliteInPool(eliteIds, chapter);
        int combatInPool = data.GetCombatStages(chapter).Count;
        if (eliteChance > 0f && eliteInPool == 0)
        {
            EditorGUILayout.HelpBox(
                "엘리트 확률이 설정되었지만 이 챕터에 지정된 엘리트 스테이지가 없어 일반 전투만 등장합니다.",
                MessageType.Warning);
        }

        if (eliteChance > 0f && eliteMinLevel > lastNormalLevel)
        {
            EditorGUILayout.HelpBox(
                "엘리트 등장 시작 단계가 일반 단계 범위를 벗어나 엘리트 스테이지가 생성되지 않습니다.",
                MessageType.Info);
        }

        if (chapter.HasValue && combatInPool > 0 && eliteInPool >= combatInPool)
        {
            EditorGUILayout.HelpBox(
                "챕터의 모든 일반 전투 스테이지가 엘리트로 지정되었습니다. 일반 전투 노드에도 엘리트 스테이지가 배정됩니다.",
                MessageType.Warning);
        }
    }

    /// <summary>단계 수와 단계당 노드 수 편집 영역을 그립니다.</summary>
    private void DrawStructureSection(SerializedProperty target)
    {
        SerializedProperty levelCountProperty = target.FindPropertyRelative(LevelCountField);
        SerializedProperty minBranchProperty = target.FindPropertyRelative(MinBranchField);
        SerializedProperty maxBranchProperty = target.FindPropertyRelative(MaxBranchField);

        EditorGUILayout.IntSlider(
            levelCountProperty,
            ExploreChapterNodeSettings.MinLevelCount,
            ExploreChapterNodeSettings.MaxLevelCount,
            new GUIContent("전체 단계 수", "시작, 상점, 보스 단계를 포함한 맵의 열 수입니다."));

        int minBranch = minBranchProperty.intValue;
        int maxBranch = maxBranchProperty.intValue;

        EditorGUI.BeginChangeCheck();
        minBranch = EditorGUILayout.IntSlider(
            new GUIContent("단계당 최소 노드 수", "일반 단계 한 열에 배치되는 최소 노드 수입니다."),
            minBranch,
            ExploreChapterNodeSettings.MinBranchLimit,
            ExploreChapterNodeSettings.MaxBranchLimit);
        if (EditorGUI.EndChangeCheck())
        {
            minBranchProperty.intValue = minBranch;
            if (maxBranch < minBranch)
            {
                maxBranchProperty.intValue = minBranch;
            }
        }

        EditorGUI.BeginChangeCheck();
        maxBranch = EditorGUILayout.IntSlider(
            new GUIContent("단계당 최대 노드 수", "일반 단계 한 열에 배치되는 최대 노드 수입니다."),
            maxBranchProperty.intValue,
            ExploreChapterNodeSettings.MinBranchLimit,
            ExploreChapterNodeSettings.MaxBranchLimit);
        if (EditorGUI.EndChangeCheck())
        {
            maxBranchProperty.intValue = maxBranch;
            if (minBranchProperty.intValue > maxBranch)
            {
                minBranchProperty.intValue = maxBranch;
            }
        }

        int levelCount = levelCountProperty.intValue;
        int normalLevels = levelCount - ExploreChapterNodeSettings.FixedLevelCount;
        int minTotal = ExploreChapterNodeSettings.FixedLevelCount + normalLevels * minBranchProperty.intValue;
        int maxTotal = ExploreChapterNodeSettings.FixedLevelCount + normalLevels * maxBranchProperty.intValue;
        EditorGUILayout.LabelField(
            "생성 노드 수",
            $"{minTotal} ~ {maxTotal}개 (일반 단계 {normalLevels}개 + 시작/상점/보스)");

        DrawStructurePreview(levelCount, minBranchProperty.intValue, maxBranchProperty.intValue);
        EditorGUILayout.Space(6f);
    }

    /// <summary>단계별 노드 구성을 한 줄 미리보기로 그립니다.</summary>
    private void DrawStructurePreview(int levelCount, int minBranch, int maxBranch)
    {
        previewLabelStyle ??= new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true
        };

        Rect area = GUILayoutUtility.GetRect(0f, 40f, GUILayout.ExpandWidth(true));
        float cellWidth = Mathf.Min(72f, area.width / Mathf.Max(1, levelCount));
        for (int level = 0; level < levelCount; level++)
        {
            Rect cell = new(area.x + level * cellWidth + 1f, area.y, cellWidth - 2f, area.height);
            string label;
            Color color;
            if (level == 0)
            {
                label = "시작";
                color = StartColor;
            }
            else if (level == levelCount - 1)
            {
                label = "보스";
                color = BossColor;
            }
            else if (level == levelCount - 2)
            {
                label = "상점";
                color = ShopColor;
            }
            else
            {
                string count = minBranch == maxBranch ? $"{minBranch}" : $"{minBranch}~{maxBranch}";
                label = $"{level}단계\n{count}개";
                color = NormalColor;
            }

            EditorGUI.DrawRect(cell, color);
            GUI.Label(cell, label, previewLabelStyle);
        }
    }

    /// <summary>이벤트 노드 확률과 이벤트별 가중치 표를 그립니다.</summary>
    private void DrawEventSection(SerializedProperty target, int? chapter)
    {
        int lastNormalLevel = GetLastNormalLevel(target);
        DrawPercentSlider(
            target.FindPropertyRelative(EventChanceField),
            "이벤트 노드 확률",
            "일반 단계 노드가 이벤트 노드가 될 확률입니다.");
        EditorGUILayout.IntSlider(
            target.FindPropertyRelative(EventMinLevelField),
            1,
            Mathf.Max(1, lastNormalLevel),
            new GUIContent("등장 시작 단계", "이 단계부터 이벤트 노드가 등장합니다. 시작 노드는 0단계입니다."));

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("이벤트별 등장 가중치", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            "이벤트 노드가 정해진 뒤 어떤 이벤트가 나올지 결정합니다. 가중치 0은 등장하지 않으며 목록에 없는 값은 기본 1입니다.",
            EditorStyles.wordWrappedMiniLabel);

        SerializedProperty weights = target.FindPropertyRelative(EventWeightsField);
        List<ExploreNodeEventRow> pool = data.GetEventPool(chapter);
        float totalWeight = GetEventPoolTotalWeight(target, chapter);

        EditorGUI.BeginChangeCheck();
        eventSearch = EditorGUILayout.TextField("검색", eventSearch);
        if (EditorGUI.EndChangeCheck())
        {
            CommitAndExitGUI();
        }

        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("ID", GUILayout.Width(50f));
        GUILayout.Label("구분", GUILayout.Width(56f));
        GUILayout.Label("이름", GUILayout.ExpandWidth(true));
        GUILayout.Label("가중치", GUILayout.Width(64f));
        GUILayout.Label(chapter.HasValue ? "확률" : "확률(전체)", GUILayout.Width(70f));
        EditorGUILayout.EndHorizontal();

        if (pool.Count == 0)
        {
            EditorGUILayout.LabelField("등장 가능한 활성 이벤트가 없습니다.", EditorStyles.miniLabel);
        }

        foreach (ExploreNodeEventRow row in pool)
        {
            if (MatchesSearch(row) == false)
            {
                continue;
            }

            float weight = GetEventWeight(weights, row.id);
            float percent = totalWeight > 0f ? weight / totalWeight * 100f : 0f;

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(row.id.ToString(), GUILayout.Width(50f));
            GUILayout.Label(row.chapter == 0 ? "공통" : $"챕터 {row.chapter}", GUILayout.Width(56f));
            GUILayout.Label(new GUIContent(row.displayName, row.displayName), GUILayout.ExpandWidth(true), GUILayout.MinWidth(80f));

            EditorGUI.BeginChangeCheck();
            float newWeight = EditorGUILayout.FloatField(weight, GUILayout.Width(64f));
            if (EditorGUI.EndChangeCheck())
            {
                SetEventWeight(weights, row.id, Mathf.Max(0f, newWeight));
            }

            GUILayout.Label($"{percent:0.#}%", GUILayout.Width(70f));
            EditorGUILayout.EndHorizontal();
        }

        DrawOrphanEventWeights(weights, pool);

        EditorGUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("가중치 모두 기본값(1)", GUILayout.Width(150f)))
        {
            weights.ClearArray();
            CommitAndExitGUI();
        }

        EditorGUILayout.EndHorizontal();
        EditorGUILayout.Space(6f);
    }

    /// <summary>이벤트가 검색어와 일치하는지 확인합니다.</summary>
    private bool MatchesSearch(ExploreNodeEventRow row)
    {
        if (string.IsNullOrWhiteSpace(eventSearch))
        {
            return true;
        }

        string keyword = eventSearch.Trim();
        if (row.id.ToString().Contains(keyword))
        {
            return true;
        }

        return row.displayName != null &&
            row.displayName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>후보에 없는 이벤트의 가중치 항목을 표시하고 제거할 수 있게 합니다.</summary>
    private void DrawOrphanEventWeights(SerializedProperty weights, List<ExploreNodeEventRow> pool)
    {
        HashSet<int> poolIds = new();
        foreach (ExploreNodeEventRow row in pool)
        {
            poolIds.Add(row.id);
        }

        for (int i = weights.arraySize - 1; i >= 0; i--)
        {
            int eventId = weights.GetArrayElementAtIndex(i).FindPropertyRelative(EventIdField).intValue;
            if (poolIds.Contains(eventId))
            {
                continue;
            }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.HelpBox($"이벤트 {eventId}는 이 챕터에 등장하지 않거나 비활성 상태라 가중치가 사용되지 않습니다.", MessageType.None);
            if (GUILayout.Button("제거", GUILayout.Width(50f), GUILayout.Height(38f)))
            {
                weights.DeleteArrayElementAtIndex(i);
                CommitAndExitGUI();
            }

            EditorGUILayout.EndHorizontal();
        }
    }

    /// <summary>엘리트 확률과 엘리트 스테이지 지정 표를 그립니다.</summary>
    private void DrawEliteSection(SerializedProperty target, int? chapter)
    {
        int lastNormalLevel = GetLastNormalLevel(target);
        DrawPercentSlider(
            target.FindPropertyRelative("erosionChance"),
            "괴이 침식 확률",
            "우회 가능한 전투가 있는 단계마다 최대 한 곳에 침식이 발생합니다.");
        EditorGUILayout.IntSlider(
            target.FindPropertyRelative("erosionMinLevel"),
            1,
            Mathf.Max(1, lastNormalLevel),
            new GUIContent("침식 시작 단계"));
        EditorGUILayout.Space(4f);
        DrawPercentSlider(
            target.FindPropertyRelative(EliteChanceField),
            "엘리트 확률",
            "전투 노드가 엘리트 스테이지가 될 확률입니다.");
        EditorGUILayout.IntSlider(
            target.FindPropertyRelative(EliteMinLevelField),
            1,
            Mathf.Max(1, lastNormalLevel),
            new GUIContent("등장 시작 단계", "이 단계부터 엘리트 스테이지가 등장합니다. 시작 노드는 0단계입니다."));

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("엘리트 스테이지 지정", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            "체크한 스테이지는 엘리트 확률로만 등장하고 일반 전투 후보에서 제외됩니다. 아무것도 체크하지 않으면 기존처럼 모든 전투 스테이지가 균등하게 등장합니다.",
            EditorStyles.wordWrappedMiniLabel);

        SerializedProperty eliteIds = target.FindPropertyRelative(EliteStageIdsField);
        List<ExploreNodeStageRow> stages = data.GetCombatStages(chapter);

        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("엘리트", GUILayout.Width(44f));
        GUILayout.Label("ID", GUILayout.Width(50f));
        GUILayout.Label("챕터", GUILayout.Width(40f));
        GUILayout.Label("테마", GUILayout.Width(80f));
        GUILayout.Label("몬스터 그룹", GUILayout.ExpandWidth(true));
        GUILayout.Label("웨이브", GUILayout.Width(44f));
        GUILayout.Label("최고 등급", GUILayout.Width(64f));
        EditorGUILayout.EndHorizontal();

        if (stages.Count == 0)
        {
            EditorGUILayout.LabelField("표시할 일반 전투 스테이지가 없습니다.", EditorStyles.miniLabel);
        }

        foreach (ExploreNodeStageRow stage in stages)
        {
            bool isElite = ContainsInt(eliteIds, stage.id);

            EditorGUILayout.BeginHorizontal();
            bool toggled = EditorGUILayout.Toggle(isElite, GUILayout.Width(44f));
            GUILayout.Label(stage.id.ToString(), GUILayout.Width(50f));
            GUILayout.Label(stage.chapter.ToString(), GUILayout.Width(40f));
            GUILayout.Label(stage.theme, GUILayout.Width(80f));
            GUILayout.Label(stage.groupText, GUILayout.ExpandWidth(true), GUILayout.MinWidth(60f));
            GUILayout.Label(stage.wave.ToString(), GUILayout.Width(44f));
            GUILayout.Label(stage.highestGrade.ToString(), GUILayout.Width(64f));
            EditorGUILayout.EndHorizontal();

            if (toggled != isElite)
            {
                SetIntListValue(eliteIds, stage.id, toggled);
            }
        }

        DrawOrphanEliteIds(eliteIds, stages);

        EditorGUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        if (GUILayout.Button(new GUIContent("몬스터 등급으로 자동 지정", "ELITE 이상 등급 몬스터가 포함된 스테이지를 엘리트로 지정합니다."), GUILayout.Width(170f)))
        {
            foreach (ExploreNodeStageRow stage in stages)
            {
                SetIntListValue(eliteIds, stage.id, stage.highestGrade >= MonsterGrade.ELITE);
            }
        }

        if (GUILayout.Button("모두 해제", GUILayout.Width(80f)))
        {
            foreach (ExploreNodeStageRow stage in stages)
            {
                SetIntListValue(eliteIds, stage.id, false);
            }
        }

        EditorGUILayout.EndHorizontal();
        EditorGUILayout.Space(6f);
    }

    /// <summary>후보에 없는 엘리트 스테이지 ID를 표시하고 제거할 수 있게 합니다.</summary>
    private void DrawOrphanEliteIds(SerializedProperty eliteIds, List<ExploreNodeStageRow> stages)
    {
        HashSet<int> stageIds = new();
        foreach (ExploreNodeStageRow stage in stages)
        {
            stageIds.Add(stage.id);
        }

        for (int i = eliteIds.arraySize - 1; i >= 0; i--)
        {
            int stageId = eliteIds.GetArrayElementAtIndex(i).intValue;
            if (stageIds.Contains(stageId))
            {
                continue;
            }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.HelpBox($"스테이지 {stageId}는 이 챕터의 일반 전투 스테이지가 아니라 사용되지 않습니다.", MessageType.None);
            if (GUILayout.Button("제거", GUILayout.Width(50f), GUILayout.Height(38f)))
            {
                eliteIds.DeleteArrayElementAtIndex(i);
                CommitAndExitGUI();
            }

            EditorGUILayout.EndHorizontal();
        }
    }

    /// <summary>단계별 이벤트/엘리트/일반 전투 예상 비율을 표시합니다.</summary>
    private void DrawSummarySection(SerializedProperty target, int? chapter)
    {
        int levelCount = target.FindPropertyRelative(LevelCountField).intValue;
        int minBranch = target.FindPropertyRelative(MinBranchField).intValue;
        int maxBranch = target.FindPropertyRelative(MaxBranchField).intValue;
        float eventChance = target.FindPropertyRelative(EventChanceField).floatValue;
        float eliteChance = target.FindPropertyRelative(EliteChanceField).floatValue;
        int eventMinLevel = target.FindPropertyRelative(EventMinLevelField).intValue;
        int eliteMinLevel = target.FindPropertyRelative(EliteMinLevelField).intValue;

        // 런타임과 같이 이벤트 후보가 없으면 전투로, 엘리트 후보가 없으면 일반 전투로 대체된다.
        bool hasEvent = GetEventPoolTotalWeight(target, chapter) > 0f;
        int eliteInPool = CountEliteInPool(target.FindPropertyRelative(EliteStageIdsField), chapter);
        bool hasElite = eliteInPool > 0;
        int combatInPool = data.GetCombatStages(chapter).Count;
        // 챕터의 전투 스테이지가 모두 엘리트면 일반 전투 노드도 엘리트 스테이지로 대체된다.
        bool allElite = chapter.HasValue && combatInPool > 0 && eliteInPool >= combatInPool;
        float averageBranch = (minBranch + maxBranch) * 0.5f;

        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("단계", GUILayout.Width(60f));
        GUILayout.Label("이벤트", GUILayout.Width(70f));
        GUILayout.Label("엘리트", GUILayout.Width(70f));
        GUILayout.Label("일반 전투", GUILayout.Width(70f));
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();

        float expectedEvent = 0f;
        float expectedElite = 0f;
        float expectedNormal = 0f;
        int lastNormalLevel = levelCount - ExploreChapterNodeSettings.FixedLevelCount;
        for (int level = 1; level <= lastNormalLevel; level++)
        {
            float eventRate = hasEvent && level >= eventMinLevel ? eventChance : 0f;
            float eliteRate = 0f;
            if (allElite)
            {
                eliteRate = 1f - eventRate;
            }
            else if (hasElite && level >= eliteMinLevel)
            {
                eliteRate = (1f - eventRate) * eliteChance;
            }

            float normalRate = Mathf.Max(0f, 1f - eventRate - eliteRate);

            expectedEvent += eventRate * averageBranch;
            expectedElite += eliteRate * averageBranch;
            expectedNormal += normalRate * averageBranch;

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label($"{level}단계", GUILayout.Width(60f));
            GUILayout.Label($"{eventRate * 100f:0.#}%", GUILayout.Width(70f));
            GUILayout.Label($"{eliteRate * 100f:0.#}%", GUILayout.Width(70f));
            GUILayout.Label($"{normalRate * 100f:0.#}%", GUILayout.Width(70f));
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.Space(2f);
        EditorGUILayout.LabelField(
            $"맵 하나당 평균 생성 수: 이벤트 {expectedEvent:0.0}개, 엘리트 {expectedElite:0.0}개, 일반 전투 {expectedNormal:0.0}개",
            EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(6f);
    }

    #endregion

    #region Helpers

    /// <summary>목록 행 수가 바뀌는 입력 직후 변경을 적용하고 남은 GUI 패스를 중단합니다.</summary>
    private void CommitAndExitGUI()
    {
        serializedSettings?.ApplyModifiedProperties();
        GUIUtility.ExitGUI();
    }

    /// <summary>0~1 확률 값을 퍼센트 슬라이더로 편집합니다.</summary>
    private static void DrawPercentSlider(SerializedProperty property, string label, string tooltip)
    {
        EditorGUI.BeginChangeCheck();
        float percent = EditorGUILayout.Slider(new GUIContent($"{label} (%)", tooltip), property.floatValue * 100f, 0f, 100f);
        if (EditorGUI.EndChangeCheck())
        {
            // 0.1% 단위로 저장해 슬라이더 조작 시 긴 소수점이 남지 않게 한다.
            property.floatValue = Mathf.Round(percent * 10f) / 1000f;
        }
    }

    /// <summary>일반 단계의 마지막 단계 번호를 반환합니다.</summary>
    private static int GetLastNormalLevel(SerializedProperty target)
    {
        int levelCount = target.FindPropertyRelative(LevelCountField).intValue;
        return levelCount - ExploreChapterNodeSettings.FixedLevelCount;
    }

    /// <summary>챕터 이벤트 후보의 가중치 합을 반환합니다.</summary>
    private float GetEventPoolTotalWeight(SerializedProperty target, int? chapter)
    {
        SerializedProperty weights = target.FindPropertyRelative(EventWeightsField);
        float total = 0f;
        foreach (ExploreNodeEventRow row in data.GetEventPool(chapter))
        {
            total += GetEventWeight(weights, row.id);
        }

        return total;
    }

    /// <summary>챕터 전투 스테이지 중 엘리트로 지정된 수를 반환합니다.</summary>
    private int CountEliteInPool(SerializedProperty eliteIds, int? chapter)
    {
        int count = 0;
        foreach (ExploreNodeStageRow stage in data.GetCombatStages(chapter))
        {
            if (ContainsInt(eliteIds, stage.id))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>직렬화된 가중치 목록에서 이벤트 가중치를 찾습니다. 없으면 기본값입니다.</summary>
    private static float GetEventWeight(SerializedProperty weights, int eventId)
    {
        for (int i = 0; i < weights.arraySize; i++)
        {
            SerializedProperty element = weights.GetArrayElementAtIndex(i);
            if (element.FindPropertyRelative(EventIdField).intValue != eventId)
            {
                continue;
            }

            float weight = element.FindPropertyRelative(WeightField).floatValue;
            if (float.IsNaN(weight) || float.IsInfinity(weight))
            {
                return 0f;
            }

            return Mathf.Max(0f, weight);
        }

        return ExploreChapterNodeSettings.DefaultEventWeight;
    }

    /// <summary>이벤트 가중치를 설정하고 항목이 없으면 추가합니다.</summary>
    private static void SetEventWeight(SerializedProperty weights, int eventId, float weight)
    {
        for (int i = 0; i < weights.arraySize; i++)
        {
            SerializedProperty element = weights.GetArrayElementAtIndex(i);
            if (element.FindPropertyRelative(EventIdField).intValue == eventId)
            {
                element.FindPropertyRelative(WeightField).floatValue = weight;
                return;
            }
        }

        int index = weights.arraySize;
        weights.InsertArrayElementAtIndex(index);
        SerializedProperty added = weights.GetArrayElementAtIndex(index);
        added.FindPropertyRelative(EventIdField).intValue = eventId;
        added.FindPropertyRelative(WeightField).floatValue = weight;
    }

    /// <summary>정수 목록 프로퍼티에 값이 있는지 확인합니다.</summary>
    private static bool ContainsInt(SerializedProperty list, int value)
    {
        for (int i = 0; i < list.arraySize; i++)
        {
            if (list.GetArrayElementAtIndex(i).intValue == value)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>정수 목록 프로퍼티에 값을 추가하거나 제거합니다.</summary>
    private static void SetIntListValue(SerializedProperty list, int value, bool include)
    {
        if (include)
        {
            if (ContainsInt(list, value))
            {
                return;
            }

            int index = list.arraySize;
            list.InsertArrayElementAtIndex(index);
            list.GetArrayElementAtIndex(index).intValue = value;
            return;
        }

        for (int i = list.arraySize - 1; i >= 0; i--)
        {
            if (list.GetArrayElementAtIndex(i).intValue == value)
            {
                list.DeleteArrayElementAtIndex(i);
            }
        }
    }

    #endregion

    #region Asset

    /// <summary>Resources의 SO_GameSettings 에셋을 찾습니다.</summary>
    private static SO_GameSettings FindGameSettings()
    {
        SO_GameSettings resourcesAsset = Resources.Load<SO_GameSettings>(nameof(SO_GameSettings));
        if (resourcesAsset != null)
        {
            return resourcesAsset;
        }

        foreach (string guid in AssetDatabase.FindAssets("t:SO_GameSettings"))
        {
            SO_GameSettings asset = AssetDatabase.LoadAssetAtPath<SO_GameSettings>(AssetDatabase.GUIDToAssetPath(guid));
            if (asset != null)
            {
                return asset;
            }
        }

        return null;
    }

    /// <summary>연결된 설정 에셋을 우선 찾고 없으면 프로젝트에서 찾습니다.</summary>
    private SO_ExploreNodeSettings FindSettingsAsset()
    {
        if (gameSettings != null && gameSettings.ExploreNodeSettings != null)
        {
            return gameSettings.ExploreNodeSettings;
        }

        foreach (string guid in AssetDatabase.FindAssets("t:SO_ExploreNodeSettings"))
        {
            SO_ExploreNodeSettings asset = AssetDatabase.LoadAssetAtPath<SO_ExploreNodeSettings>(AssetDatabase.GUIDToAssetPath(guid));
            if (asset != null)
            {
                return asset;
            }
        }

        return null;
    }

    /// <summary>설정 에셋을 생성하고 데이터의 챕터를 추가한 뒤 SO_GameSettings에 연결합니다.</summary>
    private void CreateSettingsAsset()
    {
        string path = AssetDatabase.GenerateUniqueAssetPath(DefaultAssetPath);
        SO_ExploreNodeSettings asset = CreateInstance<SO_ExploreNodeSettings>();
        AssetDatabase.CreateAsset(asset, path);

        // 스테이지 데이터에 있는 챕터마다 기본값을 복사한 설정을 만든다.
        SerializedObject serializedAsset = new(asset);
        foreach (int chapter in data.Chapters)
        {
            AddChapter(serializedAsset, chapter);
        }

        serializedAsset.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();

        SetSettings(asset);
        LinkToGameSettings(asset);
        EditorGUIUtility.PingObject(asset);
    }

    /// <summary>설정 에셋을 SO_GameSettings에 연결합니다.</summary>
    private void LinkToGameSettings(SO_ExploreNodeSettings asset)
    {
        gameSettings = FindGameSettings();
        if (gameSettings == null)
        {
            EditorUtility.DisplayDialog(
                "SO_GameSettings 없음",
                "Resources/SO_GameSettings 에셋을 찾을 수 없어 연결하지 못했습니다.",
                "확인");
            return;
        }

        SerializedObject serializedGameSettings = new(gameSettings);
        SerializedProperty link = serializedGameSettings.FindProperty(GameSettingsLinkField);
        if (link == null)
        {
            Debug.LogError("[ExploreNodeSettings] SO_GameSettings에 exploreNodeSettings 필드가 없습니다.");
            return;
        }

        link.objectReferenceValue = asset;
        serializedGameSettings.ApplyModifiedProperties();
        AssetDatabase.SaveAssetIfDirty(gameSettings);
    }

    #endregion
}
#endif
