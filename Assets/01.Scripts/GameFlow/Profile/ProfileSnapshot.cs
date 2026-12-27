using System;
using System.Collections.Generic;

/// <summary>
/// 개인 프로필 한 벌 — 개인 창고·격납고·지원 선택·안내 진행 + 거기 든 아이템 개체.
/// 저장 파일(<see cref="BaseSnapshot"/>)에서는 같은 이름의 필드로 평평하게 들어가 있다(형식 유지) — <see cref="BaseSnapshot.TakeProfile"/>·<see cref="BaseSnapshot.PutProfile"/>가 오간다.
/// 협동에서 게스트 → 호스트(참가 때), 호스트 → 게스트(바뀐 것)로 오가는 단위이기도 하다(<see cref="ProfileService"/>).
/// 기지 것(공용 창고·건물·연구)은 들지 않는다.
/// </summary>
[Serializable]
public sealed class ProfileSnapshot
{
    public List<SlotSnapshot> personal = new();
    public List<MechaSnapshot> hangar = new();
    public List<int> supportPicks = new();
    public TutorialSnapshot tutorial = new();

    /// <summary>위 칸들이 가리키는 개체만. 번호는 담은 쪽 레지스트리의 것 — 푸는 쪽이 새 번호로 다시 만든다.</summary>
    public List<InstanceSnapshot> instances = new();

    /// <summary>
    /// <paramref name="profile"/>(+ <paramref name="parked"/> = 씬에 세워 둔 기체, 아직 격납고에 안 적힌 것)을 담는다.
    /// 개체는 지금 레지스트리에서. 둘 다 null이면 빈 것.
    /// </summary>
    public static ProfileSnapshot Capture(PlayerProfile profile, List<MechaRecord> parked)
    {
        ProfileSnapshot s = new();
        if (profile != null)
        {
            for (int i = 0; i < profile.Storage.Capacity; i++)
                if (!profile.Storage[i].IsEmpty) s.personal.Add(new SlotSnapshot { index = i, stack = profile.Storage[i] });
            for (int i = 0; i < profile.Hangar.Count; i++) s.hangar.Add(profile.Hangar[i].ToSnapshot());
            s.supportPicks.AddRange(profile.SupportPicks);
            s.tutorial = profile.Tutorial.ToSnapshot();
        }

        if (parked != null)
            for (int i = 0; i < parked.Count; i++) s.hangar.Add(parked[i].ToSnapshot());

        HashSet<uint> ids = new();
        s.CollectIds(ids);
        foreach (uint id in ids)
            if (ItemInstanceRegistry.TryGet(id, out ItemInstance inst))
                s.instances.Add(InstanceSnapshot.Of(id, inst));

        return s;
    }

    /// <summary>칸들이 가리키는 개체 번호.</summary>
    public void CollectIds(ICollection<uint> into)
    {
        void Add(ItemStack stack) { if (stack.instanceId != 0) into.Add(stack.instanceId); }

        foreach (SlotSnapshot slot in personal) Add(slot.stack);
        foreach (MechaSnapshot m in hangar)
        {
            foreach (ItemStack st in m.equipped) Add(st);
            foreach (ItemStack st in m.cargo) Add(st);
            foreach (ItemStack st in m.safe) Add(st);
        }
    }

    /// <summary>칸들의 개체 번호를 바꿔 끼운다(<see cref="instances"/>의 번호까지).</summary>
    public void RemapIds(Func<uint, uint> map)
    {
        ItemStack Re(ItemStack stack)
        {
            if (stack.instanceId != 0) stack.instanceId = map(stack.instanceId);
            return stack;
        }

        foreach (SlotSnapshot slot in personal) slot.stack = Re(slot.stack);
        foreach (MechaSnapshot m in hangar)
        {
            for (int i = 0; i < m.equipped.Count; i++) m.equipped[i] = Re(m.equipped[i]);
            for (int i = 0; i < m.cargo.Count; i++) m.cargo[i] = Re(m.cargo[i]);
            for (int i = 0; i < m.safe.Count; i++) m.safe[i] = Re(m.safe[i]);
        }
        foreach (InstanceSnapshot inst in instances) inst.id = map(inst.id);
    }

