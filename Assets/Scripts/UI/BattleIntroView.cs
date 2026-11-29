using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Player Canvas의 전투 인트로 패널에 참가자 정보를 표시하고 슬라이드 재생</summary>
[DisallowMultipleComponent]
public sealed class BattleIntroView : MonoBehaviour
{
    // 프리팹에서 편집할 패널과 그 아래에 배치한 이름 및 초상화
    [SerializeField] private RectTransform playerPanel;
    [SerializeField] private RectTransform npcPanel;
    [SerializeField] private Image playerPortrait;
    [SerializeField] private Image npcPortrait;
    [SerializeField] private TMP_Text playerName;
    [SerializeField] private TMP_Text npcName;

    // 실제 시간 기준 패널 이동 시간
    private const float EntranceDuration = 0.35f;
    private const float HoldDuration = 0.75f;
    private const float WindupDuration = 0.16f;
    private const float ChargeDuration = 0.1f;
    private const float WindupDistance = 72f;

    // 충돌 프레임에 시작하는 화면 반동과 카메라 복원 정보
    private const float ReboundDuration = 0.1f;
    private const float ReboundDistance = 10f;
    private const float ReboundReturnDuration = 0.1f;
    private const float ImpactStrength = 48f;
    private const float ImpactFrequency = 17f;
    private Camera impactCamera;
    private Vector3 cameraOrigin;

    // 전투 연출에 필요한 프리팹 참조와 플레이어 이미지 확인
    internal bool IsConfigured => playerPanel != null && npcPanel != null &&
        playerPortrait != null && playerPortrait.sprite != null && npcPortrait != null &&
        playerName != null && npcName != null;


    // 프리팹의 플레이어 그림을 유지하고 현재 전투 상대의 초상화와 이름 연결
    internal void Bind(CharacterData player, CharacterData opponent)
    {
        // 플레이어 그림은 프리팹에서, 상대 그림과 양쪽 이름은 전투 데이터에서 사용
        npcPortrait.sprite = opponent.BattlePortrait;
        playerName.text = player.Charactername;
        npcName.text = opponent.Charactername;

        // 두 머리 이미지를 인스펙터에서 정한 영역 안에 비율 유지 배치
        FitPortrait(playerPortrait, player.BattlePortraitHeadHeight);
        FitPortrait(npcPortrait, opponent.BattlePortraitHeadHeight);
    }


    // 화면 밖에서 프리팹 배치로 등장한 뒤 중앙에서 두 패널 접촉
    internal IEnumerator Play(RectTransform blackOverlay, System.Action onImpact)
    {
        // 프리팹 위치를 대치 지점으로 사용하고 화면 가장자리 안쪽으로 제한
        var playerPosition = playerPanel.anchoredPosition;
        var npcPosition = npcPanel.anchoredPosition;
        var playerContact = -playerPanel.rect.xMax * playerPanel.localScale.x;
        var npcContact = -npcPanel.rect.xMin * npcPanel.localScale.x;
        var screenHalfWidth = blackOverlay.rect.width * 0.5f;
        var playerLimit = -screenHalfWidth - playerPanel.rect.xMin * playerPanel.localScale.x;
        var npcLimit = screenHalfWidth - npcPanel.rect.xMax * npcPanel.localScale.x;
        var playerStandoff = Mathf.Min(playerContact, Mathf.Max(playerPosition.x, playerLimit));
        var npcStandoff = Mathf.Max(npcContact, Mathf.Min(npcPosition.x, npcLimit));

        // 안쪽 변을 화면 경계에 먼저 맞춰 활성화 프레임에도 패널이 튀어나오지 않도록 배치
        playerPanel.anchoredPosition = new Vector2(playerContact - screenHalfWidth, playerPosition.y);
        npcPanel.anchoredPosition = new Vector2(npcContact + screenHalfWidth, npcPosition.y);
        gameObject.SetActive(true);

        yield return SlideTo(playerStandoff, npcStandoff, EntranceDuration);
        yield return new WaitForSecondsRealtime(HoldDuration);

        // 좁은 화면에서도 두 패널이 같은 거리만큼 바깥쪽으로 물러난 뒤 돌진
        var windup = Mathf.Max(0f, Mathf.Min(WindupDistance, playerStandoff - playerLimit, npcLimit - npcStandoff));
        yield return SlideTo(playerStandoff - windup, npcStandoff + windup, WindupDuration);
        yield return SlideTo(playerContact, npcContact, ChargeDuration, accelerate: true);

        // 최초 접촉 시 공통 오버레이에 암전 시작 통지
        onImpact();

        // 접촉 후 화면 안쪽에서만 대칭으로 튕겨 나가도록 반동 거리 제한
        var rebound = Mathf.Max(0f, Mathf.Min(ReboundDistance, playerContact - playerLimit, npcLimit - npcContact));
        yield return ReboundOnImpact(blackOverlay.rect.height, rebound);
        yield return SlideTo(playerContact, npcContact, ReboundReturnDuration);
    }


