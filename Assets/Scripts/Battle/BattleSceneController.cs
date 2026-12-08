using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Battle Scene의 전투 데이터 연결과 전투 종료 후 맵 복귀를 관리한다</summary>
[DisallowMultipleComponent]
public sealed class BattleSceneController : MonoBehaviour
{
    /// <summary>
    /// 전투 시작 씬과 패배 후 회복 목적지 씬의 연결
    /// </summary>
    [System.Serializable]
    private struct DefeatRecoveryRoute
    {
        // 전투 시작 맵과 회복 목적지의 빌드 씬 이름
        [SerializeField] private string sourceSceneName;
        [SerializeField] private string recoverySceneName;

        public string SourceSceneName => sourceSceneName;
        public string RecoverySceneName => recoverySceneName;
    }


    [SerializeField] private BattleSystem battleSystem;
    [SerializeField] private BattleFlow battleFlow;
    [SerializeField] private Image enemyImage; // NPC 전투 이미지를 표시하는 공통 대상
    [SerializeField, Min(0f)] private float returnDelay = 2f;

    // 전투 시작 씬별 회복 목적지와 미등록 맵의 기본 목적지
    [Tooltip("Source Scene Name: 전투 시작 씬\nRecovery Scene Name: 패배 후 이동할 씬\n출발 씬이 중복되면 위쪽의 유효한 항목 우선")]
    [SerializeField] private DefeatRecoveryRoute[] defeatRecoveryRoutes = System.Array.Empty<DefeatRecoveryRoute>();
    [InspectorName("Default Recovery Scene Name")]
    [Tooltip("목록에 없는 출발 씬의 회복 목적지\n비워 두면 전투 전 맵 사용\n목적지 SceneSpawnManager의 Defeat Recovery Point 지정 필요")]
    [SerializeField] private string defeatRecoverySceneName;

    private PlayerBattleData playerData;
    private Coroutine returnRoutine;
    private bool resultHandled;

    // 야생 전투의 도망 중복 입력 차단 및 UI 상태 조회
    public bool IsEscaping { get; private set; }


    // 야생 전투의 현재 상태 보관 후 전투 직전 맵으로 복귀
    public bool TryEscape()
    {
        // NPC 전투와 행동 연출 중 입력 및 중복 복귀 제외
        if (!BattleSession.IsActive || !BattleSession.IsWild || resultHandled ||
            playerData == null || battleSystem == null || battleFlow == null ||
            battleFlow.IsBusy || battleSystem.Phase != TurnPhase.WaitingPlayer ||
            battleSystem.PlayerState == null || battleSystem.PlayerState.IsDead ||
            SceneFadeIn.IsTransitioning)
        {
            return false;
        }

        // 복귀 요청 실패 시 기존 전투 상태 유지
        if (!SceneFadeIn.LoadScene(BattleSession.ReturnScene))
        {
            return false;
        }

        // 승패 기록과 회복 예약 없이 현재 HP 및 PP를 기존 데이터 소유자에 전달
        IsEscaping = true;
        resultHandled = true;
        battleSystem.StopBattle();
        playerData.ApplyBattleResult(battleSystem.PlayerState);
        return true;
    }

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

        // 원본 비율을 보존한 이미지에 캐릭터별 가로 및 세로 배율 적용
        enemyImage.sprite = enemy.BattleSprite;
        enemyImage.preserveAspect = true;
        Vector2 spriteScale = enemy.BattleSpriteScale;
        Vector3 baseScale = enemyImage.rectTransform.localScale;
        enemyImage.rectTransform.localScale = new Vector3(baseScale.x * spriteScale.x, baseScale.y * spriteScale.y, baseScale.z);

        // 씬의 기본 UI 위치에 캐릭터별 오프셋 적용
        enemyImage.rectTransform.anchoredPosition += enemy.BattleSpriteOffset;

        // 현재 NPC의 선택적 입장 클립과 공용 UI 이미지 연결
        battleFlow.SetEnemyIntro(enemyImage, enemy.BattleIntroClip);

        // 양측 원본 데이터를 전투 시스템에 전달한다
        battleSystem.SetPlayer(playerData.Character, playerData.EquippedAether, playerData.GetBattleAethers(), playerData.Weapon, playerData.Level);
        // 이전 전투와 저장 파일에서 보관한 PP를 새 전투에 전달
        battleSystem.SetPlayerPp(playerData.CapturePp());
        // 이전 전투에서 남은 HP 전달
        battleSystem.SetPlayerHp(playerData.CurrentHp);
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
            // 야생 전투는 NPC의 일회성 승리 기록에서 제외
            if (!BattleSession.IsWild)
            {
                NpcBattleProgress.MarkDefeated(BattleSession.NpcId);
            }

            BattleSession.RecordVictory();
        }
        else if (winner == BattleSide.Enemy)
        {
            // 보상과 승리 기록 없이 플레이어 패배 대화 예약
            BattleSession.RecordDefeat();
        }

        // 동시 기절도 회복 지점 복귀 대상으로 처리
        if (battleSystem.PlayerState.IsDead)
        {
            // 복귀 씬 변경 전 전투 시작 맵에 대응하는 회복 목적지 조회
            string recoveryScene = GetDefeatRecoveryScene(BattleSession.ReturnScene);

            if (!Application.CanStreamedLevelBeLoaded(recoveryScene))
            {
                Debug.LogError($"BattleSceneController: 회복 씬 '{recoveryScene}'을 로드할 수 없어 전투 전 맵 사용", this);
                recoveryScene = BattleSession.ReturnScene;
            }

            BattleSession.PrepareDefeatRecovery(recoveryScene);
        }

        resultHandled = true;
    }


    // 전투 시작 씬에 대응하는 회복 목적지 또는 기본 복귀 씬 조회
    private string GetDefeatRecoveryScene(string sourceSceneName)
    {
        // Inspector 목록의 첫 유효 일치 항목 선택 및 빈 항목 제외
        if (defeatRecoveryRoutes != null)
        {
            foreach (DefeatRecoveryRoute route in defeatRecoveryRoutes)
            {
                if (route.SourceSceneName == sourceSceneName && !string.IsNullOrWhiteSpace(route.RecoverySceneName))
                {
                    return route.RecoverySceneName;
                }
            }
        }

        // 미등록 맵은 기존 기본 목적지 사용 및 미설정 시 출발 맵 유지
        return string.IsNullOrWhiteSpace(defeatRecoverySceneName) ? sourceSceneName : defeatRecoverySceneName;
    }


    // 최종 승패 문구 출력이 끝나면 맵 복귀를 시작한다
    private void OnPresentationEnded()
    {
        if (!BattleSession.IsActive || !resultHandled || returnRoutine != null)
            return;

        returnRoutine = StartCoroutine(ReturnToMap());
    }

    // 결과 표시 후 패배 대화 맵 또는 최종 복귀 맵으로 이동
    private IEnumerator ReturnToMap()
    {
        if (returnDelay > 0f)
            yield return new WaitForSeconds(returnDelay);

        // 패배 대화가 있으면 회복보다 원래 NPC 맵의 대화 우선
        string scene = string.IsNullOrEmpty(BattleSession.DefeatDialogueScene)
            ? BattleSession.ReturnScene
            : BattleSession.DefeatDialogueScene;
        if (string.IsNullOrEmpty(scene))
        {
            Debug.LogError("BattleSceneController: 복귀할 Scene이 없습니다.");
            yield break;
        }

        // 암전이 끝난 뒤 원래 맵을 로딩
        SceneFadeIn.LoadScene(scene);
    }
}
