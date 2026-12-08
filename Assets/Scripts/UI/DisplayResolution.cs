using UnityEngine;

/// <summary>
/// 모든 시작 씬에서 데스크톱 모니터 해상도에 맞춘 전체 화면 적용
/// </summary>
internal static class DisplayResolution
{
    // 씬 로딩 전 모니터 해상도로 렌더링 크기 초기화
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
#if UNITY_STANDALONE && !UNITY_EDITOR
        // 이전 실행의 저장 해상도 대신 현재 모니터의 데스크톱 해상도 사용
        Resolution resolution = Screen.currentResolution;

        // 디스플레이 정보를 얻지 못한 경우 기존 네이티브 해상도 설정 유지
        if (resolution.width <= 0 || resolution.height <= 0)
        {
            Debug.LogWarning("모니터 해상도를 확인하지 못해 기본 화면 설정을 유지합니다");
            return;
        }

        // 모니터 표시 모드를 바꾸지 않고 해당 해상도의 전체 화면 요청
        Screen.SetResolution(resolution.width, resolution.height, FullScreenMode.FullScreenWindow);
#endif
    }
}