    // 현재 위치에서 두 목표 위치까지 같은 진행률로 이동
    private IEnumerator SlideTo(float playerTarget, float npcTarget, float duration, bool accelerate = false)
    {
        // 세로 배치를 유지한 채 한 구간의 좌우 시작점 저장
        var playerStart = playerPanel.anchoredPosition;
        var npcStart = npcPanel.anchoredPosition;
        var elapsed = 0f;
        while (elapsed < duration)
        {
            yield return null;
            elapsed += Time.unscaledDeltaTime;
            // 돌진 구간만 감속 없이 접촉 순간까지 가속
            var time = Mathf.Clamp01(elapsed / duration);
            var progress = accelerate ? time * time * time : Mathf.SmoothStep(0f, 1f, time);
            playerPanel.anchoredPosition = new Vector2(Mathf.Lerp(playerStart.x, playerTarget, progress), playerStart.y);
            npcPanel.anchoredPosition = new Vector2(Mathf.Lerp(npcStart.x, npcTarget, progress), npcStart.y);
        }
    }


    // 충돌 프레임부터 패널을 바깥으로 튕기고 월드 카메라에 감쇠 흔들림 적용
    private IEnumerator ReboundOnImpact(float canvasHeight, float reboundDistance)
    {
        // 월드 카메라의 원래 위치와 서로 맞닿은 두 패널의 위치 보관
        impactCamera = Camera.main;
        var worldPerUnit = 0f;
        if (impactCamera != null)
        {
            cameraOrigin = impactCamera.transform.localPosition;
            worldPerUnit = impactCamera.orthographicSize * 2f / Mathf.Max(1f, canvasHeight);
        }

        var playerOrigin = playerPanel.anchoredPosition;
        var npcOrigin = npcPanel.anchoredPosition;
        var elapsed = 0f;
        while (elapsed < ReboundDuration)
        {
            // 첫 프레임에 최대 수평 반동을 주고 진동 폭을 빠르게 감쇠
            var phase = elapsed * ImpactFrequency * Mathf.PI * 2f;
            var remaining = 1f - elapsed / ReboundDuration;
            var separation = Vector2.right * (reboundDistance * (1f - remaining * remaining));
            var offset = new Vector2(Mathf.Cos(phase), Mathf.Sin(phase) * 0.6f) *
                (ImpactStrength * remaining * remaining);
            playerPanel.anchoredPosition = playerOrigin - separation + offset;
            npcPanel.anchoredPosition = npcOrigin + separation + offset;

            if (impactCamera != null)
            {
                // 화면의 패널과 맵이 같은 방향으로 움직이도록 카메라는 반대 방향으로 이동
                var cameraTransform = impactCamera.transform;
                cameraTransform.localPosition = cameraOrigin -
                    cameraTransform.localRotation * ((Vector3)offset * worldPerUnit);
            }

            yield return null;
            elapsed += Time.unscaledDeltaTime;
        }

        // 튕겨 나간 위치에서 중앙으로 복귀하기 전에 카메라 위치 복원
        playerPanel.anchoredPosition = playerOrigin - Vector2.right * reboundDistance;
        npcPanel.anchoredPosition = npcOrigin + Vector2.right * reboundDistance;
        RestoreImpactCamera();
    }


    // 씬 전환 중단이나 비활성화로 반동이 끊길 때 카메라 위치 복원
    private void OnDisable()
    {
        // Unity 코루틴 중단 시에도 카메라 오프셋 제거
        RestoreImpactCamera();
    }


    // 이번 충돌이 이동시킨 카메라의 로컬 위치 복원
    private void RestoreImpactCamera()
    {
        if (impactCamera != null)
        {
            impactCamera.transform.localPosition = cameraOrigin;
        }

        impactCamera = null;
    }


    // 초상화 영역의 RectTransform 안에 원본 상단 머리 부분을 가운데 정렬
    private static void FitPortrait(Image portrait, int headHeightPixels)
    {
        // 프리팹이 제공하는 마스크 크기와 캐릭터 원본 스프라이트 크기로 배율 계산
        var imageRect = portrait.rectTransform;
        var area = (RectTransform)imageRect.parent;
        var source = portrait.sprite.rect.size;
        var headHeight = headHeightPixels > 0 ? Mathf.Min(headHeightPixels, source.y) : source.y;
        var scale = Mathf.Min(area.rect.width / source.x, area.rect.height / headHeight);
        var topPadding = (area.rect.height - headHeight * scale) * 0.5f;

        // 윗변 기준으로 그림을 내려 배치하고 마스크로 몸 부분 가림
        imageRect.sizeDelta = source * scale;
        imageRect.anchoredPosition = Vector2.down * topPadding;

        if (area.TryGetComponent<RectMask2D>(out var mask))
        {
            mask.padding = new Vector4(0f, topPadding, 0f, topPadding);
        }
    }
}
