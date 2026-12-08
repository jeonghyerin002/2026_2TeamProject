using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

/// <summary>Scene 진입 시 플레이어를 지정된 위치에 배치한다</summary>
public class SceneSpawnManager : MonoBehaviour
{
    public static string nextSpawnID;

    [System.Serializable]
    public struct SpawnPoint
    {
        public string spawnID;
        public Transform spawnTransform;
    }

    [Header("Spawn Points List")]
    [SerializeField] private SpawnPoint[] spawnPoints;

    // 이 씬으로 패배 복귀할 플레이어의 회복 위치
    [Tooltip("패배 복귀 시 배치할 이 씬의 위치 오브젝트\nBattle 씬의 Defeat Recovery Routes에서 이 씬을 목적지로 지정")]
    [SerializeField] private Transform defeatRecoveryPoint;

    private Coroutine victoryDialogueRoutine; // 맵 진입 연출과 공용 UI 준비를 기다리는 승패 자동 대화
    // 리스폰 전 패배 대화의 소유권 및 비활성화 시 취소 대상
    private DialogManager defeatDialogManager;

    // 전투 복귀 위치 또는 기존 Spawn ID 위치를 적용한다
    private void Start()
    {
        PlayerController player = PlayerController.Instance;

        if (player == null)
        {
            Debug.LogWarning("SceneSpawnManager: PlayerController가 없습니다.");
            return;
        }

        if (TryRestoreBattlePosition(player))
            return;

        ApplySpawnPoint(player);
    }

    // Battle에서 돌아온 경우 이전 맵 위치를 복원한다
    private bool TryRestoreBattlePosition(PlayerController player)
    {
        // 원래 NPC 맵에서 대화가 끝날 때까지 위치와 HP 회복 보류
        if (BattleSession.IsActive && BattleSession.NeedsDefeatRecovery &&
            SceneManager.GetActiveScene().name == BattleSession.DefeatDialogueScene)
        {
            player.SetMovementEnabled(false);
            player.transform.position = BattleSession.ReturnPosition;
            nextSpawnID = null;
            victoryDialogueRoutine = StartCoroutine(ShowDefeatDialogueBeforeRecovery());
            return true;
        }

        if (!BattleSession.IsActive ||
            SceneManager.GetActiveScene().name != BattleSession.ReturnScene)
            return false;

        // 패배 복귀는 목적지 씬의 지정 오브젝트에 배치 후 최대 HP 회복
        if (BattleSession.NeedsDefeatRecovery)
        {
            // 전투 전 이동 입력 제거 후 아래쪽 정지 자세로 리스폰 준비
            player.SetMovementEnabled(false);
            player.FaceDown();

            if (defeatRecoveryPoint == null)
            {
                Debug.LogError("SceneSpawnManager: Defeat Recovery Point 미설정으로 SceneSpawnManager 위치에 복귀", this);
            }

            player.transform.position = defeatRecoveryPoint != null ? defeatRecoveryPoint.position : transform.position;

            if (player.TryGetComponent<PlayerBattleData>(out var data))
            {
                data.RestoreFullHp();
            }
            else
            {
                Debug.LogError("SceneSpawnManager: 회복할 PlayerBattleData 누락", player);
            }
        }
        else
        {
            player.transform.position = BattleSession.ReturnPosition;
        }

        player.SetMovementEnabled(true);

        // 세션 초기화 전 이번 전투의 승패 대화 ID 확보 및 재진입 중복 출력 방지
        int victoryDialogueId = BattleSession.VictoryDialogueId;
        int defeatDialogueId = BattleSession.DefeatDialogueId;
        // 대사 미설정 승리와 패배를 구분하고 복귀 NPC 식별자 보관
        bool hasVictory = BattleSession.HasVictory && !BattleSession.IsWild;
        string npcId = BattleSession.NpcId;
        nextSpawnID = null;
        BattleSession.Clear();
        if (hasVictory)
        {
            victoryDialogueRoutine = StartCoroutine(ShowVictoryDialogue(npcId, victoryDialogueId));
        }
        else if (defeatDialogueId > 0)
        {
            // 패배 대화는 승리 보상 처리와 분리하여 한 번만 출력
            victoryDialogueRoutine = StartCoroutine(ShowDefeatDialogue(defeatDialogueId));
        }

        return true;
    }


