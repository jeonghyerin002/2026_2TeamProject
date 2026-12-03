using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>플레이어 이동과 Scene 간 이동 가능 상태를 관리한다</summary>
[RequireComponent(typeof(Rigidbody2D))]
[DisallowMultipleComponent]
[DefaultExecutionOrder(-1000)]
public class PlayerController : MonoBehaviour
{
    public static PlayerController Instance { get; private set; }

    [Header("Movement Settings")]
    public float moveSpeed = 2f;

    // 저장 복귀용 플레이어에서 원본 Player 프리팹의 전투 인트로 사용
    [SerializeField] private BattleIntroView battleIntroTemplate;

    private Rigidbody2D rb;
    private Vector2 moveInput;
    private bool isFacingRight = true;
    private bool isFasted;
    private bool movementEnabled = true;
    private Animator animator;
    private bool hasDirectionalAnimation;
    private bool isWalking;
    private Vector2 animationDirection = Vector2.down;

    // 키보드 방향별 마지막 입력 프레임과 입력 액션 보관
    private InputAction moveAction;
    private int leftInputFrame;
    private int rightInputFrame;
    private int upInputFrame;
    private int downInputFrame;

    private static readonly int MoveXId = Animator.StringToHash("MoveX");
    private static readonly int MoveYId = Animator.StringToHash("MoveY");
    private static readonly int IsMovingId = Animator.StringToHash("IsMoving");
    private static readonly int WalkSpeedId = Animator.StringToHash("WalkSpeed");
    private static readonly int IdleStateId = Animator.StringToHash("Base Layer.Idle");
    private static readonly int WalkStateId = Animator.StringToHash("Base Layer.Walk");

    public bool IsMovementEnabled => movementEnabled;

    // 저장 및 복원에서 사용하는 현재 좌우 방향.
    public bool IsFacingRight => isFacingRight;


    // 씬에 배치된 플레이어와 저장에서 생성된 플레이어의 인트로 참조 조회
    internal BattleIntroView GetBattleIntroTemplate()
    {
        // 외부 프리팹 참조가 없는 플레이어는 비활성 자식의 인스턴스를 사용
        return battleIntroTemplate != null
            ? battleIntroTemplate
            : GetComponentInChildren<BattleIntroView>(true);
    }


    // 싱글톤과 물리 참조를 준비하고 Scene 이동 후에도 유지한다
    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();

        // 기존 PlayerInput의 이동 액션 참조 캐싱
        if (TryGetComponent<PlayerInput>(out var playerInput) && playerInput.actions != null)
        {
            moveAction = playerInput.actions.FindAction("Player/Move", false);
        }

        if (Instance != null && Instance != this)
        {
            // 지연 파괴되는 동안 자식 카메라와 입력이 중복 실행되지 않게 한다.
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnEnable()
    {
        hasDirectionalAnimation = false;
        if (!TryGetComponent(out animator) || animator.runtimeAnimatorController == null)
        {
            return;
        }

        var hasMoveX = false;
        var hasMoveY = false;
        var hasIsMoving = false;
        var hasWalkSpeed = false;
        foreach (var parameter in animator.parameters)
        {
            if (parameter.type == AnimatorControllerParameterType.Float)
            {
                hasMoveX |= parameter.nameHash == MoveXId;
                hasMoveY |= parameter.nameHash == MoveYId;
                hasWalkSpeed |= parameter.nameHash == WalkSpeedId;
            }
            else if (parameter.type == AnimatorControllerParameterType.Bool)
            {
                hasIsMoving |= parameter.nameHash == IsMovingId;
            }
        }

        hasDirectionalAnimation = hasMoveX && hasMoveY && hasIsMoving && hasWalkSpeed &&
            animator.HasState(0, IdleStateId) && animator.HasState(0, WalkStateId);

        if (!hasDirectionalAnimation)
        {
            Debug.LogWarning("PlayerController: Animator에 MoveX/MoveY/WalkSpeed 실수, IsMoving bool과 Idle/Walk Blend Tree 상태가 필요합니다.", this);
            return;
        }

        // 방향별 그림을 사용하므로 캐릭터와 자식 카메라의 스케일을 반전하지 않는다.
        var scale = transform.localScale;
        scale.x = Mathf.Abs(scale.x);
        transform.localScale = scale;
        animator.speed = 1f;
        ShowStandingPose();
    }

    private void OnDisable()
    {
        moveInput = Vector2.zero;
        // 재활성화 시 이전 키 입력 순서 제거
        leftInputFrame = rightInputFrame = upInputFrame = downInputFrame = 0;
        isFasted = false;
        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
        }
        // 종료 중인 Animator에는 Play/Update를 호출하지 않는다.
        isWalking = false;
        if (hasDirectionalAnimation && animator != null && animator.isActiveAndEnabled && gameObject.activeInHierarchy)
        {
            animator.SetBool(IsMovingId, false);
        }
    }

