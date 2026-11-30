using System.IO;
using UnityEngine;

public enum NetObjectType : byte
{
    Player = 0,
    Bullet = 1,
    GameState = 2,
    Pickup = 3,
}

public class NetObject : MonoBehaviour
{
    public int id;                  // network ID, from the linking context
    public NetObjectType type;

    public virtual void Write(BinaryWriter writer)
    {
        writer.Write(transform.position.x);
        writer.Write(transform.position.y);
        writer.Write(transform.position.z);
    }

    public virtual void Read(BinaryReader reader)
    {
        transform.position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }
}
