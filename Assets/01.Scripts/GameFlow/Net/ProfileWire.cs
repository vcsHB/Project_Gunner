using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// 프로필 JSON을 메시지 크기로 자르고 다시 붙이기 — 넷코드를 모른다(EditMode 시험).
/// 한 조각 = UTF-8 <see cref="ChunkBytes"/>바이트 이하. 전송은 순서 보장(ReliableFragmentedSequenced)이라 받는 쪽은 차례로 붙인다.
/// </summary>
public static class ProfileWire
{
    /// <summary>조각 크기. UnityTransport 기본 MaxPayloadSize(6144) 안쪽, 머리 몫을 남긴다.</summary>
    public const int ChunkBytes = 4096;

    /// <summary>한 프로필 상한(조각 수). 넘으면 보내지도 받지도 않는다 — 1 MiB.</summary>
    public const int MaxChunks = 256;

    public static List<byte[]> Split(string json)
    {
        byte[] all = Encoding.UTF8.GetBytes(json ?? string.Empty);
        List<byte[]> chunks = new();
        for (int offset = 0; offset < all.Length || chunks.Count == 0; offset += ChunkBytes)
        {
            int len = Math.Min(ChunkBytes, all.Length - offset);
            byte[] part = new byte[Math.Max(0, len)];
            if (len > 0) Array.Copy(all, offset, part, 0, len);
            chunks.Add(part);
        }
        return chunks;
    }

    /// <summary>한 보낸 쪽의 조각 모으기. 순서가 어긋나거나 상한을 넘으면 버리고 처음부터.</summary>
    public sealed class Assembler
    {
        private readonly List<byte[]> _parts = new();
        private readonly int _maxChunks;
        private int _total;

        public Assembler(int maxChunks = MaxChunks) => _maxChunks = maxChunks;

        /// <returns>다 모였으면 true와 JSON.</returns>
        public bool Add(int index, int total, byte[] data, out string json)
        {
            json = null;
            if (total <= 0 || total > _maxChunks || index < 0 || index >= total || data == null) { Reset(); return false; }

            if (index == 0) Reset();
            if (index != _parts.Count || (_total != 0 && _total != total)) { Reset(); return false; }

            _total = total;
            _parts.Add(data);
            if (_parts.Count < _total) return false;

            int size = 0;
            for (int i = 0; i < _parts.Count; i++) size += _parts[i].Length;
            byte[] all = new byte[size];
            int at = 0;
            for (int i = 0; i < _parts.Count; i++)
            {
                Array.Copy(_parts[i], 0, all, at, _parts[i].Length);
                at += _parts[i].Length;
            }

            Reset();
            json = Encoding.UTF8.GetString(all);
            return true;
        }

        public void Reset()
        {
            _parts.Clear();
            _total = 0;
        }
    }
}