    private void Update()
    {
        // 애니메이터 유무와 관계없이 물리 이동에 사용할 키보드 방향 갱신
        ReadKeyboardMovement();

        // NPC와 사물 중 가까운 단일 대상에 F키 입력 전달
        WorldInteraction.ProcessInput(this);

        if (!hasDirectionalAnimation || animator == null || !animator.isActiveAndEnabled)
        {
            return;
        }

        if (!movementEnabled || SceneFadeIn.IsTransitioning || PlayerMenuUI.BlocksWorldInput || GameSaveSystem.IsBusy || Time.timeScale == 0f || moveInput.sqrMagnitude == 0f)
        {
            if (SceneFadeIn.IsTransitioning || PlayerMenuUI.BlocksWorldInput || GameSaveSystem.IsBusy || Time.timeScale == 0f)
            {
                moveInput = Vector2.zero;
                isFasted = false;
            }
            if (isWalking)
            {
                ShowStandingPose();
            }
            return;
        }

        animationDirection = GetCardinalInput();
        animator.SetFloat(MoveXId, animationDirection.x);
        animator.SetFloat(MoveYId, animationDirection.y);
        animator.SetFloat(WalkSpeedId, isFasted ? 1.5f : 1f);
        animator.SetBool(IsMovingId, true);
        if (animationDirection.x != 0f)
        {
            isFacingRight = animationDirection.x > 0f;
        }
        isWalking = true;
    }

    // 마지막 방향의 지정된 정지 그림 표시
    private void ShowStandingPose()
    {
        isWalking = false;
        if (!hasDirectionalAnimation || animator == null || !animator.isActiveAndEnabled)
        {
            return;
        }
        animator.SetFloat(MoveXId, animationDirection.x);
        animator.SetFloat(MoveYId, animationDirection.y);
        animator.SetBool(IsMovingId, false);
    }


    // 화면 아래쪽을 바라보는 정지 자세 적용
    public void FaceDown()
    {
        // 기존 방향을 아래쪽으로 교체 후 공용 정지 애니메이션 갱신
        animationDirection = Vector2.down;
        ShowStandingPose();
    }


    // 입력 수집 단계에서 선택된 단일 이동 방향 전달
    private Vector2 GetCardinalInput()
    {
        return moveInput;
    }


    // 마지막으로 누른 키 우선 및 같은 프레임의 동시 입력은 수평 우선
    private void ReadKeyboardMovement()
    {
        // 페이드 전환과 기존 입력 차단 중 이전 방향 우선순위 제거
        var keyboard = Keyboard.current;

        if (keyboard == null || moveAction == null || !moveAction.enabled || !isActiveAndEnabled ||
            !movementEnabled || SceneFadeIn.IsTransitioning || PlayerMenuUI.BlocksWorldInput || GameSaveSystem.IsBusy || Time.timeScale == 0f)
        {
            moveInput = Vector2.zero;
            leftInputFrame = rightInputFrame = upInputFrame = downInputFrame = 0;
            return;
        }

        // WASD와 방향키의 새 누름 시점 기록
        if (keyboard.aKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame)
        {
            leftInputFrame = Time.frameCount;
        }

        if (keyboard.dKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame)
        {
            rightInputFrame = Time.frameCount;
        }

        if (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame)
        {
            upInputFrame = Time.frameCount;
        }

        if (keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame)
        {
            downInputFrame = Time.frameCount;
        }

        // 놓은 방향은 후보에서 제외하여 계속 누른 이전 방향으로 복귀
        int left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? leftInputFrame : -1;
        int right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? rightInputFrame : -1;
        int up = keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? upInputFrame : -1;
        int down = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? downInputFrame : -1;
        int horizontal = Mathf.Max(left, right);
        int vertical = Mathf.Max(up, down);
        moveInput = Vector2.zero;

        if (horizontal >= 0 && horizontal >= vertical)
        {
            moveInput = right >= left ? Vector2.right : Vector2.left;
        }
        else if (vertical >= 0)
        {
            moveInput = up >= down ? Vector2.up : Vector2.down;
        }
    }

    // 현재 Scene 카메라의 Y축 정렬 방식을 설정한다
    private void Start()
    {
        if (Camera.main == null)
            return;

        Camera.main.transparencySortMode = TransparencySortMode.CustomAxis;
        Camera.main.transparencySortAxis = new Vector3(0, 1, 0);
    }

