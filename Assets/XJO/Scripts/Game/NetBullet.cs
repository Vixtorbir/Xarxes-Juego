using System.IO;
using UnityEngine;

public class NetBullet : NetObject
{
    const float CorrectionDistance = 1f;

    public int ownerId;
    public Vector3 direction;
    public float speed;
    public float timeLeft;
    public float rewind;                            // host only, how many ticks in the past its shooter saw the others

    bool m_placed;

    public override void Write(BinaryWriter writer)
    {
        base.Write(writer);
        writer.Write(direction.x);
        writer.Write(direction.z);
        writer.Write(ownerId);
    }

    public override void Read(BinaryReader reader)
    {
        Vector3 position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        direction = new Vector3(reader.ReadSingle(), 0f, reader.ReadSingle());
        ownerId = reader.ReadInt32();

        if (!m_placed || Vector3.Distance(transform.position, position) > CorrectionDistance)
            transform.position = position;
        m_placed = true;
    }

    void Update()
    {
        transform.position += direction * speed * Time.deltaTime;
    }
}
