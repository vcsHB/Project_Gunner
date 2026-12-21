/// <summary>
/// 탄약 대분류(구경). 무기와 탄약이 서로 맞는지 판정하는 유일한 키다.
///
/// 같은 구경 안에서의 성능 차이(철갑탄/소이탄/고폭탄)는 여기가 아니라
/// <see cref="AmmoDataSO"/>가 스탯 변화량으로 표현한다.
/// 구경은 "끼워지는가", 탄종은 "얼마나 잘 나가는가"다. 섞지 말 것.
///
/// 새 구경은 <b>뒤에만</b> 추가한다. 이미 저장된 무기·탄약 에셋이 밀린다.
/// </summary>
public enum AmmoCaliberType
{
    None = 0,

    Small,          // 소구경 — 실탄 무기 전부(Scatter·Hunter·Burster). 탄종(일반·고관통·소이)은 AmmoDataSO

    // 폐기(2026-12-18, 소구경으로 합침). 에셋이 숫자로 저장하므로 자리만 남긴다 — 재사용 금지.
    Middle,
    Heavy,
    Buckshot,

    Grenade,        // 유탄 — 적 터렛만(플레이어 무기는 단계 5 이후)
    Rocket,         // 미사일 — 적 터렛만
    EnergyCell,     // 에너지셀 — IronSpear. 특수 부품으로 만든다
}
