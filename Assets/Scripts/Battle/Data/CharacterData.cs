using UnityEngine;


/// <summary>캐릭터의 기본 능력치와 전투 표시용 원본 데이터를 저장한다.</summary>
public class CharacterData : ScriptableObject
{
    [SerializeField] private int characterid;                // 캐릭터 ID
    [SerializeField] private string charactername;  // 캐릭터 이름
    [SerializeField] private int maxhp;             // 체력
    [SerializeField] private int attack;            // 공격
    [SerializeField] private int defense;           // 방어
    [SerializeField] private int specialattack;     // 특수공격
    [SerializeField] private int specialdefense;    // 특수방어
    [SerializeField] private int speed;            // 스피드
    [SerializeField, Range(1, 100)] private int level = 1;
    [SerializeField] private int weaponid;
    [SerializeField] private int aetherid;
    [SerializeField, Min(0)] private int rewardexp;
    [SerializeField] private WeaponData weapon;
    [SerializeField] private AetherData aether;

    // 캐릭터별 전투 이미지와 표시 배율 및 위치와 스킬 기준점
    [SerializeField] private Sprite battleSprite; // 전투 씬에서 상대 캐릭터를 표시할 이미지
    [Tooltip("전투 이미지 배율: X는 가로, Y는 세로 (1 = 기존 크기, 0 = 숨김)")]
    [SerializeField] private Vector2 battleSpriteScale = Vector2.one;
    [Tooltip("기본 전투 위치 기준 UI 오프셋: X 양수는 오른쪽, Y 양수는 위쪽 (0, 0 = 기존 위치)")]
    [SerializeField] private Vector2 battleSpriteOffset = Vector2.zero;
    [SerializeField] private Vector2 battleLaunch = new(0.5f, 0.5f); // 실제 표시 이미지의 왼쪽 아래가 (0, 0)인 발사 지점, 바깥 좌표도 허용
    [SerializeField] private Vector2 battleHit = new(0.5f, 0.5f);    // 실제 표시 이미지 안에서 스킬이 닿을 몸 부위

    // NPC 배틀씬 입장 연출
    [Tooltip("Battle 씬의 Enemy Position UI Image에 재생할 입장 클립")]
    [SerializeField] private AnimationClip battleIntroClip;

    // 전투 전 대치 화면에 표시할 선택 초상화와 머리 영역
    [SerializeField] private Sprite battlePortrait;
    [Tooltip("스프라이트 상단에서 표시할 원본 픽셀 높이입니다. 0은 스프라이트 전체를 사용합니다.")]
    [SerializeField, Min(0)] private int battlePortraitHeadHeight;


    public int CharacterId => characterid;
    public string Charactername => charactername;
    public int MaxHp => maxhp;
    public int Attack => attack;
    public int Defense => defense;
    public int SpecialAttack => specialattack;
    public int SpecialDefense => specialdefense;
    public int Speed => speed;
    public int Level => level;
    public int WeaponId => weaponid;
    public int AetherId => aetherid;
    public int RewardExp => rewardexp;
    public WeaponData Weapon => weapon;
    public AetherData Aether => aether;
    public Sprite BattleSprite => battleSprite;
    public Vector2 BattleSpriteScale => new(Mathf.Max(0f, battleSpriteScale.x), Mathf.Max(0f, battleSpriteScale.y));
    public Vector2 BattleSpriteOffset => battleSpriteOffset;
    public Vector2 BattleLaunch => battleLaunch;
    public Vector2 BattleHit => battleHit;
    public AnimationClip BattleIntroClip => battleIntroClip;
    public Sprite BattlePortrait => battlePortrait;
    public int BattlePortraitHeadHeight => battlePortraitHeadHeight;
    public bool IsValid => aether != null && aether.itemId == aetherid &&
        (weaponid == 0 ? weapon == null : weapon != null && weapon.ItemId == weaponid);
}
