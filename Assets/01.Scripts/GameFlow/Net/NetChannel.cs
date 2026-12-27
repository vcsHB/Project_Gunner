using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 이름 붙은 메시지 하나로 JSON 글을 조각내 보내고 받기 — 프로필(<see cref="NetProfileTransport"/>)·기지(<see cref="NetBaseTransport"/>)가 같이 쓴다.
/// 한 조각 = 머리(종류 byte · 순번 ushort · 전체 ushort · 길이 int) + UTF-8 본문(<see cref="ProfileWire.ChunkBytes"/> 이하). 보내는 쪽별로 모은다(<see cref="ProfileWire.Assembler"/>).
/// 받는 쪽은 길이를 먼저 본다 — 깨진 패킷은 버리고 그 보낸 이의 조립도 버린다.
/// </summary>
public sealed class NetChannel
{
    public delegate void Handler(ulong sender, byte kind, string json);

    private const int HeaderBytes = 1 + 2 + 2 + 4;

    private readonly string _name;
    private readonly int _maxChunks;
    private readonly Handler _handler;
    private readonly Dictionary<ulong, ProfileWire.Assembler> _incoming = new();
    private NetworkManager _manager;

    public NetChannel(string name, int maxChunks, Handler handler)
    {
        _name = name;
        _maxChunks = maxChunks;
        _handler = handler;
    }

    public bool IsRegistered => _manager != null;

    /// <summary>NM이 시작한 뒤(CustomMessagingManager가 생긴 뒤) 한 번.</summary>
    public void Register(NetworkManager nm)
    {
        if (nm == null || nm.CustomMessagingManager == null || _manager == nm) return;
        Unregister();
        nm.CustomMessagingManager.RegisterNamedMessageHandler(_name, HandleMessage);
        _manager = nm;
    }

    /// <summary>떼기. 두 번 불러도 된다.</summary>
    public void Unregister()
    {
        if (_manager != null && _manager.CustomMessagingManager != null) _manager.CustomMessagingManager.UnregisterNamedMessageHandler(_name);
        _manager = null;
        _incoming.Clear();
    }

    /// <summary>보낸 이가 나갔다 — 모으던 조각을 버린다.</summary>
    public void Forget(ulong sender) => _incoming.Remove(sender);

    /// <returns>보냈으면 true(너무 크면 안 보내고 경고).</returns>
    public bool Send(NetworkManager nm, ulong to, byte kind, string json)
    {
        if (nm == null || nm.CustomMessagingManager == null) return false;

        List<byte[]> chunks = ProfileWire.Split(json);
        if (chunks.Count > _maxChunks)
        {
            Debug.LogWarning($"[NetChannel] {_name} — 너무 크다({chunks.Count}조각) — 안 보냄");
            return false;
        }

        for (int i = 0; i < chunks.Count; i++)
        {
            byte[] part = chunks[i];
            using FastBufferWriter writer = new(part.Length + 16, Allocator.Temp);
            writer.WriteValueSafe(kind);
            writer.WriteValueSafe((ushort)i);
            writer.WriteValueSafe((ushort)chunks.Count);
            writer.WriteValueSafe(part.Length);
            writer.WriteBytesSafe(part, part.Length);
            nm.CustomMessagingManager.SendNamedMessage(_name, to, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }
        return true;
    }

    private void Drop(ulong sender, string why)
    {
        _incoming.Remove(sender);
        Debug.LogWarning($"[NetChannel] {_name} — {sender}의 깨진 패킷 버림: {why}");
    }

    private void HandleMessage(ulong sender, FastBufferReader reader)
    {
        if (_manager == null) return;

        if (!reader.TryBeginRead(HeaderBytes)) { Drop(sender, "머리가 짧다"); return; }
        reader.ReadValue(out byte kind);
        reader.ReadValue(out ushort index);
        reader.ReadValue(out ushort total);
        reader.ReadValue(out int length);
        if (length < 0 || length > ProfileWire.ChunkBytes) { Drop(sender, $"길이 {length}"); return; }
        if (!reader.TryBeginRead(length)) { Drop(sender, "본문이 짧다"); return; }
        byte[] data = new byte[length];
        reader.ReadBytes(ref data, length);

        if (!_incoming.TryGetValue(sender, out ProfileWire.Assembler assembler))
            _incoming[sender] = assembler = new ProfileWire.Assembler(_maxChunks);
        if (!assembler.Add(index, total, data, out string json)) return;

        _handler?.Invoke(sender, kind, json);
    }
}
