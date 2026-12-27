using UnityEngine;

/// <summary>
/// 유닛 발밑 그림자(가로로 긴 타원). 기체·적 공통, 유닛의 <c>VisualGroup/UnitShadow</c>.
/// <b>화면 기준으로 눕는다</b>(E-1) — 카메라가 돌아도 타원 긴 축이 화면 가로에 남는다(빛이 화면 한 방향에서 오는 느낌).
/// 몸이 돌아도 따라 돌지 않는다. 크기는 <see cref="SetShadowSize"/>, 고도·활공 축소는 바깥(<see cref="UnitHoverFeedback"/>·<see cref="GlideFeedback"/>)이 이 Transform의 스케일로.
/// 정렬(그림자는 지상 쪽, 떠 있는 몸 아래)은 건드리지 않는다 — 회전만.
/// </summary>
public class Shadow : MonoBehaviour
{
    [SerializeField] private float _shadowSize = 1f;
    [SerializeField] private Transform _shadowTrm;

    public void SetShadowSize(float newSize)
    {
        _shadowSize = newSize;
        _shadowTrm.localScale = Vector3.one * _shadowSize;
    }

    private float _lastCam = float.NaN;
    private float _lastParent = float.NaN;
    private bool _lastMirrored;

    // 카메라 리그도 LateUpdate에서 돈다 — 한 프레임 늦어도 눈에 안 띈다. 각도가 바뀔 때만 대입.
    private void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        float camZ = cam.transform.eulerAngles.z;
        Transform parent = transform.parent;
        float parentZ = parent != null ? parent.eulerAngles.z : 0f;
        Vector3 ls = parent != null ? parent.lossyScale : Vector3.one;
        bool mirrored = ls.x * ls.y < 0f;

        if (camZ == _lastCam && parentZ == _lastParent && mirrored == _lastMirrored) return;
        _lastCam = camZ;
        _lastParent = parentZ;
        _lastMirrored = mirrored;

        // 부모가 뒤집혀 있으면(스케일 x -1) 로컬 회전이 화면에서 반대로 돈다 — 화면 각 = 부모 - 로컬.
        if (mirrored) transform.localRotation = Quaternion.Euler(0f, 0f, parentZ - camZ);
        else transform.rotation = Quaternion.Euler(0f, 0f, camZ);
    }
}
