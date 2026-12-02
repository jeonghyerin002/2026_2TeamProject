using UnityEngine;

/// <summary>
/// 인스펙터에 입력한 사물 설명을 기존 공용 대화창으로 전달
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Interaction/Dialogue Interactable")]
public sealed class DialogueInteractable : MonoBehaviour, IWorldInteractable
{
    // 사물별 대사와 중심 기준 상호작용 거리
    [TextArea(2, 6)]
    [InspectorName("대사 목록")]
    [Tooltip("한 칸에 한 문장씩 입력하세요. 빈 항목이 있으면 상호작용하지 않습니다.")]
    [SerializeField] private string[] messages = { "" };
    [Min(0.1f)]
    [InspectorName("상호작용 거리")]
    [Tooltip("플레이어와 이 오브젝트의 중심 사이 거리입니다. 콜라이더는 필요하지 않습니다.")]
    [SerializeField] private float interactionDistance = 1.5f;

    // 자동 조회한 공용 대화창과 플레이어 장비 메뉴
    private DialogManager dialogManager;
    private AetherEquipmentUI equipmentUI;

    public Vector2 InteractionPosition => transform.position;
    public bool CanInteract => dialogManager != null && dialogManager.CanShowMessage &&
        (equipmentUI == null || !equipmentUI.BlocksWorldInput) && HasMessages();


    // 활성 상태 동안 공통 대상 목록에 등록
    private void OnEnable()
    {
        // 초기 씬 로딩 이후 Start에서 공용 참조 확인
        WorldInteraction.Register(this);
    }


    // 모든 Awake 이후 공용 참조를 한 번 조회
    private void Start()
    {
        // 인스펙터 연결 없이 기존 씬의 공용 UI 재사용
        dialogManager = FindFirstObjectByType<DialogManager>();
        equipmentUI = FindFirstObjectByType<AetherEquipmentUI>(FindObjectsInactive.Include);
        if (dialogManager == null)
        {
            Debug.LogError("DialogueInteractable: 활성 DialogManager가 있는 씬에서 사용하세요", this);
        }
    }


    // 비활성화와 파괴 시 대상 목록에서 제거
    private void OnDisable()
    {
        // 공용 대화창의 이미 시작된 설명은 마지막 문장까지 유지
        WorldInteraction.Unregister(this);
    }


    // 오브젝트 중심과 플레이어 사이의 거리 판정
    public bool IsInRange(Vector2 playerPosition)
    {
        // 콜라이더 없이도 사용 가능한 중심 거리 검사
        return (InteractionPosition - playerPosition).sqrMagnitude <= interactionDistance * interactionDistance;
    }


    // 모든 문장이 입력된 대상만 허용
    private bool HasMessages()
    {
        // 빈 목록과 공백 문장의 대화창 점유 방지
        if (messages == null || messages.Length == 0)
        {
            return false;
        }

        foreach (var message in messages)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return false;
            }
        }

        return true;
    }


    // 입력된 문장 목록을 공용 대화창에 전달
    public void Interact()
    {
        // 직접 호출 시에도 비활성 및 잘못된 대사 차단
        if (!isActiveAndEnabled || !CanInteract)
        {
            return;
        }

        // 기존 타이핑 및 이동 제한과 문장 진행 경로 재사용
        dialogManager.TryShowMessages(messages);
    }


    // 선택한 오브젝트의 상호작용 거리 표시
    private void OnDrawGizmosSelected()
    {
        // 에디터에서 중심과 거리 확인
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, interactionDistance);
    }
}