    // 원래 NPC 맵에서 소유한 패배 대화의 정상 종료 후 회복 씬 요청
    private IEnumerator ShowDefeatDialogueBeforeRecovery()
    {
        // 맵 초기화와 진입 연출 완료 후 기존 공용 대화 UI 조회
        yield return null;
        defeatDialogManager = FindFirstObjectByType<DialogManager>();

        if (defeatDialogManager == null)
        {
            Debug.LogError("SceneSpawnManager: 패배 대화 UI 누락으로 대화 없이 회복 진행", this);
        }
        else
        {
            while (defeatDialogManager != null &&
                (SceneFadeIn.IsTransitioning || !defeatDialogManager.CanShowMessage))
            {
                if (!defeatDialogManager.isActiveAndEnabled)
                {
                    Debug.LogError("SceneSpawnManager: 패배 대화 UI 비활성화로 회복 진행", this);
                    break;
                }

                yield return null;
            }

            // 다른 대화 종료와 구분되는 요청별 콜백으로 정상 완료 확인
            bool ended = false;
            bool completed = false;
            if (defeatDialogManager != null &&
                defeatDialogManager.TryStartDialog(BattleSession.DefeatDialogueId, this, result =>
                {
                    completed = result;
                    ended = true;
                }))
            {
                while (!ended)
                {
                    yield return null;
                }

                if (!completed)
                {
                    // 취소된 대화는 정상 종료로 취급하지 않고 회복 전환 중단
                    Debug.LogWarning("SceneSpawnManager: 패배 대화 취소로 리스폰 보류", this);
                    victoryDialogueRoutine = null;
                    yield break;
                }
            }
            else
            {
                Debug.LogError("SceneSpawnManager: 패배 대화 ID 또는 UI 설정 오류로 대화 없이 회복 진행", this);
            }
        }

        // 완료한 대화를 소비한 뒤 기존 회복 위치와 HP 복원 경로 사용
        defeatDialogManager = null;
        BattleSession.CompleteDefeatDialogue();
        while (SceneFadeIn.IsTransitioning)
        {
            yield return null;
        }

        if (!SceneFadeIn.LoadScene(BattleSession.ReturnScene))
        {
            Debug.LogError("SceneSpawnManager: 패배 후 회복 씬 이동 실패", this);
        }

        victoryDialogueRoutine = null;
    }

    // 모든 Start와 맵 진입 연출이 끝나면 승리한 NPC의 대사를 한 번 자동 시작한다.
    private IEnumerator ShowVictoryDialogue(string npcId, int dialogueId)
    {
        yield return null;

        var dialogManager = FindFirstObjectByType<DialogManager>();
        if (dialogManager == null)
        {
            Debug.LogError("SceneSpawnManager: 승리 대사를 출력할 공용 DialogManager가 없습니다.", this);
            victoryDialogueRoutine = null;
            yield break;
        }

        while (SceneFadeIn.IsTransitioning || (dialogManager != null && !dialogManager.CanShowMessage))
            yield return null;

        // 복귀한 NPC에서 기존 승리 대사와 보상 지급을 연속 처리
        if (dialogManager != null && NPCInteraction.TryFindById(npcId, out var npc))
        {
            if (!npc.TryShowVictoryResult())
            {
                Debug.LogWarning("SceneSpawnManager: NPC 승리 대사와 보상 처리를 시작하지 못했습니다. NPC에게 다시 대화하세요.", this);
            }
        }
        else if (dialogManager != null && dialogueId > 0)
        {
            // NPC가 비활성 상태인 맵에서도 기존 승리 대사 출력 유지
            dialogManager.StartDialog(dialogueId);
        }

        victoryDialogueRoutine = null;
    }

    // 맵 연출과 공용 UI 준비 후 플레이어 패배 대화 시작
    private IEnumerator ShowDefeatDialogue(int dialogueId)
    {
        // 맵의 Start 초기화 완료 대기
        yield return null;

        var dialogManager = FindFirstObjectByType<DialogManager>();
        if (dialogManager == null)
        {
            Debug.LogError("SceneSpawnManager: 패배 대사를 출력할 공용 DialogManager가 없습니다.", this);
            victoryDialogueRoutine = null;
            yield break;
        }

        // 암전과 기존 대화 종료 후 예약한 대화 ID 전달
        while (SceneFadeIn.IsTransitioning || (dialogManager != null && !dialogManager.CanShowMessage))
        {
            yield return null;
        }

        if (dialogManager != null)
        {
            dialogManager.StartDialog(dialogueId);
        }

        victoryDialogueRoutine = null;
    }


    private void OnDisable()
    {
        if (victoryDialogueRoutine != null)
            StopCoroutine(victoryDialogueRoutine);
        victoryDialogueRoutine = null;

        // 이 컴포넌트가 요청한 대화만 취소하고 다른 소유자의 대화 유지
        if (defeatDialogManager != null)
        {
            defeatDialogManager.CancelDialog(this);
            defeatDialogManager = null;
        }
    }

    // 기존 Door 이동에서 전달받은 Spawn ID 위치를 적용한다
    private void ApplySpawnPoint(PlayerController player)
    {
        if (string.IsNullOrEmpty(nextSpawnID))
            return;

        string spawnId = nextSpawnID;
        nextSpawnID = null;

        foreach (SpawnPoint point in spawnPoints)
        {
            if (point.spawnID != spawnId || point.spawnTransform == null)
                continue;

            player.transform.position = point.spawnTransform.position;
            return;
        }
    }
}
