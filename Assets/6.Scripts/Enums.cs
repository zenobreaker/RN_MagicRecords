using Unity.Behavior;


//TODO: 확장성을 위하여 enum이 아닌 string으로 처리해보기
public enum SkillSlot
{
    Default = 0,

    SLOT1 = 100,
    SLOT2,
    SLOT3,
    SLOT4,
    MAX = SLOT4 + 1,
    SubAction = 77,
}

///////////////////////////////////////////////////////////////////////////////
/// Monster Grade
public enum MonsterGrade
{
    NONE = 0, NORMAL = 1, ELITE, BOSS
};

///////////////////////////////////////////////////////////////////////////////
//  Language
public enum LanguageType
{
    KR, EN
}

///////////////////////////////////////////////////////////////////////////////
//  Record UI Type
public enum RecordUIMode
{
    DRAFT,          // 새로운 레코드를 획득하는 모드
    SELECT_OWNED,    // 보유 중인 레코드를 선택하는 모드 (아카이브 보관용)
    SELECT_SAVED,   // 지난 회차에 저장한 레코드 선택하는 모드
    DELETE,         // 선택한 레코드를 제거하는 모드
    VIEW,           // 오로직 보여주기만 하는 모드
}

///////////////////////////////////////////////////////////////////////////////
//  Exlplore
public enum ExploreState
{
    NONE,
    READY, // 탐사 선택 직후
    ON_EXPLORE, // 탐사 메인 씬
    IN_STAGE,   // 실제 전투
    STAGE_CLEAR, // 전투 종료 및 보상 획득 시점
    EXPLORE_FINISH,     // 탐사 전체 종료
}

///////////////////////////////////////////////////////////////////////////////
// Node State
public enum MapNodeState
{
    Locked,     // 선택 불가 (다른 분기점이거나 아직 못 가는 미래)
    Selectable, // 선택 가능 (현재 노드에서 갈 수 있는 다음 노드)
    Current,    // 현재 내 위치
    Cleared     // 이미 지나온 과거의 노드
}

///////////////////////////////////////////////////////////////////////////////
//  StageType
[System.Serializable]
public enum StageType
{
    None = 0,
    Combat,
    Event,
    Shop,
    Boss_Combat,
}

///////////////////////////////////////////////////////////////////////////////
//  ItemCategory
[System.Serializable]
public enum ItemCategory
{
    NONE,
    CURRENCY = 1,       // 화폐
    EQUIPMENT = 2,      // 장비
    INGREDIANT,         // 재료
    MAX,
}

///////////////////////////////////////////////////////////////////////////////
//  Currency
public enum CurrencyType
{
    NONE,
    GOLD,
    DIAMOND,
    EXPOLORE_COIN,
    MEMORY_FRAGMENT,
}

///////////////////////////////////////////////////////////////////////////////
//  Reward
public enum RewardType
{
    NONE,
    ITEM,
    RECORD,
    EXP,
}

///////////////////////////////////////////////////////////////////////////////
//  Status
public enum StatusType
{
    NONE = 0,
    ATTACK = 1,
    DEFENSE = 2,
    ATTACKSPEED = 3,
    MOVESPEED = 4,
    CRIT_RATIO = 5,
    CRIT_DMG = 6,

    HEALTH,
    HEALTH_REGEN,
    DAMAGE_BONUS,
    BASIC_DAMAGE_BONUS,
    HEALING_BONUS,
    CAST_SPEED_BONUS,
    CHARGE_TIME_REDUCTION,
    CRIT_OVERFLOW,
    DAMAGE_REDUCTION,
    INCOMING_DAMAGE_BONUS,
    ENERGY_GAIN_BONUS,
    MANA_REGEN_BONUS,

    MAX,
}

///////////////////////////////////////////////////////////////////////////////
//  Damage
// Serialized legacy values are retained for DOT classification and animation tables.
public enum DamageType
{
    NORMAL = 0,
    STRONG,
    KNOCKBACK,
    DOWN,
    AIRBORNE,
    DOT_BLEED,
    DOT_BURN,
    DOT_POISON,

    DOT_HATERD,

    MAX
}

public enum HitReactionType
{
    None = 0,
    Light = 1,
    Heavy = 2,
    Knockback = 3,
}

[System.Flags]
public enum HitReactionResistance
{
    None = 0,
    Light = 1 << 0,
    Heavy = 1 << 1,
    Knockback = 1 << 2,
    All = Light | Heavy | Knockback,
}


///////////////////////////////////////////////////////////////////////////////
//  Input
public enum InputCommandType
{
    NONE = 0,
    ACTION = 1,
    SKILL,
    MOVE,
    DASH,
    MAX,
}

///////////////////////////////////////////////////////////////////////////////
//  AI State
[BlackboardEnum]
public enum AIState
{
    WAIT = 0, PATROL, APPROACH, ACTION, DAMAGED, DEAD, MAX,
}

///////////////////////////////////////////////////////////////////////////////
//  Buff
public enum BuffStackPolicy
{
    REFRESH_ONLY = 0,
    STACKABLE,
    IGNOREIFEXSIST,
}

public enum ModifierValueType
{
    FIXED,
    PERCENT,
}

