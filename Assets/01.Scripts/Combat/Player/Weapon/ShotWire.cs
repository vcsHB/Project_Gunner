using System;
using UnityEngine;

/// <summary>
/// 발사 한 번(산탄이면 알갱이 전부) — 무기가 쏜 순간의 값. 혼자 하기에서도 이걸 만들어 쏜다(<see cref="PlayerRangedWeapon"/>).
/// 협동에서는 그대로 선에 실린다(<see cref="NetMechaTransport"/>, JsonUtility — 이름 짧게).
///
/// 알갱이 방향은 <see cref="Direction"/> = 시드 + 번호(<see cref="ShotRandom"/>) — 받는 쪽도 같은 퍼짐.
/// 위력은 쏜 쪽이 정한 값(탄·차지·모듈 반영). 호스트는 믿고 판정한다(협동 전제) — 범위만 자른다(<see cref="Sanitize"/>).
/// </summary>
[Serializable]
public sealed class ShotWire
{
    /// <summary>한 발에 알갱이 상한(받는 쪽이 자른다).</summary>
    public const int MaxPellets = 32;

    // 받은 값 상한 — 지금 무기 최대치(사거리 ~20, 속도 ~40, 폭발 ~3, 관통 ~3)의 넉넉한 몇 배. 넘으면 자른다.
    public const float MaxSpeed = 200f;
    public const float MaxRange = 100f;
    public const float MaxDamage = 10000f;
    public const float MaxKnockback = 100f;
    public const int MaxPenetration = 64;
    public const float MaxExplosion = 20f;
    public const float MaxArmorMultiplier = 10f;

    public int i;            // 이 무기의 발 번호
    public long t;           // WorldClock ms(쏜 순간) — 지금은 싣기만(지연 보정은 나중)
    public int pool;         // PoolType
    public float ox, oy;     // 총구
    public float dx, dy;     // 퍼짐 전 방향
    public float px, py;     // 조준점(락온 찾기)
    public bool hp;          // 조준점을 안다
    public int n = 1;        // 알갱이 수
    public float sp;         // 퍼짐(도)
    public int sd;           // 시드
    public float v, rg;      // 속도·사거리
    public float dmg, cr;    // 피해·치명률
    public float kb;         // 넉백
    public int pen;          // 관통
    public float ex;         // 폭발 반경
    public float rc;         // 반동(연출)
    public DamageProfile pf;

    public Vector2 Origin => new(ox, oy);
    public Vector2 Aim => new(dx, dy);
    public Vector2 AimPoint => new(px, py);

    /// <summary><paramref name="index"/>번째 알갱이 방향. 퍼짐 0이면 그대로.</summary>
    public static Vector2 Direction(Vector2 aim, float spreadDegrees, int seed, int index)
    {
        if (spreadDegrees <= 0f) return aim;

        float half = spreadDegrees * 0.5f;
        float angle = ShotRandom.Range(seed, index, -half, half);
        return (Vector2)(Quaternion.Euler(0f, 0f, angle) * aim);
    }

    public Vector2 DirectionAt(int index) => Direction(Aim, sp, sd, index);

    /// <summary>받은 것 다듬기 — 깨진 값(NaN·무한)은 버리고, 범위를 자른다. false = 버릴 것.</summary>
    public bool Sanitize()
    {
        if (!Finite(ox) || !Finite(oy) || !Finite(dx) || !Finite(dy) || !Finite(px) || !Finite(py)) return false;
        if (!Finite(sp) || !Finite(v) || !Finite(rg) || !Finite(dmg) || !Finite(cr) || !Finite(kb) || !Finite(ex) || !Finite(rc)) return false;
        if (!Finite(pf.shieldPenetration) || !Finite(pf.ricochetChance) || !Finite(pf.lightArmorMultiplier)
            || !Finite(pf.heavyArmorMultiplier) || !Finite(pf.shieldMultiplier)) return false;
        if (!Enum.IsDefined(typeof(PoolType), pool) || pool == (int)PoolType.None) return false;
        if (!Enum.IsDefined(typeof(DamageElement), pf.element)) pf.element = default;

        Vector2 aim = Aim;
        if (aim.sqrMagnitude < 1e-6f) return false;
        aim.Normalize();
        dx = aim.x;
        dy = aim.y;

        n = Mathf.Clamp(n, 1, MaxPellets);
        sp = Mathf.Clamp(sp, 0f, 360f);
        v = Mathf.Clamp(v, 0.01f, MaxSpeed);
        rg = Mathf.Clamp(rg, 0.01f, MaxRange);
        dmg = Mathf.Clamp(dmg, 0f, MaxDamage);
        cr = Mathf.Clamp(cr, 0f, 2f); // 1 넘으면 확정 + 극대화(DamageHandler)
        kb = Mathf.Clamp(kb, 0f, MaxKnockback);
        pen = Mathf.Clamp(pen, 0, MaxPenetration);
        ex = Mathf.Clamp(ex, 0f, MaxExplosion);
        rc = Mathf.Clamp(rc, -100f, 100f); // 연출만

        pf.shieldPenetration = Mathf.Clamp01(pf.shieldPenetration);
        pf.ricochetChance = Mathf.Clamp01(pf.ricochetChance);
        pf.lightArmorMultiplier = Mathf.Clamp(pf.lightArmorMultiplier, 0f, MaxArmorMultiplier);
        pf.heavyArmorMultiplier = Mathf.Clamp(pf.heavyArmorMultiplier, 0f, MaxArmorMultiplier);
        pf.shieldMultiplier = Mathf.Clamp(pf.shieldMultiplier, 0f, MaxArmorMultiplier);
        return true;
    }

    private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
}
