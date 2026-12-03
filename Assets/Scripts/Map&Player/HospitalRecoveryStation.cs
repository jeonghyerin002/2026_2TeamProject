using UnityEngine;

/// <summary>
/// 병원 치료 기기 앞의 F키 상호작용을 HP 회복과 공용 대화창에 연결
/// </summary>
[DisallowMultipleComponent]
public sealed class HospitalRecoveryStation : MonoBehaviour, IWorldInteractable
{
    // 치료 기기 앞에서만 허용할 상호작용 범위
    [Min(0.1f)]
    [SerializeField] private float interactionDistance = 0.65f;

    // 기존 플레이어 데이터와 공용 UI 참조
    private PlayerBattleData playerData;
    private DialogManager dialogManager;
    private AetherEquipmentUI equipmentUI;

    public Vector2 InteractionPosition => transform.position;
    public bool CanInteract => playerData != null && playerData.Character != null &&
        dialogManager != null && dialogManager.CanShowMessage && !BattleSession.IsActive &&
        (equipmentUI == null || !equipmentUI.BlocksWorldInput);


    // 활성 치료 지점을 공통 F키 대상에 등록
    private void OnEnable()
    {
        // 플레이어의 기존 입력 경로에서 대상 선택
        WorldInteraction.Register(this);
    }


    // 씬 초기화 이후 기존 플레이어와 UI 참조 확인
    private void Start()
    {
        // 씬 사이에 유지되는 플레이어의 HP 소유자 조회
        var player = PlayerController.Instance;
        if (player != null)
        {
            playerData = player.GetComponent<PlayerBattleData>();
        }

        dialogManager = FindFirstObjectByType<DialogManager>();
        equipmentUI = FindFirstObjectByType<AetherEquipmentUI>(FindObjectsInactive.Include);

        // 필수 참조 누락 시 원인 안내 및 회복 중단
        if (playerData == null || dialogManager == null)
        {
            Debug.LogError("HospitalRecoveryStation: PlayerBattleData와 활성 DialogManager가 필요합니다", this);
            enabled = false;
        }
    }


    // 비활성화 및 씬 전환 시 상호작용 대상 해제
    private void OnDisable()
    {
        // 파괴된 치료 지점의 입력 처리 방지
        WorldInteraction.Unregister(this);
    }


    // 치료 기기 앞의 지정 거리 판정
    public bool IsInRange(Vector2 playerPosition)
    {
        // 월드 좌표 기준 거리로 주변 사물과 상호작용 분리
        return (InteractionPosition - playerPosition).sqrMagnitude <= interactionDistance * interactionDistance;
    }


    // 치료 완료 안내와 현재 최대 HP 회복
    public void Interact()
    {
        // 직접 호출에서도 플레이어 위치 및 사용 가능 상태 검사
        var player = PlayerController.Instance;
        if (!isActiveAndEnabled || !CanInteract || player == null ||
            !IsInRange(player.transform.position))
        {
            return;
        }

        // 대화창 확보 성공 후 기존 데이터 소유자를 통해 HP 및 UI 갱신
        if (dialogManager.TryShowMessage("치료가 완료 되었습니다"))
        {
            playerData.RestoreFullHp();
        }
    }


    // 에디터에서 치료 가능 범위 표시
    private void OnDrawGizmosSelected()
    {
        // 기기 앞에 배치된 회복 범위 확인
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, interactionDistance);
    }
}
