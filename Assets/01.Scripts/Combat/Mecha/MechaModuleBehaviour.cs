using UnityEngine;

/// <summary>
/// 파츠(코어·추진체) 모듈 중 동작이 필요한 것의 런타임 표현. 프리팹으로 만들어 <see cref="ModuleDataSO.MechaBehaviourPrefab"/>에 둔다.
/// <see cref="MechaPartController"/>가 장착된 파츠에 끼운 모듈마다 기체 밑에 하나 만들고, 떼거나 파츠를 바꾸면 OnDetached → 파괴.
/// 기체 스탯은 여기서 건드리지 않는다(<see cref="ModuleDataSO.AgentDeltas"/>가 한 길로). 상태는 이 오브젝트에만 — 싱글턴에 두지 않는다.
/// </summary>
public abstract class MechaModuleBehaviour : MonoBehaviour
{
    public ModuleDataSO Data { get; private set; }
    public Agent Owner { get; private set; }

    /// <summary>오버라이드할 때 base를 먼저 호출할 것.</summary>
    public virtual void OnAttached(Agent owner, ModuleDataSO data)
    {
        Owner = owner;
        Data = data;
    }

    /// <summary>이 직후 오브젝트가 파괴된다. 구독 해제·걸어 둔 modifier 걷기를 여기서.</summary>
    public virtual void OnDetached()
    {
    }
}