    /// <summary>기체 하나가 <paramref name="ids"/>의 개체를 하나라도 달고 있나(수리 중 = 코어 번호).</summary>
    public static bool Holds(MechaSnapshot mecha, ICollection<uint> ids)
    {
        if (mecha == null || ids == null || ids.Count == 0) return false;
        foreach (ItemStack st in mecha.equipped)
            if (st.instanceId != 0 && ids.Contains(st.instanceId)) return true;
        return false;
    }

    /// <summary>
    /// <paramref name="ids"/>의 개체를 단 기체를 뺀다(자기 기지 수리 시설에 든 기체 — 집에 남는다). 빼고 남은 칸이 안 가리키는 개체도 뺀다.
    /// </summary>
    public void RemoveMechasHolding(ICollection<uint> ids)
    {
        if (ids == null || ids.Count == 0) return;
        if (hangar.RemoveAll(m => Holds(m, ids)) == 0) return;

        HashSet<uint> used = new();
        CollectIds(used);
        instances.RemoveAll(inst => !used.Contains(inst.id));
    }

    /// <summary>깊은 복사(JSON 왕복). 담은 것을 고쳐도 원본이 안 바뀌게.</summary>
    public ProfileSnapshot Clone() => UnityEngine.JsonUtility.FromJson<ProfileSnapshot>(UnityEngine.JsonUtility.ToJson(this));

    /// <summary>
    /// <paramref name="profile"/>을 이 내용으로 갈아 끼운다. 개체는 새 번호로 다시 만든다.
    /// <paramref name="remap"/>을 주면(정식 저장 풀기 — 기지와 같이 이미 만든 개체) 다시 만들지 않고 그걸로 번호를 바꾼다.
    /// </summary>
    public void ApplyTo(PlayerProfile profile, Func<ItemStack, ItemStack> remap = null)
    {
        if (profile == null) return;

        if (remap == null)
        {
            Dictionary<uint, uint> map = new();
            foreach (InstanceSnapshot inst in instances)
            {
                if (ItemDatabaseSO.Instance == null || !ItemDatabaseSO.Instance.TryGet(inst.itemId, out ItemDataSO data)) continue;
                ItemInstance created = ItemInstanceRegistry.Create(data);
                if (created == null) continue;
                inst.ApplyTo(created);
                map[inst.id] = created.InstanceId;
            }

            // 못 만든 개체(지워진 데이터)의 번호는 0으로 — 남의 레지스트리 번호를 그대로 두면 여기 개체를 가리킨다
            remap = stack => DropData(MapOrZero(stack, map));
        }

        profile.Storage.Clear();
        foreach (SlotSnapshot slot in personal) profile.Storage.SetAt(slot.index, remap(slot.stack));

        profile.Hangar.Clear();
        foreach (MechaSnapshot m in hangar) profile.Hangar.Add(MechaRecord.FromSnapshot(m, remap));
        profile.Sortie = null;

        profile.SupportPicks.Clear();
        if (supportPicks != null)
            for (int i = 0; i < supportPicks.Count && profile.SupportPicks.Count < SupportService.Slots; i++)
                if (supportPicks[i] != (int)SupportType.None) profile.SupportPicks.Add(supportPicks[i]);
        profile.SupportLoaded.Clear();
        profile.Tutorial.Restore(tutorial);
    }

    /// <summary>
    /// 비교용 글 — 개체 번호를 나오는 차례(1..n)로 바꾼다. 레지스트리가 달라도(호스트 사본·게스트 원본) 내용이 같으면 같은 글.
    /// 세워 둔 기체 자리는 뺀다(걸어 다닐 때마다 바뀌었다고 치지 않게).
    /// </summary>
    public string ToCanonicalJson()
    {
        ProfileSnapshot c = Clone();
        foreach (MechaSnapshot m in c.hangar) m.position = UnityEngine.Vector2.zero;
        Dictionary<uint, uint> map = new();
        c.RemapIds(id =>
        {
            if (!map.TryGetValue(id, out uint n)) { n = (uint)map.Count + 1; map[id] = n; }
            return n;
        });
        c.instances.Sort((x, y) => x.id.CompareTo(y.id));
        return UnityEngine.JsonUtility.ToJson(c);
    }

