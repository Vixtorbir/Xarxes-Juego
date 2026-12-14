using System;
using System.Collections.Generic;
using System.IO;

public class ReliableChannel
{
    const int MaxMessagesPerPacket = 32;

    readonly MsgType m_type;
    readonly List<(int id, byte[] data)> m_unacked = new List<(int, byte[])>();     // oldest first
    readonly Dictionary<int, int> m_lastIdIn = new Dictionary<int, int>();          // packet -> newest message in it
    int m_nextId, m_lastWritten;
    int m_nextExpected;

    public ReliableChannel(MsgType type)
    {
        m_type = type;
    }

    public int Unacked { get { return m_unacked.Count; } }

    public void Send(byte[] data)
    {
        m_unacked.Add((m_nextId++, data));
    }

    public byte[] WritePacket()
    {
        if (m_unacked.Count == 0) return null;

        int count = Math.Min(m_unacked.Count, MaxMessagesPerPacket);
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write((byte)m_type);
        writer.Write(count);
        for (int i = 0; i < count; i++)
        {
            writer.Write(m_unacked[i].id);
            writer.Write((ushort)m_unacked[i].data.Length);
            writer.Write(m_unacked[i].data);
        }
        m_lastWritten = m_unacked[count - 1].id;
        return stream.ToArray();
    }

    public void OnSent(int packet)
    {
        m_lastIdIn[packet] = m_lastWritten;
    }

    public void HandleDeliverySuccess(int packet)
    {
        if (m_lastIdIn.Remove(packet, out int last))
            m_unacked.RemoveAll(m => m.id <= last);
    }

    public void HandleDeliveryFailure(int packet)
    {
        m_lastIdIn.Remove(packet);                  // its messages are still in m_unacked
    }

    public void ReadPacket(BinaryReader reader, Action<byte[]> handle)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            byte[] data = reader.ReadBytes(reader.ReadUInt16());
            if (id < m_nextExpected) continue;      // a copy, already handled
            m_nextExpected = id + 1;
            handle(data);
        }
    }
}
