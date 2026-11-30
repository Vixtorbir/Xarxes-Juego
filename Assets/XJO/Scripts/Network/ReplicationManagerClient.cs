using System.IO;
using UnityEngine;

public class ReplicationManagerClient
{
    readonly LinkingContext m_linking;
    readonly NetworkGame m_game;
    int m_lastSequence = -1;

    public ReplicationManagerClient(LinkingContext linking, NetworkGame game)
    {
        m_linking = linking;
        m_game = game;
    }

    public void ReadPacket(BinaryReader reader)
    {
        int sequence = reader.ReadInt32();
        if (sequence <= m_lastSequence) return;
        m_lastSequence = sequence;

        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            ReplicationAction action = (ReplicationAction)reader.ReadByte();
            GameObject go = m_linking.Find(id);

            if (action == ReplicationAction.Destroy)
            {
                if (go != null)
                {
                    m_game.OnNetObjectDestroyed(go.GetComponent<NetObject>());
                    m_linking.Unregister(id);
                    Object.Destroy(go);
                }
                continue;                               // unknown ID, already gone
            }

            NetObjectType type = (NetObjectType)reader.ReadByte();
            NetObject obj;
            bool created = false;
            if (go == null)
            {
                obj = m_game.CreateNetObject(type);
                if (obj == null) throw new InvalidDataException("unknown object type " + type);
                obj.id = id;
                m_linking.Register(obj.gameObject, id);
                created = true;
            }
            else
            {
                obj = go.GetComponent<NetObject>();
                if (obj.type != type) throw new InvalidDataException("object " + id + " is not a " + type);
            }

            obj.Read(reader);
            if (created) m_game.OnNetObjectCreated(obj);
        }
    }
}