    /// <summary>
    /// 개인 창고·지원 선택만 <paramref name="profile"/>에 입힌다(게스트가 호스트 사본을 받을 때). 격납고는 씬에 선 기체와 엮여 있어 그대로, 안내는 자기 것.
    /// 창고 개체는 새로 만들고 전에 든 것은 놓는다.
    /// </summary>
    public void ApplyPersonalTo(PlayerProfile profile)
    {
        if (profile == null) return;

        List<uint> old = new();
        for (int i = 0; i < profile.Storage.Capacity; i++)
            if (profile.Storage[i].instanceId != 0) old.Add(profile.Storage[i].instanceId);

        HashSet<uint> used = new();
        foreach (SlotSnapshot slot in personal)
            if (slot.stack.instanceId != 0) used.Add(slot.stack.instanceId);

        Dictionary<uint, uint> map = new();
        foreach (InstanceSnapshot inst in instances)
        {
            if (!used.Contains(inst.id)) continue;
            if (ItemDatabaseSO.Instance == null || !ItemDatabaseSO.Instance.TryGet(inst.itemId, out ItemDataSO data)) continue;
            ItemInstance created = ItemInstanceRegistry.Create(data);
            if (created == null) continue;
            inst.ApplyTo(created);
            map[inst.id] = created.InstanceId;
        }

        profile.Storage.Clear();
        foreach (SlotSnapshot slot in personal) profile.Storage.SetAt(slot.index, DropData(MapOrZero(slot.stack, map)));
        for (int i = 0; i < old.Count; i++) ItemInstanceRegistry.Release(old[i]); // 칸을 비운 뒤에 — UI가 놓인 개체를 찾지 않게

        profile.SupportPicks.Clear();
        if (supportPicks != null)
            for (int i = 0; i < supportPicks.Count && profile.SupportPicks.Count < SupportService.Slots; i++)
                if (supportPicks[i] != (int)SupportType.None) profile.SupportPicks.Add(supportPicks[i]);
    }

    /// <summary>
    /// 개체 번호 바꿔 끼우기. 지워진 아이템(데이터 없음)은 빈 칸으로 — 빈 데이터로 칸을 차지하면 UI가 null을 만난다.
    /// </summary>
    public static ItemStack DropMissing(ItemStack stack, Dictionary<uint, uint> map)
    {
        stack = DropData(stack);
        if (stack.instanceId != 0 && map.TryGetValue(stack.instanceId, out uint id)) stack.instanceId = id;
        return stack;
    }

    /// <summary>지워진 아이템(데이터 없음) = 빈 칸. 데이터베이스가 없으면(테스트) 그대로.</summary>
    public static ItemStack DropData(ItemStack stack)
    {
        if (!stack.IsEmpty && ItemDatabaseSO.Instance != null && !ItemDatabaseSO.Instance.TryGet(stack.itemId, out _)) return ItemStack.Empty;
        return stack;
    }

    /// <summary>
    /// 다른 레지스트리에서 온 칸 — 새로 만든 개체 번호로 바꾸고, 못 만든 것(<paramref name="map"/>에 없음)은 0으로.
    /// 남의 번호를 그대로 두면 여기 레지스트리의 엉뚱한 개체를 가리킨다.
    /// </summary>
    public static ItemStack MapOrZero(ItemStack stack, Dictionary<uint, uint> map)
    {
        if (stack.instanceId == 0) return stack;
        stack.instanceId = map != null && map.TryGetValue(stack.instanceId, out uint id) ? id : 0;
        return stack;
    }
}
