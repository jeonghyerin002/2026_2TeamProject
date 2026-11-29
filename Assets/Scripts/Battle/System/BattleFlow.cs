using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Events;
using UnityEngine.Playables;
using UnityEngine.UI;

/// <summary>입력과 전투 규칙을 연결하고 문구, 애니메이션, HP 변화를 순서대로 연출한다</summary>
public class BattleFlow : MonoBehaviour
{
    [SerializeField] private BattleSystem battleSystem;
    [SerializeField] private BattleSkillPresenter skillPresenter; // 이미지와 효과음의 재생 담당
    [SerializeField] private TMP_Text battleText;
    [SerializeField] private Slider playerHp;
    [SerializeField] private Slider enemyHp;
    [SerializeField, Min(0f)] private float textDuration = 1.25f; // 양측 전투 문구의 공통 표시 시간(초)
    [SerializeField, Min(0f)] private float attackDelay = 0.2f; // 대화창이 사라진 뒤 양측 공격 연출을 시작하기까지의 시간(초)
    [SerializeField, Min(0f)] private float animationDuration = 0.5f;
    [SerializeField, Min(0f)] private float enemyHudHoldDuration = 0.7f; // 플레이어 타격 후 적 HP를 확인할 유지 시간(초)
    [SerializeField, Min(0f)] private float playerHudHoldDuration = 0.7f; // NPC 타격 후 플레이어 HP를 확인할 유지 시간(초)
    [SerializeField] private UnityEvent<string> onMessage = new();
    [SerializeField] private UnityEvent onPlayerAnimation = new();
    [SerializeField] private UnityEvent onEnemyAnimation = new();
    [SerializeField] private UnityEvent onStateChanged = new();

    private readonly Queue<string> messages = new();
    private Coroutine turnRoutine;
    private bool running;

    // 페이드 이후 첫 턴을 열기 전 NPC 입장 재생 상태
    private const int EnemyIntroPlayCount = 2;
    private Image enemyIntroImage;
    private AnimationClip enemyIntroClip;
    private Sprite enemyBattleSprite;
    private PlayableGraph enemyIntroGraph;
    private Coroutine enemyIntroRoutine;
    private float enemyIntroElapsed;
    private int enemyIntroPlaysCompleted;
    private bool hasStarted;

    public event Action<BattleState, BattleState, SkillData> AnimationRequested;
    public event Action PresentationEnded;
    public bool IsBusy => running;
    public bool IsShowingMessage { get; private set; } // 문구 표시 시간 동안만 대화창을 활성화하기 위한 상태
    public BattleSide? ActingSide { get; private set; } // 현재 연출 중인 행동 주체이며 행동 시작 전에는 null

    // 표시 이벤트를 구독한다
    private void OnEnable()
    {
        if (battleSystem == null)
            return;

        battleSystem.Message += QueueMessage;
        battleSystem.StateChanged += RefreshState;

        // 초기 시작 이후 다시 활성화된 경우 입장 연출 재개
        if (hasStarted && enemyIntroClip != null)
        {
            enemyIntroRoutine = StartCoroutine(PlayEnemyIntro());
        }
    }

    // 진행 중 Coroutine과 이벤트 구독을 정리한다
    private void OnDisable()
    {
        bool interrupted = running;

        // 비활성 상태에서는 입장 재생을 멈추고 다음 활성화까지 진행 시간 보관
        if (enemyIntroRoutine != null)
        {
            StopCoroutine(enemyIntroRoutine);
            enemyIntroRoutine = null;
        }

        ReleaseEnemyIntroGraph();

        if (turnRoutine != null)
            StopCoroutine(turnRoutine);

        if (skillPresenter != null)
            skillPresenter.Cancel();

        turnRoutine = null;
        running = false;
        ActingSide = null;
        IsShowingMessage = false;

        if (battleSystem == null)
            return;

        if (interrupted)
            battleSystem.StopBattle();

        battleSystem.Message -= QueueMessage;
        battleSystem.StateChanged -= RefreshState;
    }


    // 입장 클립 유무에 따라 첫 전투의 시작 시점 결정
    private void Start()
    {
        hasStarted = true;

        // 클립 미설정 및 Battle 씬 단독 실행의 기존 시작 경로
        if (enemyIntroClip == null)
        {
            StartBattle();
            return;
        }

        enemyIntroRoutine = StartCoroutine(PlayEnemyIntro());
    }


    // 배틀씬 초기 설정에서 NPC 입장 연출 수신
    internal void SetEnemyIntro(Image image, AnimationClip clip)
    {
        // 원본 클립과 씬의 표시 대상 보관
        enemyIntroImage = image;
        enemyIntroClip = clip;
        enemyBattleSprite = image.sprite;
    }