    // 이동 가능 상태에 따라 방향 입력을 저장한다
    private void OnMove(InputValue value)
    {
        if (!isActiveAndEnabled || !movementEnabled || SceneFadeIn.IsTransitioning || PlayerMenuUI.BlocksWorldInput || GameSaveSystem.IsBusy || Time.timeScale == 0f)
        {
            moveInput = Vector2.zero;
            return;
        }

        // 합성 벡터 대신 키별 누름 순서로 이동 방향 결정
        ReadKeyboardMovement();
    }

    // 이동 가능 상태에서만 달리기 입력을 저장한다
    private void OnSprint(InputValue value)
    {
        isFasted = isActiveAndEnabled && movementEnabled && !SceneFadeIn.IsTransitioning && !PlayerMenuUI.BlocksWorldInput && !GameSaveSystem.IsBusy && Time.timeScale != 0f && value.isPressed;
    }

    // 페이드 완료 전 물리 이동 차단 및 평상시 이동 속도 적용
    private void FixedUpdate()
    {
        // 목적지 로딩에서 이동을 허용해도 공통 페이드 종료까지 속도 초기화
        if (!movementEnabled || SceneFadeIn.IsTransitioning || PlayerMenuUI.BlocksWorldInput || GameSaveSystem.IsBusy)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        Vector2 normalizedInput = GetCardinalInput();
        float speedMultiplier = isFasted ? 1.5f : 1f;

        rb.linearVelocity = normalizedInput * moveSpeed * speedMultiplier;

        if (!hasDirectionalAnimation)
        {
            HandleSpriteDirection();
        }
    }

    // Battle과 Map 사이에서 플레이어 이동 가능 상태를 변경한다
    public void SetMovementEnabled(bool enabled)
    {
        movementEnabled = enabled;

        if (enabled)
            return;

        moveInput = Vector2.zero;
        // 이동 제한 해제 후 과거 입력 순서 재사용 방지
        leftInputFrame = rightInputFrame = upInputFrame = downInputFrame = 0;
        isFasted = false;
        ShowStandingPose();

        if (rb != null)
            rb.linearVelocity = Vector2.zero;
    }


    // 컷신이 소유한 이동 방향과 속도를 기존 애니메이터에 전달
    public void SetCutsceneAnimation(Vector2 direction, float speed)
    {
        // 이동 종료 시 마지막 방향의 정지 그림 유지
        if (direction == Vector2.zero)
        {
            ShowStandingPose();
            return;
        }

        animationDirection = direction;
        if (direction.x != 0f)
        {
            isFacingRight = direction.x > 0f;
        }

        // 입력 제어가 비활성화된 동안에도 방향별 걷기 상태 갱신
        if (hasDirectionalAnimation && animator != null && animator.isActiveAndEnabled)
        {
            animator.SetFloat(MoveXId, direction.x);
            animator.SetFloat(MoveYId, direction.y);
            animator.SetFloat(WalkSpeedId, speed / Mathf.Max(moveSpeed, 0.01f));
            animator.SetBool(IsMovingId, true);
            isWalking = true;
        }
    }


    // 저장 좌표와 방향 복원 및 이전 세션의 이동 입력 초기화
    public void RestoreSaveTransform(Vector3 position, bool facingRight)
    {
        // 저장 좌표 적용 전 이전 이동 입력 정지
        SetMovementEnabled(false);
        transform.position = position;
        rb.position = position;

        if (isFacingRight != facingRight)
        {
            Flip();
        }

        // 기존 Player 파괴로 꺼진 이동 맵 복구 및 현재 입력 자산의 액션 재참조
        if (TryGetComponent<PlayerInput>(out var playerInput) && playerInput.actions != null)
        {
            moveAction = playerInput.actions.FindAction("Player/Move", false);

            if (moveAction != null)
            {
                playerInput.SwitchCurrentActionMap(moveAction.actionMap.name);
                moveAction.actionMap.Enable();
            }
        }

        SetMovementEnabled(true);

        // 메뉴 복귀 시 비활성화된 플레이어 카메라 리스너 복구
        foreach (var listener in GetComponentsInChildren<AudioListener>(true))
        {
            listener.enabled = true;
        }
    }


    // 좌우 입력 방향에 맞게 캐릭터 이미지를 뒤집는다
    private void HandleSpriteDirection()
    {
        if (moveInput.x > 0f && !isFacingRight)
            Flip();
        else if (moveInput.x < 0f && isFacingRight)
            Flip();
    }

    // 플레이어 Sprite의 좌우 방향을 반전한다
    private void Flip()
    {
        isFacingRight = !isFacingRight;

        if (hasDirectionalAnimation)
        {
            animationDirection = isFacingRight ? Vector2.right : Vector2.left;
            ShowStandingPose();
            return;
        }

        Vector3 scale = transform.localScale;
        scale.x *= -1f;
        transform.localScale = scale;
    }

    // 현재 Instance가 파괴될 때 싱글톤 참조를 정리한다
    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}
