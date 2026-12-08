using System.Collections.Generic;
using System.Linq;

/// <summary>씬 이동 후에도 유지되는 컷신과 NPC 대화 완료 및 대상 위치 관리</summary>
public static class WorldSaveProgress
{
    // 런타임 진행도는 새 게임 시작 및 불러오기에서 명시적으로 교체한다.
    private static readonly HashSet<string> completed = new();
    private static readonly Dictionary<string, SavedWorldActor> actors = new();

    // 씬의 NPC 인스턴스와 분리한 대화 전용 NPC의 완료 기록
    private static readonly HashSet<string> completedDialogueNpcIds = new();

    // 저장 파일에 전달할 독립적인 NPC 대화 완료 ID 목록
    public static string[] CompletedDialogueNpcIds => completedDialogueNpcIds.OrderBy(id => id).ToArray();


    // 검증된 저장 파일의 NPC 대화 기록으로 현재 진행 교체
    public static void RestoreNpcDialogues(string[] npcIds)
    {
        // 구형 세이브의 누락 항목은 첫 대화 이전 상태로 복원
        completedDialogueNpcIds.Clear();
        if (npcIds == null)
        {
            return;
        }

        // ID별 중복 기록을 제거하여 씬 재진입 조회에 사용
        foreach (var npcId in npcIds)
        {
            CompleteNpcDialogue(npcId);
        }
    }


    // 현재 진행에서 해당 NPC의 첫 대화 정상 완료 여부 조회
    public static bool HasCompletedNpcDialogue(string npcId)
    {
        // 빈 ID는 완료 기록으로 사용하지 않도록 차단
        return !string.IsNullOrWhiteSpace(npcId) && completedDialogueNpcIds.Contains(npcId);
    }


    // 취소되지 않은 첫 대화의 NPC ID를 중복 없이 기록
    public static void CompleteNpcDialogue(string npcId)
    {
        // 씬 재생성 이후에도 같은 NPC ID로 완료 상태 공유
        if (!string.IsNullOrWhiteSpace(npcId))
        {
            completedDialogueNpcIds.Add(npcId);
        }
    }


    // 저장용 독립 목록을 반환한다.
    public static string[] CompletedIds => completed.OrderBy(id => id).ToArray();
    public static SavedWorldActor[] Actors => actors.Values.Select(value => new SavedWorldActor
    {
        id = value.id, sceneName = value.sceneName, position = value.position
    }).ToArray();

    // 컷신 재진입과 완료 기록을 처리한다.
    public static bool IsCompleted(string id) => !string.IsNullOrEmpty(id) && completed.Contains(id);
    public static void Complete(string id)
    {
        if (!string.IsNullOrEmpty(id))
        {
            completed.Add(id);
        }
    }

    // 이동 대상의 최신 위치를 등록하고 재진입 시 조회한다.
    public static void Record(SavedWorldActor actor) => actors[actor.id] = actor;
    public static bool TryGetActor(string id, out SavedWorldActor actor) => actors.TryGetValue(id, out actor);

    // 검증된 저장 상태로 런타임 진행도를 교체한다. 빈 배열은 새 게임을 뜻한다.
    public static void Restore(string[] ids, SavedWorldActor[] savedActors)
    {
        completed.Clear();
        actors.Clear();
        completedDialogueNpcIds.Clear();
        foreach (var id in ids)
        {
            completed.Add(id);
        }
        foreach (var actor in savedActors)
        {
            Record(actor);
        }
    }
}