    // 씬 페이드 완료 후 클립을 한 번 평가하고 첫 턴 시작
    private IEnumerator PlayEnemyIntro()
    {
        // 코루틴 핸들 등록 이후 기존 씬 전환의 잠금 해제 대기
        do
        {
            yield return null;
        } while (SceneFadeIn.IsTransitioning);

        // Enemy Position의 Animator에 클립을 연결해 UI 스프라이트 키를 평가
        if (enemyIntroImage != null && enemyIntroClip != null && !enemyIntroClip.legacy && enemyIntroClip.length > 0f)
        {
            if (!enemyIntroImage.TryGetComponent(out Animator animator))
            {
                animator = enemyIntroImage.gameObject.AddComponent<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            var playable = AnimationPlayableUtilities.PlayClip(animator, enemyIntroClip, out enemyIntroGraph);
            enemyIntroGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);

            // 매 주기의 첫 프레임부터 재생하고 두 주기가 끝날 때까지 전투 입력 대기
            var clipLength = enemyIntroClip.length;

            while (enemyIntroImage != null && enemyIntroPlaysCompleted < EnemyIntroPlayCount)
            {
                playable.SetTime(enemyIntroElapsed);
                enemyIntroGraph.Evaluate(0f);
                yield return null;
                enemyIntroElapsed += Time.unscaledDeltaTime;

                // 주기 경계를 넘는 프레임에도 다음 재생의 시작 프레임 보존
                if (enemyIntroElapsed >= clipLength)
                {
                    enemyIntroElapsed = 0f;
                    enemyIntroPlaysCompleted++;
                }
            }
        }
        else
        {
            Debug.LogWarning("BattleFlow: NPC 입장에는 길이가 0보다 큰 비 Legacy 클립과 Enemy Image가 필요합니다.", this);
        }

        // 클립의 마지막 샘플에 의존하지 않고 기본 전투 이미지 복원 후 첫 턴 시작
        ReleaseEnemyIntroGraph();
        enemyIntroClip = null;
        enemyIntroImage = null;
        enemyBattleSprite = null;
        enemyIntroRoutine = null;
        StartBattle();
    }


    // 배틀 시작 또는 비활성화 시 입장 애니메이션 출력 해제
    private void ReleaseEnemyIntroGraph()
    {
        // 재생 그래프를 끊은 다음 기본 스프라이트를 UI에 다시 적용
        if (enemyIntroGraph.IsValid())
        {
            enemyIntroGraph.Destroy();
        }

        if (enemyIntroImage != null)
        {
            enemyIntroImage.sprite = enemyBattleSprite;
        }
    }


    // 진행 중인 연출을 정리하고 전투를 초기화한다
    public void StartBattle()
    {
        // 입장 재생 중 중복 시작 요청 차단
        if (enemyIntroRoutine != null)
        {
            return;
        }

        if (battleSystem == null)
        {
            Debug.LogError("BattleFlow: BattleSystem을 연결하세요.");
            return;
        }

        if (turnRoutine != null)
            StopCoroutine(turnRoutine);

        if (skillPresenter != null)
            skillPresenter.Cancel();

        turnRoutine = null;
        running = false;
        ActingSide = null;
        IsShowingMessage = false;
        messages.Clear();

        battleSystem.StartBattle();
    }

    // 플레이어와 적의 기술을 선택하고 한 턴을 실행한다
    public void SelectPlayerSkill(int skillIndex)
    {
        if (running || battleSystem == null || !battleSystem.SelectPlayerSkill(skillIndex))
            return;

        if (!battleSystem.SelectEnemySkill(battleSystem.EnemyState.GetAvailableSkill()))
            return;

        BeginResolution();
    }

    // 에테르 교체 후 적 행동을 한 턴으로 실행한다
    public bool SelectPlayerAether(int index)
    {
        if (running || battleSystem == null || !battleSystem.SelectPlayerAether(index))
            return false;

        BeginResolution();
        return true;
    }

    // 전체 PP 소진 상태에서 발버둥을 사용한다
    public void SelectStruggle()
    {
        SelectPlayerSkill(-1);
    }

    // 중복 실행을 막고 전투 행동 연출을 시작한다
    private void BeginResolution()
    {
        running = true;
        RefreshState();
        turnRoutine = StartCoroutine(ResolveTurn());
    }

    // 선택된 행동과 전투 메시지를 순서대로 처리한다
    private IEnumerator ResolveTurn()
    {
        yield return ShowMessages();

        while (battleSystem.Phase == TurnPhase.Resolving)
        {
            if (!battleSystem.TryGetNextAction(out BattleState actor, out BattleState target, out SkillData skill))
                break;

            yield return ResolveAction(actor, target, skill);

            battleSystem.CompleteAction();

            yield return ShowMessages();
        }

        turnRoutine = null;
        running = false;
        ActingSide = null;

        RefreshState();

        // 최종 승패 문구까지 모두 표시된 후 종료 연출 완료를 알린다
        if (battleSystem.Phase == TurnPhase.Ended)
            PresentationEnded?.Invoke();
    }