///////////////////////////////////////////////////////////////////////////////
//  Effect Type
public enum EffectType
{
    NONE,
    BUFF,
    DEBUFF,
    NEUTRAL,
}

///////////////////////////////////////////////////////////////////////////////
//  Equipment
public enum EquipParts
{
    NONE = -1,
    WEAPON = 0,
    CARFRAME = 1,
    CORE,
    ENGINE,
    SENSOR,
    WHEEL,
    MAX = 6,
}

///////////////////////////////////////////////////////////////////////////////
//  Item Rank
public enum ItemRank
{
    NONE,
    COMMON,
    MAGIC,
    RARE,
    UNIQUE,
    LEGENDARY,

    MAX = LEGENDARY,
}

///////////////////////////////////////////////////////////////////////////////
//  Passive Trigger
public enum TriggerEvent
{
    ON_GAME_START = 0,
    ON_ENTER_ROOM = 1,
    On_ATTACK,
    ON_DEAMGED,
    ON_ENENMY_KILLED
}

///////////////////////////////////////////////////////////////////////////////
//  Skill Trigger Time
public enum SkillTriggerTime
{
    OnExecute,
    OnCastingStart,
    OnBeginDoAction,
    OnJudgeAttack,
    OnEndDoAction,
    OnSoundEvent,
    OnCameraShake,
    OnEndJudgeAttack,
    OnPhaseTime, // Append to preserve serialized event values.
    OnMovementStart,
    OnMovementProgress,
    OnMovementEnd,
}

///////////////////////////////////////////////////////////////////////////////
//  Hit Shape
public enum HitShape
{
    Sphere,
    Capsule,
    Box,
    Cone
}

///////////////////////////////////////////////////////////////////////////////
//  Record Type
public enum RecordType
{
    NONE = 0,
    EMPTY = 1,
    PASSIVE = 2,
    MEMORY = 3,
    MODIFY = 4,
    RELIC = 5,
}

// 필터링을 위한 Enum (시트의 TargetFilter와 맞춤)
/// <summary>스킬과 마법 탄환의 원소 속성입니다. 저장된 값이 바뀌지 않도록 새 속성은 뒤에 추가합니다.</summary>
public enum MagicElement
{
    None = 0,
    Fire,
    Ice,
    Lightning,
    Dark,
    Light,
}

public enum TargetFilterType
{
    ALL,
    Shooter,
}

public enum RecordRarity
{
    NORMAL,
    RARE,
    UNIQUE,
    LEGENDARY,
    MYTH,
}

public enum RecordRewardMode
{
    RandomAll,
    RandomByRarity,
    FixedRecord
}


///////////////////////////////////////////////////////////////////////////////
// 이벤트
public enum EventCostType
{
    NONE,

    CURRENCY,

    HP,

    RECORD,

    ITEM,
}

// 이벤트 보상
public enum EventRewardType
{
    NONE,

    HP_HEAL,
    HP_DAMAGE,

    ITEM,

    RECORD,

    BUFF,

    ARCHIVE_SAVE,
    ARCHIVE_LOAD,

    CURRENCY,
}

public enum EventActionType
{
    NONE,

    STAGE_COMBAT,

    RECORD_DRAFT,
    RECORD_UP,
    RECORD_SKILL_UP,

    ARCHIVE_SAVE,
    ARCHIVE_LOAD,

    APPLY_BUFF,
    APPLY_DEBUFF,

    OPEN_SHOP,
}

public enum EventCostParam
{
    NONE,

    GOLD,
    EXPLORE_COIN,

    FIXED,
    PERCENT,

    ANY,
    SAVED,
}
public enum EventActionParam
{
    NONE,

    // Buff
    MANA_REGEN_UP,
    ATTACK_UP,
    DEFENSE_UP,

    // Debuff
    MANA_REGEN_DOWN,
    ATTACK_DOWN,
    DEFENSE_DOWN,

    // Combat
    STAGE,

    // Shop
    RECORD_SHOP,
    CURSE_SHOP,
    DRAFT_3,

    // Event Debuff : 다음 전투 시작 시 무작위 디버프 적용
    RANDOM_DEBUFF,

    // Combat : 보상을 먼저 지급한 뒤 전투 진행
    STAGE_REWARD_FIRST,

    MODIFY_RECORD,
    OWNED_PASSIVE,

    // RECORD_SKILL_UP : 장착한 액티브 스킬 하나를 골라 레벨을 올립니다.
    EQUIPPED_SKILL,
}

///////////////////////////////////////////////////////////////////////////////
//  Target Position Type
public enum TargetPositionType
{
    CasterForward,      // 시전자의 정면 일정 거리
    FixedLocalOffset,   // 시전자 기준 특정 위치 (예: 내 오른쪽 2미터)
    RandomAroundCaster, // (미래용) 시전자 주변 무작위 위치 (메테오 샤워용)
    ReadFromBlackboard,  // (미래용) 마우스 클릭 등 외부에서 이미 세팅한 값 유지
    NearestEnemy,        // 가장 가까운 적 하나
    MultipleEnemies      // 범위 내 여러 명의 적
}

public enum FirePatternType
{
    RegularFan,   // 정해진 간격으로 쏘는 부채꼴 (기존 방식)
    RandomSpread  // 집탄율 범위 내에서 무작위 난사
}
