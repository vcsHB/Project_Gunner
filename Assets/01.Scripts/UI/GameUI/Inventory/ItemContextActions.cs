using System;
using System.Collections.Generic;

/// <summary>우클릭 메뉴 한 줄. 할 수 없으면 회색으로 보이고 이유가 붙는다 — 아예 숨기면 "이걸 왜 못 하지"를 모른다.</summary>
public struct ItemContextAction
{
    public string label;
    public bool enabled;
    public string reason;
    public Action run;
}

/// <summary>
/// 칸 하나에 할 수 있는 추가 작업 목록. 우클릭 메뉴(<see cref="PopupItemContext"/>)는 이걸 그리기만 한다.
///
/// | 작업 | 뜨는 조건 |
/// |---|---|
/// | 사용 | 쓸 수 있는 아이템(지금은 수리 키트) |
/// | 분할 | 겹친 것(2개 이상), 적재함 칸 |
/// | 장착 | 무기·파츠, 장착 칸이 아닌 곳, 주인에게 EquipmentController(맞는 칸이 없거나 막히면 회색) |
/// | 수리 | 주둔지, 장착 칸이 아닌 깎인 장비(<see cref="ItemRepair"/> — 시설 없음·재료 모자람이면 회색) |
/// | 버리기 | 언제나(못 빼는 칸이면 회색, 훈련 중 탄도 회색). 키 X = <see cref="TryDiscard"/> |
///
/// | 분해 | 재료가 적혀 있고 분해를 켠 아이템(<see cref="ItemDataSO.CanDisassemble"/>), 적재함 칸 |
///
/// 새 작업은 여기에 한 갈래를 더한다. <b>자세히 보기</b>는 도감 패널이,
/// <b>모듈</b>은 파츠 상세 화면이 생길 때 붙는다.
/// </summary>
public static class ItemContextActions
{
    public static void Collect(CellInventorySlot cell, Agent owner, List<ItemContextAction> actions)
    {
        actions.Clear();
        if (cell == null || cell.IsEmpty || cell.Container == null) return;

        IItemSlotContainer container = cell.Container;
        int slotKey = cell.SlotKey;
        ItemStack stack = cell.Stack;
        ItemDataSO data = stack.Resolve();
        if (data == null) return;

        bool canTake = container.CanTake(slotKey, out string takeReason);

        // 사용 — 수리 키트. 쓰는 규칙(맞으면 끊김 등)은 MechaRepair가 정한다. 여기서는 어느 칸의 키트를 쓸지만 넘긴다.
        if (data is RepairKitDataSO && container is Inventory && canTake)
        {
            MechaRepair repair = owner != null ? owner.GetCompo<MechaRepair>() : null;
            bool busy = repair != null && repair.IsRepairing;

            actions.Add(new ItemContextAction
            {
                label = ItemText.Label("action.use", "사용"),
                enabled = repair != null && !busy,
                reason = busy ? ItemText.Label("action.use.busy", "수리 중") : null,
                run = () => repair.TryStartRepair(slotKey),
            });
        }

        // 분할 — 같은 적재함의 빈 칸으로 떼어 놓는다.
        if (stack.count > 1 && container is Inventory inventory)
        {
            bool hasRoom = inventory.FindEmptySlot() >= 0;

            actions.Add(new ItemContextAction
            {
                label = ItemText.Label("action.split", "분할"),
                enabled = canTake && hasRoom,
                reason = !hasRoom ? ItemText.Label("action.split.noRoom", "빈 칸 없음") : takeReason,
                run = () =>
                {
                    PopupItemSplit split = PopupItemSplit.Instance;
                    if (split != null) split.Open(inventory, slotKey);
                },
            });
        }

        // 분해 — 하나씩. 재료가 적혀 있고 분해를 켠 아이템만(고철 등).
        if (data.CanDisassemble && container is Inventory disassemblyInventory)
        {
            actions.Add(new ItemContextAction
            {
                label = ItemText.Label("action.disassemble", "분해"),
                enabled = canTake,
                reason = canTake ? null : takeReason,
                run = () => ItemDisassembly.TryDisassemble(disassemblyInventory, slotKey, owner),
            });
        }

        // 장착 — 무기·파츠를 맞는 칸에. 빈 맞는 칸이 먼저, 없으면 첫 맞는 칸과 바꾼다. 안전지대 등 규칙은 EquipmentController.CanAccept가.
        if (data is EquipableItemDataSO equipable && !(container is EquipmentController) && equipable.AllowedSlots.Count > 0)
        {
            EquipmentController equipment = owner != null ? owner.GetCompo<EquipmentController>() : null;
            if (equipment != null)
            {
                int target = FindEquipSlot(container, slotKey, stack.count, equipment, equipable, out string equipReason);
                actions.Add(new ItemContextAction
                {
                    label = ItemText.Label("action.equip", "장착"),
                    enabled = target >= 0,
                    reason = target >= 0 ? null : equipReason,
                    run = () => ItemTransfer.Move(container, slotKey, equipment, target, stack.count),
                });
            }
        }

        // 수리 — 주둔지, 끼우지 않은 깎인 장비. 비용·조건은 ItemRepair가(시설 견적 × 2, 즉시).
        if (SceneFlow.IsInGarrison && ItemRepair.IsCandidate(container, stack, out ItemInstance damaged))
        {
            List<ItemStack> cost = new();
            ItemRepair.Quote(damaged, cost);
            CostWallet wallet = StorageRoute.LocalWallet;
            string repairReason = ItemRepair.Check(cost, wallet);

            actions.Add(new ItemContextAction
            {
                label = ItemRepair.Label(cost),
                enabled = repairReason == null,
                reason = repairReason,
                run = () => ItemRepair.TryRepair(container, slotKey, StorageRoute.LocalWallet),
            });
        }

        // 버리기 — 통째로. 일부만 버리려면 분할하거나 Alt 드래그로 패널 밖에. X 키도 같은 길(TryDiscard).
        actions.Add(new ItemContextAction
        {
            label = DiscardLabel(),
            enabled = canTake && owner != null,
            reason = canTake ? null : takeReason,
            run = () => ItemDiscard.Discard(container, slotKey, stack.count, owner),
        });
    }

