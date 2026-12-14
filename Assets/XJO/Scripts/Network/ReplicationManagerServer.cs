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

    readonly LinkingContext m_linking;
    readonly Dictionary<int, ReplicationAction> m_pending = new Dictionary<int, ReplicationAction>();
    readonly List<List<(int id, ReplicationAction action)>> m_written = new List<List<(int, ReplicationAction)>>();
    readonly Dictionary<int, List<(int id, ReplicationAction action)>> m_carried = new Dictionary<int, List<(int, ReplicationAction)>>();

    public ReplicationManagerServer(LinkingContext linking)
    {
        m_linking = linking;
    }

    public void MarkCreate(int id)
    {
        m_pending[id] = ReplicationAction.Create;
    }

    public void MarkDestroy(int id)
    {
        m_pending[id] = ReplicationAction.Destroy;
    }

    public void MarkUpdate(int id)
    {
        if (!m_pending.ContainsKey(id))             // a Create or Destroy wins
            m_pending[id] = ReplicationAction.Update;
    }

    public List<byte[]> WritePackets(int tick)
    {
        m_written.Clear();
        List<byte[]> packets = new List<byte[]>();
        List<byte[]> entries = new List<byte[]>();
        List<(int, ReplicationAction)> carried = new List<(int, ReplicationAction)>();
        int size = HeaderSize;
        foreach (KeyValuePair<int, ReplicationAction> pending in m_pending)
        {
            ReplicationAction action = pending.Value;
            if (m_linking.Find(pending.Key) == null) action = ReplicationAction.Destroy;

            byte[] entry = WriteEntry(pending.Key, action);
            if (entries.Count > 0 && size + entry.Length > MaxPacketSize)
            {
                packets.Add(WritePacket(tick, entries));
                m_written.Add(carried);
                entries.Clear();
                carried = new List<(int, ReplicationAction)>();
                size = HeaderSize;
            }
            entries.Add(entry);
            carried.Add((pending.Key, action));
            size += entry.Length;
        }
        packets.Add(WritePacket(tick, entries));
        m_written.Add(carried);

        m_pending.Clear();
        return packets;
    }

    public void OnSent(int index, int packet)
    {
        m_carried[packet] = m_written[index];
    }

    public void HandleDeliverySuccess(int packet)
    {
        m_carried.Remove(packet);
    }

    public void HandleDeliveryFailure(int packet)
    {
        if (!m_carried.Remove(packet, out var carried)) return;
        foreach ((int id, ReplicationAction action) in carried)
        {
            if (action == ReplicationAction.Destroy) MarkDestroy(id);
            else if (m_linking.Find(id) == null) continue;              // destroyed since, its Destroy is on its way
            else if (action == ReplicationAction.Create) MarkCreate(id);
            else MarkUpdate(id);
        }
    }

    byte[] WritePacket(int tick, List<byte[]> entries)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write((byte)MsgType.Replication);
        writer.Write(tick);
        writer.Write(entries.Count);
        foreach (byte[] entry in entries) writer.Write(entry);
        return stream.ToArray();
    }

    byte[] WriteEntry(int id, ReplicationAction action)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write(id);
        writer.Write((byte)action);
        if (action != ReplicationAction.Destroy)
        {
            NetObject obj = m_linking.Find(id).GetComponent<NetObject>();
            writer.Write((byte)obj.type);
            obj.Write(writer);
        }
        return stream.ToArray();
    }
}
