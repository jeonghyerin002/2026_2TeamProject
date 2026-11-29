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
    private const float ContactDuration = 0.5f;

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
    internal IEnumerator Play(RectTransform blackOverlay)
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
        yield return SlideTo(playerContact, npcContact, ContactDuration);
    }


    // 현재 위치에서 두 목표 위치까지 같은 진행률로 이동
    private IEnumerator SlideTo(float playerTarget, float npcTarget, float duration)
    {
        // 세로 배치를 유지한 채 한 구간의 좌우 시작점 저장
        var playerStart = playerPanel.anchoredPosition;
        var npcStart = npcPanel.anchoredPosition;
        var elapsed = 0f;
        while (elapsed < duration)
        {
            yield return null;
            elapsed += Time.unscaledDeltaTime;
            // 화면 주사율과 무관하게 양쪽 패널이 함께 목표 위치에 도달
            var progress = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            playerPanel.anchoredPosition = new Vector2(Mathf.Lerp(playerStart.x, playerTarget, progress), playerStart.y);
            npcPanel.anchoredPosition = new Vector2(Mathf.Lerp(npcStart.x, npcTarget, progress), npcStart.y);
        }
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
