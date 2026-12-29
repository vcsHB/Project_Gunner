using System.Collections.Generic;
using UnityEngine;

/// <summary>의뢰 전부. <c>Resources/Contracts/ContractDatabase</c> 하나. 순서 = 같은 종류 안에서 보이는 순서.</summary>
[CreateAssetMenu(menuName = "SO/Contract/Contract Database")]
public class ContractDatabaseSO : ScriptableObject
{
    public const string ResourcePath = "Contracts/ContractDatabase";

    [SerializeField] private List<ContractDataSO> _contracts = new();

    public IReadOnlyList<ContractDataSO> Contracts => _contracts;

    private static ContractDatabaseSO s_instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_instance = null;

    public static ContractDatabaseSO Instance => s_instance != null ? s_instance : s_instance = Resources.Load<ContractDatabaseSO>(ResourcePath);

    public ContractDataSO Get(int id)
    {
        if (id <= 0) return null;
        for (int i = 0; i < _contracts.Count; i++)
            if (_contracts[i] != null && _contracts[i].Id == id) return _contracts[i];
        return null;
    }

    public static ContractDataSO Find(int id) => Instance != null ? Instance.Get(id) : null;

#if UNITY_EDITOR
    private void OnValidate()
    {
        HashSet<int> seen = new();
        foreach (ContractDataSO c in _contracts)
            if (c != null && !seen.Add(c.Id)) Debug.LogWarning($"[ContractDatabase] 의뢰 Id {c.Id}가 겹칩니다 ({c.name}).", this);
    }
#endif
}
