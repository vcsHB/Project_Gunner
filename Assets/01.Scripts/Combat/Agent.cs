using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class Agent : MonoBehaviour
{
    [field: SerializeField] public Health AgentHealth { get; set; }
    [field: SerializeField] public AgentStatus AgentStatus { get; set; }

    public bool IsDead { get; protected set; }

    /// <summary>이 유닛이 준 피해로 무언가가 죽었다(피해 = 마지막 한 방). 처치 시 동작(모듈)이 듣는다.</summary>
    public event Action<Health> OnKillEvent;

    /// <summary><see cref="Health.ApplyDamage"/>가 부른다 — 이 유닛이 <c>origin</c>인 피해가 목숨을 끊었을 때.</summary>
    public void NotifyKill(Health victim) => OnKillEvent?.Invoke(victim);
    private Dictionary<Type, IAgentComponent> _components = new Dictionary<Type, IAgentComponent>();


    protected virtual void Awake()
    {

        AddComponentToDictionary();
        ComponentInitialize();
        AfterInit();
        AgentHealth = GetCompo<Health>();
        AgentStatus = GetCompo<AgentStatus>();

        if (AgentHealth != null)
        {
            AgentHealth.OnDeadEvent += HandleDead;
            AgentHealth.OnWreckedEvent += HandleWrecked;
            AgentHealth.OnRevivedEvent += HandleRevived;
        }
    }

    protected virtual void Start()
    {

    }

    protected virtual void OnDestroy()
    {
        if (AgentHealth != null)
        {
            AgentHealth.OnDeadEvent -= HandleDead;
            AgentHealth.OnWreckedEvent -= HandleWrecked;
            AgentHealth.OnRevivedEvent -= HandleRevived;
        }

        _components.Values.ToList().ForEach(compo => compo.Dispose());
    }

    protected virtual void HandleDead()
    {
        IsDead = true;
    }

    /// <summary>몸이 부서졌다(땅에서 죽었거나, 추락이 끝났다). 시체를 치우는 일은 여기서 한다.</summary>
    protected virtual void HandleWrecked()
    {
    }

    /// <summary>새 판·리스폰으로 되살아났다. <see cref="Health.ResetHealth"/>가 알린다.</summary>
    protected virtual void HandleRevived()
    {
        IsDead = false;
    }

    private void AddComponentToDictionary()
    {
        // 같은 타입이 여러 개 붙어있으면 첫 번째 것만 등록한다.
        GetComponentsInChildren<IAgentComponent>(true)
            .ToList().ForEach(compo => _components.TryAdd(compo.GetType(), compo));
    }

    private void ComponentInitialize()
    {
        _components.Values.ToList().ForEach(compo => compo.Initialize(this));
    }

    private void AfterInit()
    {
        _components.Values.ToList().ForEach(compo => compo.AfterInitialize());
    }

    public T GetCompo<T>(bool isDerived = false) where T : class
    {
        if (_components.TryGetValue(typeof(T), out IAgentComponent compo))
        {
            return compo as T;
        }
        else
        {
            // 상속구조의 예외 발생 가능 
            T newComponent = GetComponentInChildren<T>();
            if (newComponent is IAgentComponent)
            {

                _components.TryAdd(typeof(T), newComponent as IAgentComponent);
                return newComponent;
            }
        }

        if (!isDerived) return default;

        Type findType = _components.Keys.FirstOrDefault(x => x.IsSubclassOf(typeof(T)));
        if (findType != null)
            return _components[findType] as T;

        return default(T);
    }


}
