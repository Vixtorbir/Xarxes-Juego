using System.IO;
using UnityEngine;

public class NetPlayer : NetObject
{
    public int playerId;
    public int health;
    public int respawns;

    public bool isLocal;

    public Vector3 networkPosition;
    public float networkRotation;

    public override void Write(BinaryWriter writer)
    {
        Vector3 position = networkPosition;
        float rotation = networkRotation;
        if (isLocal)
        {
            position = transform.position;
            rotation = transform.eulerAngles.y;
        }

        writer.Write(playerId);
        writer.Write(position.x);
        writer.Write(position.y);
        writer.Write(position.z);
        writer.Write(rotation);
        writer.Write(health);
        writer.Write(respawns);
    }

    public override void Read(BinaryReader reader)
    {
        playerId = reader.ReadInt32();
        networkPosition = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        networkRotation = reader.ReadSingle();
        health = reader.ReadInt32();
        respawns = reader.ReadInt32();
    }

    public void SetNetworkState(Vector3 position, float rotation)
    {
        networkPosition = position;
        networkRotation = rotation;
    }

    public void MoveTowardsNetworkState(float smoothing)
    {
        if (Vector3.Distance(transform.position, networkPosition) > 4f) transform.position = networkPosition;
        else transform.position = Vector3.Lerp(transform.position, networkPosition, smoothing * Time.deltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, networkRotation, 0f), smoothing * Time.deltaTime);
    }

    public void Teleport(Vector3 position, Quaternion rotation)
    {
        transform.position = position;
        transform.rotation = rotation;
        SetNetworkState(position, rotation.eulerAngles.y);
    }

    public void SendToSpawn(Vector3 position, Quaternion rotation)
    {
        respawns++;
        if (!isLocal) Teleport(position, rotation);
    }
}