    // 행동 가능 여부부터 피해와 부가효과까지 순서대로 처리한다
    private IEnumerator ResolveAction(BattleState actor, BattleState target, SkillData skill)
    {
        // HP와 PP가 바뀌기 전에 행동 주체를 정해 피격 대상의 HUD로 전환한다.
        ActingSide = actor == battleSystem.PlayerState ? BattleSide.Player : BattleSide.Enemy;
        bool ready = BattleResolver.TryBegin(actor, target, skill, out BattleResolveResult blocked);

        RefreshState();

        if (!ready)
        {
            if (!string.IsNullOrEmpty(blocked.Message))
                yield return ShowText($"{actor.Character.Charactername}: {blocked.Message}");

            yield break;
        }

        yield return ShowText(
            $"{actor.Character.Charactername}이(가) {(skill != null ? skill.Skillname : "발버둥")}을(를) 사용했다!");

        // 대화창이 사라진 뒤 짧은 간격을 두고 양측 공격 연출을 시작한다.
        yield return new WaitForSeconds(attackDelay);

        if (!BattleResolver.IsHit(skill))
        {
            yield return ShowText("그러나 공격은 빗나갔다!");
            yield break;
        }

        BattleResolveResult result = default;
        string effect = null;
        if (skillPresenter != null)
        {
            yield return skillPresenter.Play(actor == battleSystem.PlayerState,
                skill != null ? skill.Presentation : null, animationDuration, () =>
                {
                    result = BattleResolver.ApplyDamage(actor, target, skill);
                    effect = BattleResolver.ApplyEffects(actor, target, skill, result);
                    RefreshState();
                    return result;
                }, battleSystem.PlayerState.Character, battleSystem.EnemyState.Character,
                skill != null ? skill.Type : ElementType.Normal);

            if (!skillPresenter.Completed)
            {
                battleSystem.StopBattle();
                yield break;
            }
        }
        else
        {
            // 재생 담당을 연결하지 않은 기존 씬은 이전 이벤트 경로를 유지한다.
            AnimationRequested?.Invoke(actor, target, skill);

            if (actor == battleSystem.PlayerState)
                onPlayerAnimation.Invoke();
            else
                onEnemyAnimation.Invoke();

            if (animationDuration > 0f)
                yield return new WaitForSeconds(animationDuration);

            result = BattleResolver.ApplyDamage(actor, target, skill);
            effect = BattleResolver.ApplyEffects(actor, target, skill, result);
        }

        RefreshState();

        // 다음 행동에서 HUD가 전환되기 전에 피격 대상의 감소한 HP를 읽을 시간을 확보한다.
        float hudHoldDuration = actor == battleSystem.PlayerState ? enemyHudHoldDuration : playerHudHoldDuration;
        if (result.Damage > 0 && hudHoldDuration > 0f)
            yield return new WaitForSeconds(hudHoldDuration);

        if (skill == null || skill.Damage > 0)
        {
            if (result.Effectiveness == 0f)
                yield return ShowText("효과가 없는 듯하다...");
            else if (result.Effectiveness > 1f)
                yield return ShowText("효과가 굉장했다!");
            else if (result.Effectiveness < 1f)
                yield return ShowText("효과가 별로인 듯하다...");

            if (result.Critical)
                yield return ShowText("급소에 맞았다!");
        }

        if (!string.IsNullOrEmpty(effect))
            yield return ShowText(effect);
    }

    // 기절과 경험치 및 전투 종료 문구를 순서대로 표시한다
    private IEnumerator ShowMessages()
    {
        while (messages.Count > 0)
            yield return ShowText(messages.Dequeue());
    }

    // 전투 문구를 설정된 시간만큼 표시한 뒤 다음 공격 연출 전에 대화창을 숨긴다
    private IEnumerator ShowText(string message)
    {
        if (battleText != null)
            battleText.text = message;

        IsShowingMessage = true;
        RefreshState();
        onMessage.Invoke(message);

        if (textDuration > 0f)
            yield return new WaitForSeconds(textDuration);

        IsShowingMessage = false;
        RefreshState();
    }

    // 규칙 계층에서 발생한 문구를 표시 대기열에 등록한다
    private void QueueMessage(string message)
    {
        messages.Enqueue(message);
    }

    // 현재 HP와 연결된 외부 UI를 갱신한다
    private void RefreshState()
    {
        if (battleSystem == null)
            return;

        SetHp(playerHp, battleSystem.PlayerState);
        SetHp(enemyHp, battleSystem.EnemyState);
        onStateChanged.Invoke();
    }

    // 연결된 HP Slider를 현재 전투 상태로 갱신한다
    private static void SetHp(Slider slider, BattleState state)
    {
        if (slider == null || state == null)
            return;

        slider.maxValue = state.MaxHp;
        slider.value = state.CurrentHp;
    }
}
