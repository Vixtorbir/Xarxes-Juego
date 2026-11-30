using System.IO;
using UnityEngine;

public class NetPickup : NetObject
{
    const float SpinSpeed = 90f;
    const float BobHeight = 0.15f;

    public Vector3 position;

    public override void Write(BinaryWriter writer)
    {
        writer.Write(position.x);
        writer.Write(position.y);
        writer.Write(position.z);
    }

    public override void Read(BinaryReader reader)
    {
        position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }

    void Update()
    {
        transform.Rotate(0f, SpinSpeed * Time.deltaTime, 0f, Space.World);
        transform.position = position + Vector3.up * Mathf.Sin(Time.time * 3f) * BobHeight;
    }
}
