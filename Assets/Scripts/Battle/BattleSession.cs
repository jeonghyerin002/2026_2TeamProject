using UnityEngine;

/// <summary>현재 NPC 전투와 전투 종료 후 복귀 정보를 임시로 전달한다</summary>
public static class BattleSession
{
    public static string NpcId { get; private set; }
    public static CharacterData Enemy { get; private set; }
    public static string ReturnScene { get; private set; }
    public static Vector3 ReturnPosition { get; private set; }
    public static bool IsActive { get; private set; }
    public static int VictoryDialogueId { get; private set; } // 이번 전투에서 승리했을 때만 복귀 후 자동 출력할 대화 ID

    // 대사 ID가 없어도 승리 보상을 처리할 결과 상태
    public static bool HasVictory { get; private set; }

    // 목적지 씬 도착 후 위치 지정 및 최대 HP 회복 예약
    public static bool NeedsDefeatRecovery { get; private set; }

    // 야생 전투의 NPC 기록 제외 여부
    public static bool IsWild { get; private set; }

    private static int afterVictoryDialogueId; // 전투를 시작한 NPC에 설정된 승리 후 대화 ID

    // 플레이어 패배 시 복귀 맵에 전달할 대화 설정과 결과
    private static int afterDefeatDialogueId;
    public static int DefeatDialogueId { get; private set; }
    // 회복 전에 패배 대화를 표시할 원래 전투 맵
    public static string DefeatDialogueScene { get; private set; }

    // NPC 전투와 복귀 정보를 등록한다
    public static bool Begin(string npcId, CharacterData enemy, string returnScene, Vector3 returnPosition, int victoryDialogueId = 0, int defeatDialogueId = 0)
    {
        if (string.IsNullOrEmpty(npcId) || enemy == null || !enemy.IsValid || string.IsNullOrEmpty(returnScene))
            return false;

        IsWild = false;
        NpcId = npcId;
        Enemy = enemy;
        ReturnScene = returnScene;
        ReturnPosition = returnPosition;
        afterVictoryDialogueId = victoryDialogueId;
        afterDefeatDialogueId = defeatDialogueId;
        DefeatDialogueId = 0;
        DefeatDialogueScene = null;
        VictoryDialogueId = 0;
        HasVictory = false;
        NeedsDefeatRecovery = false;
        IsActive = true;
        return true;
    }


    // NPC 진행도와 분리된 야생 전투 세션 등록
    public static bool BeginWild(CharacterData enemy, string returnScene, Vector3 returnPosition)
    {
        // 기존 검증과 복귀 데이터 초기화 경로 재사용
        if (IsActive || !Begin("WildEncounter", enemy, returnScene, returnPosition))
        {
            return false;
        }

        IsWild = true;
        NpcId = null;
        return true;
    }


    // 현재 전투의 플레이어 승리가 확정된 경우에만 자동 대화를 예약한다.
    public static void RecordVictory()
    {
        // 활성 전투의 승리만 복귀 처리에 전달
        if (IsActive)
        {
            VictoryDialogueId = afterVictoryDialogueId;
            HasVictory = true;
        }
    }

    // 플레이어 패배에만 복귀 후 대화 예약
    public static void RecordDefeat()
    {
        // 무승부와 미완료 전투를 제외한 호출 결과 전달
        if (IsActive)
        {
            DefeatDialogueId = afterDefeatDialogueId;
        }
    }


    // 기절한 플레이어의 복귀 씬을 회복 지점 씬으로 변경
    public static void PrepareDefeatRecovery(string sceneName)
    {
        // 활성 전투의 유효한 복귀 씬만 변경
        if (!IsActive || string.IsNullOrWhiteSpace(sceneName))
        {
            return;
        }

        // 회복 목적지로 변경하기 전 패배 대화의 출발 맵 보관
        DefeatDialogueScene = DefeatDialogueId > 0 ? ReturnScene : null;
        ReturnScene = sceneName;
        NeedsDefeatRecovery = true;
    }


    // 회복 씬에서 같은 패배 대화를 재생하지 않도록 완료 기록 정리
    public static void CompleteDefeatDialogue()
    {
        // 회복 예약과 목적지는 유지하고 소비한 대화만 제거
        DefeatDialogueId = 0;
        DefeatDialogueScene = null;
    }


    // Domain Reload가 꺼져 있어도 새 실행의 전투 정보를 초기화함
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Clear();
    }

    // 현재 전투의 임시 정보를 초기화한다
    public static void Clear()
    {
        NpcId = null;
        IsWild = false;
        Enemy = null;
        ReturnScene = null;
        ReturnPosition = default;
        IsActive = false;
        afterVictoryDialogueId = 0;
        afterDefeatDialogueId = 0;
        DefeatDialogueId = 0;
        DefeatDialogueScene = null;
        VictoryDialogueId = 0;
        HasVictory = false;
        NeedsDefeatRecovery = false;
    }
}
