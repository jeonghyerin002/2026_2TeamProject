using UnityEngine;

/// <summary>씬 진입 시 적용할 BGM 정책과 곡 설정 보관</summary>
[DisallowMultipleComponent]
public sealed class SceneBgm : MonoBehaviour
{
    /// <summary>씬 진입 시 BGM 처리 방식</summary>
    public enum PlaybackMode
    {
        Play,
        Keep,
        Stop
    }

    // 씬 진입 시 공통 재생기에 전달할 설정
    [Tooltip("Play: 지정 곡 재생 / Keep: 이전 곡 유지 / Stop: 정지")]
    [SerializeField] private PlaybackMode mode = PlaybackMode.Play;
    [SerializeField] private AudioClip clip;
    [Range(0f, 1f)]
    [SerializeField] private float volume = 0.7f;
    [Tooltip("곡 교체 시 페이드아웃과 페이드인 각각에 사용할 시간(초)")]
    [Min(0f)]
    [SerializeField] private float fadeDuration = 0.4f;

    // 진입 연출과 동일한 곡 및 음량을 사용할 선택 전투 설정
    [Tooltip("연결 시 Clip과 Volume 대신 공용 전투 설정 사용")]
    [SerializeField] private BattleBgmSettings battleSettings;

    public PlaybackMode Mode => mode;
    public AudioClip Clip => clip;
    public float Volume => battleSettings != null ? battleSettings.Volume : volume;
    public float FadeDuration => fadeDuration;


    // 활성 전투의 NPC ID에 따른 씬 재생곡 조회
    public AudioClip GetPlaybackClip()
    {
        // Battle 씬만 진입 연출과 같은 공용 설정 사용
        if (battleSettings != null)
        {
            return battleSettings.GetPlaybackClip();
        }

        // 맵은 전투 세션과 무관하게 해당 씬의 곡 사용
        return clip;
    }
}
