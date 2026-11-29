using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Battle Scene의 전투 데이터 연결과 전투 종료 후 맵 복귀를 관리한다</summary>
[DisallowMultipleComponent]
public sealed class BattleSceneController : MonoBehaviour
{
    [SerializeField] private BattleSystem battleSystem;
    [SerializeField] private BattleFlow battleFlow;
    [SerializeField] private Image enemyImage; // NPC 전투 이미지를 표시하는 공통 대상
    [SerializeField, Min(0f)] private float returnDelay = 2f;

    private PlayerBattleData playerData;
    private Coroutine returnRoutine;
    private bool resultHandled;

    // Battle Scene 진입 시 현재 NPC 전투 데이터를 연결한다
    private void Awake()
    {
        if (!BattleSession.IsActive)
            return;

        if (!SetupBattle())
        {
            if (battleFlow != null)
                battleFlow.enabled = false;

            enabled = false;
        }
    }

    // 전투 종료 이벤트와 최종 연출 완료 이벤트를 구독한다
    private void OnEnable()
    {
        if (!BattleSession.IsActive || battleSystem == null || battleFlow == null)
            return;

        battleSystem.BattleEnded += OnBattleEnded;
        battleFlow.PresentationEnded += OnPresentationEnded;
    }

    // 이벤트와 복귀 Coroutine을 정리한다
    private void OnDisable()
    {
        if (battleSystem != null)
            battleSystem.BattleEnded -= OnBattleEnded;

        if (battleFlow != null)
            battleFlow.PresentationEnded -= OnPresentationEnded;

        if (returnRoutine != null)
            StopCoroutine(returnRoutine);

        returnRoutine = null;
    }

    // 플레이어와 NPC 데이터를 기존 전투 시스템에 전달한다
    private bool SetupBattle()
    {
        if (battleSystem == null || battleFlow == null || BattleSession.Enemy == null)
        {
            Debug.LogError("BattleSceneController: 전투 참조 또는 NPC 전투 데이터가 없습니다.");
            return false;
        }

        PlayerController player = PlayerController.Instance;
        if (player == null)
        {
            Debug.LogError("BattleSceneController: PlayerController가 없습니다.");
            return false;
        }

        playerData = player.GetComponent<PlayerBattleData>();
        if (playerData == null || !playerData.IsValid)
        {
            Debug.LogError("BattleSceneController: PlayerBattleData가 없거나 설정되지 않았습니다.");
            return false;
        }

        CharacterData enemy = BattleSession.Enemy;
        if (!enemy.IsValid)
        {
            Debug.LogError("BattleSceneController: NPC CharacterData의 장비 ID와 SO 참조를 확인하세요.");
            return false;
        }

        if (enemyImage == null || enemy.BattleSprite == null)
        {
            Debug.LogError("BattleSceneController: Enemy Image와 NPC CharacterData의 Battle Sprite를 연결하세요.", this);
            return false;
        }

        // 표시 영역의 크기는 유지하고 NPC별 이미지의 원래 비율을 보존한다.
        enemyImage.sprite = enemy.BattleSprite;
        enemyImage.preserveAspect = true;

        // 현재 NPC의 선택적 입장 클립과 공용 UI 이미지 연결
        battleFlow.SetEnemyIntro(enemyImage, enemy.BattleIntroClip);

        // 양측 원본 데이터를 전투 시스템에 전달한다
        battleSystem.SetPlayer(playerData.Character, playerData.EquippedAether, playerData.GetBattleAethers(), playerData.Weapon, playerData.Level);
        // 이전 전투와 저장 파일에서 보관한 PP를 새 전투에 전달
        battleSystem.SetPlayerPp(playerData.CapturePp());
        // 메뉴에서 확정한 영구 투자 내역 전달
        battleSystem.SetPlayerStatInvestments(playerData.CaptureStatInvestments());
        battleSystem.SetEnemy(enemy, enemy.Aether, enemy.Weapon, enemy.Level, enemy.RewardExp);

        // Battle Scene에서 맵 이동 입력이 실행되지 않도록 잠근다
        player.SetMovementEnabled(false);
        return true;
    }

    // 승패 결과를 플레이어 데이터와 NPC 진행도에 반영한다
    private void OnBattleEnded(BattleSide? winner)
    {
        if (!BattleSession.IsActive || resultHandled || playerData == null)
            return;

        int previousLevel = playerData.Level;
        playerData.ApplyBattleResult(battleSystem.PlayerState);

        // 결과 반영 후 확정된 레벨을 한 번만 등록해 연속 레벨업도 최종 레벨로 표시한다.
        if (playerData.Level > previousLevel)
            battleSystem.Publish($"{playerData.Character.Charactername}: 레벨업! Lv.{playerData.Level} 달성!");

        if (winner == BattleSide.Player)
        {
            NpcBattleProgress.MarkDefeated(BattleSession.NpcId);
            BattleSession.RecordVictory();
        }
        else if (winner == BattleSide.Enemy)
        {
            // 보상과 승리 기록 없이 플레이어 패배 대화만 예약
            BattleSession.RecordDefeat();
        }

        resultHandled = true;
    }

    // 최종 승패 문구 출력이 끝나면 맵 복귀를 시작한다
    private void OnPresentationEnded()
    {
        if (!BattleSession.IsActive || !resultHandled || returnRoutine != null)
            return;

        returnRoutine = StartCoroutine(ReturnToMap());
    }

    // 지정한 시간 후 원래 맵으로 돌아간다
    private IEnumerator ReturnToMap()
    {
        if (returnDelay > 0f)
            yield return new WaitForSeconds(returnDelay);

        string scene = BattleSession.ReturnScene;
        if (string.IsNullOrEmpty(scene))
        {
            Debug.LogError("BattleSceneController: 복귀할 Scene이 없습니다.");
            yield break;
        }

        // 암전이 끝난 뒤 원래 맵을 로딩
        SceneFadeIn.LoadScene(scene);
    }
}
