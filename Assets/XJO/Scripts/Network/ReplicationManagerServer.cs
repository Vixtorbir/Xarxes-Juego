using System.Collections.Generic;
using System.IO;
using UnityEngine;

public enum ReplicationAction : byte
{
    Create = 1,
    Update = 2,
    Destroy = 3,
}

public class ReplicationManagerServer
{
    const int MaxPacketSize = 1200;
    const int HeaderSize = 9;
    const float RepeatTime = 1f;

    readonly LinkingContext m_linking;
    readonly Dictionary<int, ReplicationAction> m_pending = new Dictionary<int, ReplicationAction>();
    readonly Dictionary<int, ReplicationAction> m_repeatAction = new Dictionary<int, ReplicationAction>();
    readonly Dictionary<int, float> m_repeatUntil = new Dictionary<int, float>();
    int m_sequence;

    public ReplicationManagerServer(LinkingContext linking)
    {
        m_linking = linking;
    }

    public void MarkCreate(int id)
    {
        m_pending[id] = ReplicationAction.Create;
        Repeat(id, ReplicationAction.Create);
    }

    public void MarkDestroy(int id)
    {
        m_pending[id] = ReplicationAction.Destroy;
        Repeat(id, ReplicationAction.Destroy);
    }

    public void MarkUpdate(int id)
    {
        if (!m_pending.ContainsKey(id))             // a Create or Destroy wins
            m_pending[id] = ReplicationAction.Update;
    }

    void Repeat(int id, ReplicationAction action)
    {
        m_repeatAction[id] = action;
        m_repeatUntil[id] = Time.time + RepeatTime;
    }

    public List<byte[]> WritePackets()
    {
        List<int> repeated = new List<int>(m_repeatUntil.Keys);
        foreach (int id in repeated)
        {
            if (Time.time > m_repeatUntil[id])
            {
                m_repeatUntil.Remove(id);
                m_repeatAction.Remove(id);
            }
            else m_pending[id] = m_repeatAction[id];
        }

        List<byte[]> packets = new List<byte[]>();
        List<byte[]> entries = new List<byte[]>();
        int size = HeaderSize;
        foreach (KeyValuePair<int, ReplicationAction> pending in m_pending)
        {
            byte[] entry = WriteEntry(pending.Key, pending.Value);
            if (entries.Count > 0 && size + entry.Length > MaxPacketSize)
            {
                packets.Add(WritePacket(entries));
                entries.Clear();
                size = HeaderSize;
            }
            entries.Add(entry);
            size += entry.Length;
        }
        packets.Add(WritePacket(entries));

        m_pending.Clear();
        return packets;
    }

    byte[] WritePacket(List<byte[]> entries)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write((byte)MsgType.Replication);
        writer.Write(m_sequence++);
        writer.Write(entries.Count);
        foreach (byte[] entry in entries) writer.Write(entry);
        return stream.ToArray();
    }

    byte[] WriteEntry(int id, ReplicationAction action)
    {
        NetObject obj = null;
        GameObject go = m_linking.Find(id);
        if (go != null) obj = go.GetComponent<NetObject>();
        if (obj == null) action = ReplicationAction.Destroy;

        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write(id);
        writer.Write((byte)action);
        if (action != ReplicationAction.Destroy)
        {
            writer.Write((byte)obj.type);
            obj.Write(writer);
        }
        return stream.ToArray();
    }
}
