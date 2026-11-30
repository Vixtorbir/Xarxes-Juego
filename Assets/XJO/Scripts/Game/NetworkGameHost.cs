using UnityEngine;

public partial class NetworkGame
{
    ReplicationManagerServer m_replicationServer;

    void CreateWorld()
    {
        m_state = (NetGameState)Spawn(NetObjectType.GameState);
        for (int id = 0; id < m_names.Count; id++) m_state.points.Add(0);
        OnNetObjectCreated(m_state);

        for (int id = 0; id < m_names.Count; id++)
        {
            NetPlayer player = (NetPlayer)Spawn(NetObjectType.Player);
            player.playerId = id;
            player.health = maxHealth;
            player.SetNetworkState(SpawnPosition(id), SpawnRotation(id).eulerAngles.y);
            OnNetObjectCreated(player);
        }
    }

    NetObject Spawn(NetObjectType type)
    {
        NetObject obj = CreateNetObject(type);
        obj.id = m_linking.Register(obj.gameObject);
        m_replicationServer.MarkCreate(obj.id);
        return obj;
    }

    void Despawn(NetObject obj)
    {
        m_replicationServer.MarkDestroy(obj.id);
        OnNetObjectDestroyed(obj);
        m_linking.Unregister(obj.id);
        Destroy(obj.gameObject);
    }

    void Tick()
    {
        foreach (int id in m_linking.Ids) m_replicationServer.MarkUpdate(id);
        foreach (byte[] packet in m_replicationServer.WritePackets()) m_server.SendReplication(packet);
    }

    public void OnClientWelcomed()
    {
        foreach (int id in m_linking.Ids) m_replicationServer.MarkCreate(id);
    }

    public bool TryGetPlayerObject(int playerId, out int objectId)
    {
        objectId = 0;
        if (!m_players.ContainsKey(playerId)) return false;

        objectId = m_players[playerId].id;
        return true;
    }

    public void RemovePlayer(int playerId)
    {
        if (m_server != null && m_players.ContainsKey(playerId)) Despawn(m_players[playerId]);
    }

    public void OnTransformReceived(TransformDTO dto, int statesSinceLast)
    {
        GameObject go = m_linking.Find(dto.objectId);
        if (go == null) return;
        NetPlayer player = go.GetComponent<NetPlayer>();
        if (dto.respawns != player.respawns) return;

        player.SetNetworkState(new Vector3(dto.x, dto.y, dto.z), dto.rotationY);
    }
}
