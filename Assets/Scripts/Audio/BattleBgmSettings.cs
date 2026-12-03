using UnityEngine;

/// <summary>전투 진입 연출과 Battle 씬에서 공유할 전투곡 설정</summary>
[CreateAssetMenu(menuName = "Audio/Battle BGM Settings")]
public sealed class BattleBgmSettings : ScriptableObject
{
    // 일반 전투곡과 공통 출력 음량
    [SerializeField] private AudioClip defaultClip;
    [Range(0f, 1f)]
    [SerializeField] private float volume = 0.7f;

    // 특정 NPC 전투에서만 사용할 선택 곡
    [SerializeField] private string npcId;
    [SerializeField] private AudioClip npcClip;

    public float Volume => volume;


    // 활성 전투의 NPC ID에 따른 공통 전투곡 조회
    public AudioClip GetPlaybackClip()
    {
        // 대화 종료 후 등록된 전투 세션을 기준으로 라이벌 곡 선택
        if (!string.IsNullOrWhiteSpace(npcId) && BattleSession.IsActive && BattleSession.NpcId == npcId)
        {
            if (npcClip == null)
            {
                Debug.LogError($"BGM: '{npcId}' 전투곡이 없어 기본 전투곡을 사용합니다.", this);
                return defaultClip;
            }

            return npcClip;
        }

        // 일반 전투 및 Battle 씬 직접 실행의 기본 곡 선택
        return defaultClip;
    }
}
