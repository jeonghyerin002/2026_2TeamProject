using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>씬 간 BGM 재생 유지 및 씬 설정에 따른 곡 전환</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class BgmManager : MonoBehaviour
{
    // 자동 생성한 공통 재생기의 단일 소유권
    private static BgmManager instance;

    // BGM 전용 출력과 중복 전환 방지
    private const float DefaultFadeDuration = 0.4f;
    private AudioSource audioSource;
    private Coroutine transitionRoutine;
    private float currentTrackVolume;


    // Domain Reload 비활성 상태의 이전 실행 참조 초기화
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetInstance()
    {
        // 새 Play 세션의 소유권 초기화
        instance = null;
    }


    // 시작 씬과 무관하게 BGM 전용 루트 자동 생성
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        // 씬 오브젝트 수명과 독립적인 재생기 구성
        if (instance != null)
        {
            return;
        }

        var root = new GameObject("BGM Manager");
        root.AddComponent<BgmManager>();
    }


    // 중복 재생기 차단 및 2D 반복 출력 구성
    private void Awake()
    {
        // 자동 생성한 재생기만 유지하여 씬마다 중첩 재생 방지
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        audioSource = GetComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = true;
        audioSource.spatialBlend = 0f;
        audioSource.volume = 0f;
    }


    // 활성 기간의 씬 진입 구독 및 재활성화 시 설정 복원
    private void OnEnable()
    {
        if (instance != this)
        {
            return;
        }

        // 첫 씬은 sceneLoaded에서 처리하고 재활성화는 현재 씬에서 복원
        SceneManager.sceneLoaded += HandleSceneLoaded;
        var scene = SceneManager.GetActiveScene();

        if (scene.IsValid() && scene.isLoaded)
        {
            ApplyScene(scene);
        }
    }


    // 구독 해제 및 진행 중인 전환과 출력 정리
    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        CancelTransition();

        if (audioSource != null)
        {
            audioSource.Stop();
            audioSource.clip = null;
        }
    }


    // 소유한 재생기 파괴 시 정적 참조 해제
    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }


    // 수락된 전투 전환의 연출 시작과 동시에 전투곡 출력
    internal static void PlayBattleIntroMusic()
    {
        // 자동 생성한 재생기와 공용 에셋의 필수 참조 확인
        if (instance == null || !instance.isActiveAndEnabled)
        {
            Debug.LogError("BGM: 전투 연출을 재생할 BgmManager가 없습니다.");
            return;
        }

        var settings = Resources.Load<BattleBgmSettings>("BattleBgmSettings");

        if (settings == null)
        {
            Debug.LogError("BGM: Resources/BattleBgmSettings 에셋을 연결하세요.");
            return;
        }

        AudioClip clip = settings.GetPlaybackClip();

        if (clip == null)
        {
            Debug.LogError("BGM: 공용 전투 설정의 기본 전투곡을 연결하세요.", settings);
            return;
        }

        // 맵 곡 페이드아웃 대기 없이 연출 첫 프레임부터 전투곡 재생
        instance.ChangeTrack(clip, settings.Volume, 0f);
    }


    // 일반 씬 교체 시 목적지 설정 적용
    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // 보조 Additive 씬 로딩에 의한 현재 BGM 교체 방지
        if (mode == LoadSceneMode.Single)
        {
            ApplyScene(scene);
        }
    }


    // 로드한 씬의 활성 BGM 설정 조회 및 정책 적용
    private void ApplyScene(Scene scene)
    {
        SceneBgm settings = null;

        // 영속 오브젝트와 다른 씬을 제외한 목적지 씬 내부 조회
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var candidate in root.GetComponentsInChildren<SceneBgm>())
            {
                if (!candidate.isActiveAndEnabled)
                {
                    continue;
                }

                if (settings != null)
                {
                    Debug.LogError($"BGM: '{scene.name}' 씬에는 활성 SceneBgm을 하나만 배치하세요.", candidate);
                    ChangeTrack(null, 0f, DefaultFadeDuration);
                    return;
                }

                settings = candidate;
            }
        }

        // 명시적인 Keep과 설정 누락을 구분하여 이전 곡의 잔류 방지
        if (settings == null)
        {
            Debug.LogWarning($"BGM: '{scene.name}' 씬에 SceneBgm 설정이 없어 재생을 정지합니다.");
            ChangeTrack(null, 0f, DefaultFadeDuration);
            return;
        }

        if (settings.Mode == SceneBgm.PlaybackMode.Keep)
        {
            // 이전 씬의 미완료 곡 교체 취소 후 현재 들리는 곡 유지
            CancelTransition();
            audioSource.volume = currentTrackVolume;
            return;
        }

        if (settings.Mode == SceneBgm.PlaybackMode.Stop)
        {
            ChangeTrack(null, 0f, settings.FadeDuration);
            return;
        }

        // 목적지 씬의 기본 곡 또는 NPC 전투용 선택 곡 조회
        AudioClip clip = settings.GetPlaybackClip();

        if (clip == null)
        {
            Debug.LogError($"BGM: '{scene.name}' 씬의 Play 설정에 AudioClip을 연결하세요.", settings);
            ChangeTrack(null, 0f, settings.FadeDuration);
            return;
        }

        ChangeTrack(clip, settings.Volume, settings.FadeDuration);
    }


    // 중복 전환 취소 및 새 곡과 출력 목표 전달
    private void ChangeTrack(AudioClip clip, float volume, float duration)
    {
        // 빠른 연속 씬 이동에서도 최신 요청만 유지
        CancelTransition();
        volume = Mathf.Clamp01(volume);
        duration = Mathf.Max(0f, duration);

        if (duration <= 0f || (clip == null && !audioSource.isPlaying))
        {
            SetTrack(clip, volume);
            audioSource.volume = volume;
            return;
        }

        transitionRoutine = StartCoroutine(Transition(clip, volume, duration));
    }


    // 기존 코루틴의 후속 곡 교체 방지
    private void CancelTransition()
    {
        if (transitionRoutine != null)
        {
            StopCoroutine(transitionRoutine);
            transitionRoutine = null;
        }
    }


    // 같은 곡의 재생 위치 유지 또는 다른 곡의 순차 페이드
    private IEnumerator Transition(AudioClip clip, float volume, float duration)
    {
        if (audioSource.clip != clip)
        {
            // 출력 중인 곡만 페이드아웃 후 목적지 곡으로 교체
            if (audioSource.isPlaying)
            {
                yield return FadeVolume(0f, duration);
            }

            SetTrack(clip, volume);
        }

        if (clip != null)
        {
            // 같은 곡 재요청은 Play 재호출 없이 볼륨만 변경
            currentTrackVolume = volume;
            yield return FadeVolume(volume, duration);
        }

        transitionRoutine = null;
    }


    // 다른 곡으로 교체하거나 정지하며 같은 곡의 위치 보존
    private void SetTrack(AudioClip clip, float volume)
    {
        // 같은 곡의 즉시 볼륨 변경도 Keep 정책에 반영
        currentTrackVolume = volume;

        if (audioSource.clip == clip && audioSource.isPlaying)
        {
            return;
        }

        // 참조 교체 전 이전 출력 정리
        audioSource.Stop();
        audioSource.clip = clip;

        if (clip != null)
        {
            audioSource.Play();
        }
    }


    // 일시정지와 무관한 실제 시간 기준 음량 보간
    private IEnumerator FadeVolume(float volume, float duration)
    {
        float startVolume = audioSource.volume;

        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            audioSource.volume = Mathf.Lerp(startVolume, volume, elapsed / duration);
            yield return null;
        }

        audioSource.volume = volume;
    }
}