    /// <summary>"버리기 (X)" — 키 글은 바인딩에서(<see cref="PlayerInput.DropKeyLabel"/>).</summary>
    private static string DiscardLabel()
    {
        string label = ItemText.Label("action.discard", "버리기");
        PlayerPilot pilot = PlayerPilot.Local;
        string key = pilot != null && pilot.Input != null ? pilot.Input.DropKeyLabel : null;
        return string.IsNullOrEmpty(key) ? label : label + " (" + key + ")";
    }

    /// <summary>
    /// 버리기 키(X). 커서 밑 칸, 없으면 고른 칸을 통째로 <paramref name="owner"/> 발밑에(메뉴의 "버리기"와 같은 <see cref="ItemDiscard.Discard"/>).
    /// 보이지 않는 칸·가려진 칸·드래그 중·글 입력 중이면 하지 않는다. 지휘 모드에서 들여다보는 기체면 그 기체 발밑.
    /// </summary>
    public static bool TryDiscard(Agent owner)
    {
        if (owner == null) return false;
        if (ItemDragController.Instance != null && ItemDragController.Instance.IsDragging) return false;
        if (PopupItemContext.IsOpen) return false;
        if (PopupItemSplit.Instance != null && PopupItemSplit.Instance.IsShown) return false;

        UnityEngine.GameObject focused = UnityEngine.EventSystems.EventSystem.current != null
            ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
        if (focused != null && focused.GetComponent<TMPro.TMP_InputField>() != null) return false;

        CellInventorySlot cell = CellInventorySlot.Hovered;
        if (cell == null || !cell.isActiveAndEnabled)
            cell = ItemSelectionController.Instance != null ? ItemSelectionController.Instance.SelectedCell : null;
        if (cell == null || !cell.isActiveAndEnabled || cell.IsEmpty || cell.IsConcealed || cell.Container == null) return false;

        return ItemDiscard.Discard(cell.Container, cell.SlotKey, cell.Stack.count, owner);
    }

    /// <summary>장착할 칸 키. 맞는 빈 칸 → 맞는 칸(바꾸기) 순. 없으면 -1과 첫 거절 이유.</summary>
    private static int FindEquipSlot(IItemSlotContainer from, int fromKey, int count,
        EquipmentController equipment, EquipableItemDataSO item, out string reason)
    {
        reason = null;
        int swap = -1;
        int empty = -1;
        int emptyRank = int.MaxValue;
        EquipSlotType wanted = TutorialWantedSlot();
        foreach (EquipSlotType slot in item.AllowedSlots)
        {
            int key = (int)slot;
            if (!ItemTransfer.CanMove(from, fromKey, equipment, key, count, out string why))
            {
                if (string.IsNullOrEmpty(reason)) reason = why;
                continue;
            }
            if (equipment.Peek(key).IsEmpty)
            {
                // 빈 칸이 여럿이면: 지금 안내 단계가 바라는 칸 → 오른팔(글이 "우무기") → 나머지 순서대로
                int rank = slot == wanted ? 0 : slot == EquipSlotType.ArmRight ? 1 : 2;
                if (rank < emptyRank) { empty = key; emptyRank = rank; }
                continue;
            }
            if (swap < 0) swap = key;
        }
        return empty >= 0 ? empty : swap;
    }

    /// <summary>지금 안내 단계 조건에 든 <see cref="TutorialCondArmWeaponEquipped"/>의 칸. 없으면 None.</summary>
    private static EquipSlotType TutorialWantedSlot()
    {
        TutorialDirector director = TutorialDirector.Current;
        return director != null && director.Step != null ? FindArmCondition(director.Step.Condition, 0) : EquipSlotType.None;
    }

    private static EquipSlotType FindArmCondition(TutorialCondition condition, int depth)
    {
        if (condition == null || depth > 4) return EquipSlotType.None;
        if (condition is TutorialCondArmWeaponEquipped arm) return arm.slot;
        System.Collections.Generic.List<TutorialCondition> children =
            condition is TutorialCondAnyOf anyOf ? anyOf.any : condition is TutorialCondAllOf allOf ? allOf.all : null;
        if (children == null) return EquipSlotType.None;
        for (int i = 0; i < children.Count; i++)
        {
            EquipSlotType found = FindArmCondition(children[i], depth + 1);
            if (found != EquipSlotType.None) return found;
        }
        return EquipSlotType.None;
    }
}
