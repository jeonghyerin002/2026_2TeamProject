using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 플레이어의 F키 입력을 거리상 가장 가까운 단일 대상에 전달
/// </summary>
public static class WorldInteraction
{
    // 활성 대상 등록 및 동일 프레임 중복 실행 방지
    private static readonly HashSet<MonoBehaviour> Targets = new HashSet<MonoBehaviour>();
    private static int lastInteractionFrame = -1;


    // 도메인 재로드 비활성 상태에서도 이전 대상과 입력 기록 초기화
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        // 이전 플레이 세션의 정적 참조 제거
        Targets.Clear();
        lastInteractionFrame = -1;
    }


    // 활성 대상 등록
    public static void Register(MonoBehaviour target)
    {
        // Unity 수명과 공통 계약 확인
        if (target != null && target is IWorldInteractable)
        {
            Targets.Add(target);
        }
    }


    // 비활성 대상 등록 해제
    public static void Unregister(MonoBehaviour target)
    {
        // 파괴 콜백에서도 보관된 참조 제거
        Targets.Remove(target);
    }


    // 입력 가능 상태 확인 후 가장 가까운 대상 하나 실행
    public static void ProcessInput(PlayerController player)
    {
        // 대화와 메뉴 및 씬 전환 중 월드 입력 차단
        if (player == null || !player.IsMovementEnabled || SceneFadeIn.IsTransitioning ||
            PlayerMenuUI.BlocksWorldInput || GameSaveSystem.IsBusy || Time.timeScale == 0f ||
            Keyboard.current == null || !Keyboard.current.fKey.wasPressedThisFrame ||
            lastInteractionFrame == Time.frameCount)
        {
            return;
        }

        // 등록된 대상 중 사용 가능한 최단 거리 대상 선택
        MonoBehaviour selected = null;
        var bestDistance = float.PositiveInfinity;
        Vector2 position = player.transform.position;
        foreach (var target in Targets)
        {
            if (target == null || !target.isActiveAndEnabled)
            {
                continue;
            }

            var interactable = (IWorldInteractable)target;
            if (!interactable.CanInteract || !interactable.IsInRange(position))
            {
                continue;
            }

            var distance = (interactable.InteractionPosition - position).sqrMagnitude;
            if (distance < bestDistance || (distance == bestDistance &&
                (selected == null || target.GetInstanceID() < selected.GetInstanceID())))
            {
                bestDistance = distance;
                selected = target;
            }
        }

        // 실행 전에 입력 소비 처리로 재진입 차단
        if (selected != null)
        {
            lastInteractionFrame = Time.frameCount;
            ((IWorldInteractable)selected).Interact();
        }
    }
}
