using UnityEngine;

/// <summary>
/// NPC와 사물의 공통 상호작용 대상 선택 계약
/// </summary>
public interface IWorldInteractable
{
    bool CanInteract { get; }
    Vector2 InteractionPosition { get; }

    // 플레이어 위치에 따른 대상 범위 판정
    bool IsInRange(Vector2 playerPosition);

    // 선택된 대상의 상호작용 실행
    void Interact();
}
