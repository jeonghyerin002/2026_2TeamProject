using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.Serialization;

/// <summary>풀의 눕힘과 복원 및 플레이어 발과 풀 밑동의 높이에 따른 앞뒤 표시</summary>
[RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
[DisallowMultipleComponent]
public sealed class BushStepEffect : MonoBehaviour
{
    /// <summary>야생 동물 원본과 상대 선택 가중치</summary>
    [System.Serializable]
    private struct WildAnimal
    {
        // 출현 대상과 유효 목록 내 선택 비율
        [SerializeField] private CharacterData characterData;
        [InspectorName("출현 비율"), Tooltip("0이면 출현 제외, 다른 항목과의 상대 비율" )]
        [SerializeField, Min(0f)] private float weight;

        public CharacterData Character => characterData;
        public float Weight => weight;
    }

    // 칸마다 고정 10% 조우 및 목록 내 동물별 상대 비율
    private const float EncounterChance = 0.1f;
    [Tooltip("유효한 CharacterData와 양수 가중치만 선택 대상\n예: 1과 3은 조우 시 각각 25%, 75%")]
    [FormerlySerializedAs("wildMonsters")]
    [InspectorName("Wild Animals")]
    [SerializeField] private List<WildAnimal> wildAnimals = new List<WildAnimal>();

    // 씬 진입 및 전투 복귀 직후 재조우 방지용 이전 좌표
    private Vector3Int lastEncounterCell;
    private bool hasEncounterCell;
    private bool encounterStepPending;
    private bool hasWarnedInvalidWildAnimals;
    private PlayerBattleData encounterPlayerData;
    private DialogManager encounterDialog;
    private AetherEquipmentUI encounterEquipment;
    // 플레이어 발 위치 설정
    [SerializeField] private Vector3 footOffset = Vector3.zero;

    // 풀 밑동 바로 아래에 있는 발의 접촉 허용 거리
    [Min(0f)]
    [SerializeField] private float contactBelowPadding = 0.12f;

    // 밟은 풀의 높이와 눕힘 및 복원 시간 설정
    [Range(0.1f, 1f)]
    [SerializeField] private float pressedHeight = 0.35f;
    [Min(0f)]
    [SerializeField] private float pressDuration = 0.1f;
    [Min(0f)]
    [SerializeField] private float recoverDuration = 0.25f;

    // 씬의 풀 타일맵과 현재 플레이어 참조 보관
    private Tilemap bushTilemap;
    private TilemapRenderer bushRenderer;
    private PlayerController player;
    private SpriteRenderer playerRenderer;
    private Vector3Int pressedCell;
    private bool hasFootContact;

    // 칸별 표시 이미지와 눕힘 진행도 및 원본 타일 상태 보관
    private readonly List<BushState> bushes = new List<BushState>();

    private sealed class BushState
    {
        public Vector3Int Cell;
        public TileBase Tile;
        public Matrix4x4 OriginalMatrix;
        public TileFlags OriginalFlags;
        public Color OriginalColor;
        public SpriteRenderer DisplayRenderer;
        public Vector3 BottomPivot;
        public float Amount;
    }

    // 필수 타일맵 참조 확인
    private void Awake()
    {
        // 동일 오브젝트의 필수 컴포넌트 캐싱
        bushTilemap = GetComponent<Tilemap>();
        bushRenderer = GetComponent<TilemapRenderer>();

        if (bushTilemap == null || bushRenderer == null)
        {
            Debug.LogError("BushStepEffect: 같은 오브젝트에 Tilemap과 TilemapRenderer가 필요합니다", this);
            enabled = false;
        }
    }


    // 활성화 시 풀 칸마다 독립적인 표시 이미지 준비
    private void OnEnable()
    {
        // 필수 참조 확인 후 기존 풀 배치에서 표시 상태 생성
        if (bushTilemap == null)
        {
            return;
        }

        foreach (var cell in bushTilemap.cellBounds.allPositionsWithin)
        {
            AddBushRenderer(cell);
        }
    }


    // 이동 적용 후 발 위치 확인 및 풀 눕힘 상태 갱신
    private void LateUpdate()
    {
        // 현재 밟은 칸 확인 후 눕힘 및 복원 진행
        TrackPlayerCell();
        UpdateBushes();
        CheckWildEncounter();
    }


    // 씬 초기화 후 공용 UI의 입력 제한 참조 보관
    private void Start()
    {
        // 매 프레임 검색 없이 씬별 대화와 장비 UI 캐싱
        encounterDialog = FindFirstObjectByType<DialogManager>();
        encounterEquipment = FindFirstObjectByType<AetherEquipmentUI>(FindObjectsInactive.Include);
    }


    // 실제 타일 좌표가 바뀐 경우에만 야생 전투 판정
    private void CheckWildEncounter()
    {
        // 교체된 플레이어의 현재 칸을 기준점으로 사용
        if (player == null || !player.isActiveAndEnabled)
        {
            hasEncounterCell = false;
            encounterStepPending = false;
            return;
        }

        var cell = bushTilemap.WorldToCell(player.transform.TransformPoint(footOffset));
        bool changed = hasEncounterCell && cell != lastEncounterCell;
        lastEncounterCell = cell;
        hasEncounterCell = true;
        encounterStepPending |= changed;

        // 이동 차단과 순간이동 중에도 기준점만 갱신하여 지연 조우 방지
        if (!player.IsMovementEnabled ||
            BattleSession.IsActive || SceneFadeIn.IsTransitioning || PlayerMenuUI.BlocksWorldInput ||
            GameSaveSystem.IsBusy || Time.timeScale == 0f ||
            (encounterDialog != null && encounterDialog.IsOpen) ||
            (encounterEquipment != null && encounterEquipment.BlocksWorldInput))
        {
            encounterStepPending = false;
            return;
        }

        // 타일 경계 이후 발이 실제 풀 밑동에 닿을 때 한 번만 판정
        if (!encounterStepPending || !hasFootContact)
        {
            return;
        }

        encounterStepPending = false;

        // 장비와 생존 조건 충족 후 칸당 10% 조우 판정
        if (encounterPlayerData == null || encounterPlayerData.gameObject != player.gameObject)
        {
            encounterPlayerData = player.GetComponent<PlayerBattleData>();
        }

        if (encounterPlayerData == null || !encounterPlayerData.IsValid ||
            encounterPlayerData.CurrentHp <= 0 || Random.value >= EncounterChance)
        {
            return;
        }

        // 빈 목록과 무효 데이터를 제외한 상대 가중치 추첨
        if (wildAnimals == null)
        {
            return;
        }

        double total = 0;
        foreach (var animal in wildAnimals)
        {
            if (IsSelectable(animal))
            {
                total += animal.Weight;
            }
        }

        if (total <= 0)
        {
            // 설정 오류로 조우가 묵살되지 않도록 원인을 최초 한 번 안내
            if (!hasWarnedInvalidWildAnimals)
            {
                Debug.LogWarning("BushStepEffect: Wild Animals에 유효한 CharacterData와 0보다 큰 출현 비율을 설정하세요", this);
                hasWarnedInvalidWildAnimals = true;
            }

            return;
        }

        hasWarnedInvalidWildAnimals = false;

        double roll = Random.value * total;
        CharacterData enemy = null;
        foreach (var animal in wildAnimals)
        {
            if (!IsSelectable(animal))
            {
                continue;
            }

            enemy = animal.Character;
            roll -= animal.Weight;

            if (roll < 0)
            {
                break;
            }
        }

        // 기존 전투 연출과 복귀 흐름에 야생 세션 전달
        if (!BattleSession.BeginWild(enemy, gameObject.scene.name, player.transform.position))
        {
            return;
        }

        player.SetMovementEnabled(false);

        if (!SceneFadeIn.LoadBattleScene("Battle", encounterPlayerData.Character, enemy, player.GetBattleIntroTemplate()))
        {
            // 씬 전환 요청 거절 시 세션과 이동 상태 복구
            Debug.LogWarning("BushStepEffect: Battle 씬 전환 실패, 활성 SceneFadeIn과 빌드 씬 등록 확인 필요", this);
            BattleSession.Clear();
            player.SetMovementEnabled(true);
        }
    }


    // 비어 있거나 잘못된 전투 데이터와 비정상 가중치 제외
    private static bool IsSelectable(WildAnimal animal)
    {
        // 원본 유효성 확인 후 유한한 양수 가중치만 허용
        return animal.Character != null && animal.Character.IsValid &&
            animal.Weight > 0f && !float.IsInfinity(animal.Weight);
    }

    // 플레이어 발과 풀 밑동 영역의 접촉 여부를 매 프레임 확인
    private void TrackPlayerCell()
    {
        // 씬 이동이나 저장 복원으로 교체된 플레이어 참조 갱신
        if (player != PlayerController.Instance)
        {
            player = PlayerController.Instance;
            playerRenderer = player != null ? player.GetComponent<SpriteRenderer>() : null;

            // 새로 추가된 타일도 플레이어와 동일한 정렬 순서 사용
            if (playerRenderer != null)
            {
                bushRenderer.sortingOrder = playerRenderer.sortingOrder;
            }
        }

        // 같은 칸 안에서도 발이 풀을 벗어나면 복원 시작
        hasFootContact = false;

        if (player == null || !player.isActiveAndEnabled)
        {
            return;
        }

        // 하단 중앙 피벗의 발 위치를 타일 좌표로 변환
        var footPosition = player.transform.TransformPoint(footOffset);
        var cell = bushTilemap.WorldToCell(footPosition);

        if (!IsFootOnBush(cell, footPosition))
        {
            // 발이 아래쪽 칸에 있어도 바로 위 풀의 밑동과 접촉 가능
            cell += Vector3Int.up;

            if (!IsFootOnBush(cell, footPosition))
            {
                return;
            }
        }

        // 접촉 중인 칸만 눕힌 상태 유지
        pressedCell = cell;
        hasFootContact = true;
        AddBushRenderer(cell);
    }


    // 풀의 원본 좌표에서 눌린 밑동 영역과 발 위치 비교
    private bool IsFootOnBush(Vector3Int cell, Vector3 footPosition)
    {
        // 타일 전체 사각형 대신 풀 이미지의 바닥 부분만 검사
        var sprite = bushTilemap.GetSprite(cell);

        if (sprite == null)
        {
            return false;
        }

        // 눕힘 진행 중인 행렬로 판정 영역이 흔들리지 않도록 원본 사용
        var originalMatrix = bushTilemap.GetTransformMatrix(cell);

        foreach (var bush in bushes)
        {
            if (bush.Cell == cell && bush.Tile == bushTilemap.GetTile(cell))
            {
                originalMatrix = bush.OriginalMatrix;
                break;
            }
        }

        // 발을 타일 이미지의 원본 좌표로 변환하여 회전과 스케일 반영
        var tilePoint = bushTilemap.transform.InverseTransformPoint(footPosition) -
            bushTilemap.GetCellCenterLocal(cell);
        var spritePoint = (bushTilemap.orientationMatrix * originalMatrix).inverse.MultiplyPoint3x4(tilePoint);
        var bounds = sprite.bounds;
        var contactTop = bounds.min.y + bounds.size.y * pressedHeight;
        return spritePoint.x >= bounds.min.x && spritePoint.x <= bounds.max.x &&
            spritePoint.y >= bounds.min.y - contactBelowPadding && spritePoint.y <= contactTop;
    }


    // 풀 칸의 원본 상태 보관 및 개별 표시 이미지 생성
    private void AddBushRenderer(Vector3Int cell)
    {
        // 이미 준비된 칸의 표시 상태 재사용
        foreach (var bush in bushes)
        {
            if (bush.Cell == cell)
            {
                return;
            }
        }

        // 기존 풀 이미지의 바닥을 변형 기준점으로 사용
        var sprite = bushTilemap.GetSprite(cell);

        if (sprite == null)
        {
            return;
        }

        var state = new BushState
        {
            Cell = cell,
            Tile = bushTilemap.GetTile(cell),
            OriginalMatrix = bushTilemap.GetTransformMatrix(cell),
            OriginalFlags = bushTilemap.GetTileFlags(cell),
            OriginalColor = bushTilemap.GetColor(cell),
            BottomPivot = new Vector3(0f, sprite.bounds.min.y, 0f)
        };
        // 밟기 여부와 관계없이 칸별 앞뒤 정렬에 사용할 이미지 생성
        var pressedObject = new GameObject("Bush Display");
        pressedObject.layer = gameObject.layer;
        pressedObject.transform.SetParent(transform, false);
        state.DisplayRenderer = pressedObject.AddComponent<SpriteRenderer>();
        state.DisplayRenderer.sprite = sprite;
        state.DisplayRenderer.sharedMaterial = bushRenderer.sharedMaterial;
        state.DisplayRenderer.sortingLayerID = bushRenderer.sortingLayerID;
        state.DisplayRenderer.color = state.OriginalColor * bushTilemap.color;
        state.DisplayRenderer.sortingOrder = bushRenderer.sortingOrder;
        bushes.Add(state);
        bushTilemap.RemoveTileFlags(cell, TileFlags.LockColor);
        bushTilemap.SetColor(cell, Color.clear);
        UpdateDisplayRenderer(state, state.OriginalMatrix);
    }


    // 현재 밟은 칸은 눕히고 지나간 칸은 부드럽게 원상 복원
    private void UpdateBushes()
    {
        // 칸별 독립 상태로 인접 풀 이동과 빠른 재진입 처리
        for (var index = bushes.Count - 1; index >= 0; index--)
        {
            var bush = bushes[index];

            if (bushTilemap.GetTile(bush.Cell) != bush.Tile)
            {
                // 외부에서 교체한 타일의 행렬과 잠금 상태 변경 방지
                RemoveDisplayRenderer(bush);
                bushes.RemoveAt(index);
                AddBushRenderer(bush.Cell);
                continue;
            }

            var isPressed = hasFootContact && pressedCell == bush.Cell;
            var duration = isPressed ? pressDuration : recoverDuration;
            var step = duration > 0f ? Time.deltaTime / duration : 1f;
            bush.Amount = Mathf.MoveTowards(bush.Amount, isPressed ? 1f : 0f, step);

            // 원본 회전과 스케일을 보존하고 바닥 기준으로 높이만 낮춤
            var height = Mathf.Lerp(1f, pressedHeight, Mathf.SmoothStep(0f, 1f, bush.Amount));
            var compression = Matrix4x4.Translate(bush.BottomPivot) *
                Matrix4x4.Scale(new Vector3(1f, height, 1f)) * Matrix4x4.Translate(-bush.BottomPivot);
            var matrix = bush.OriginalMatrix * compression;
            UpdateDisplayRenderer(bush, matrix);
        }
    }


    // 풀 이미지의 눕힘 적용 및 발과 원래 밑동 높이에 따른 앞뒤 정렬
    private void UpdateDisplayRenderer(BushState bush, Matrix4x4 matrix)
    {
        // 원본 타일 행렬을 변경하지 않고 표시 이미지에만 눕힘 적용
        var orientedMatrix = bushTilemap.orientationMatrix * matrix;
        bush.DisplayRenderer.transform.localPosition = bushTilemap.GetCellCenterLocal(bush.Cell) +
            orientedMatrix.MultiplyPoint3x4(Vector3.zero);
        bush.DisplayRenderer.transform.localRotation = orientedMatrix.rotation;
        bush.DisplayRenderer.transform.localScale = orientedMatrix.lossyScale;
        bush.DisplayRenderer.color = bush.OriginalColor * bushTilemap.color;
        var playerOrder = playerRenderer != null ? playerRenderer.sortingOrder : bushRenderer.sortingOrder;

        if (player == null || playerRenderer == null)
        {
            bush.DisplayRenderer.sortingOrder = playerOrder;
            return;
        }

        // 눕힌 높이와 무관한 원래 밑동을 기준으로 정렬 전환
        var originalMatrix = bushTilemap.orientationMatrix * bush.OriginalMatrix;
        var basePosition = bushTilemap.transform.TransformPoint(bushTilemap.GetCellCenterLocal(bush.Cell) +
            originalMatrix.MultiplyPoint3x4(bush.BottomPivot));
        var footPosition = player.transform.TransformPoint(footOffset);
        bush.DisplayRenderer.sortingOrder = playerOrder + (footPosition.y >= basePosition.y ? 1 : -1);
    }


    // 사용이 끝난 풀 표시 이미지 제거
    private void RemoveDisplayRenderer(BushState bush)
    {
        // 지연 파괴 전 화면에서 즉시 숨김
        if (bush.DisplayRenderer != null)
        {
            bush.DisplayRenderer.gameObject.SetActive(false);
            Destroy(bush.DisplayRenderer.gameObject);
            bush.DisplayRenderer = null;
        }
    }


    // 변형 종료 또는 비활성화 시 원래 타일 상태 복원
    private void RestoreBush(BushState bush)
    {
        // 복원 완료와 비활성화에서 공통으로 전용 이미지 정리
        RemoveDisplayRenderer(bush);

        // 씬 종료 중 파괴된 타일맵이나 외부에서 교체한 타일 제외
        if (bushTilemap == null || bushTilemap.GetTile(bush.Cell) != bush.Tile)
        {
            return;
        }

        // 행렬 적용 후 기존 Inspector 잠금 상태 복원
        bushTilemap.SetTransformMatrix(bush.Cell, bush.OriginalMatrix);
        bushTilemap.SetColor(bush.Cell, bush.OriginalColor);
        bushTilemap.SetTileFlags(bush.Cell, bush.OriginalFlags);
    }


    // 비활성화 및 씬 종료 시 풀 상태와 발 접촉 기록 복원
    private void OnDisable()
    {
        // 비활성화나 씬 종료 시 눕힌 풀의 원래 행렬과 잠금 복원
        foreach (var bush in bushes)
        {
            RestoreBush(bush);
        }

        bushes.Clear();
        hasEncounterCell = false;
        encounterStepPending = false;

        hasFootContact = false;
    }
}
