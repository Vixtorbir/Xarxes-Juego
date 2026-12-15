using System.Collections.Generic;
using UnityEngine;

public partial class NetworkGame
{
    const float MaxShotOffset = 3f;                 // further from the shooter than this, the shot is refused
    const int MaxQueuedInputs = 3;                  // more inputs waiting than this, catch up two per tick

    readonly Dictionary<int, float> m_lastShot = new Dictionary<int, float>();
    int m_tick;
    float m_restartTime;
    float m_nextPickup;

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
        foreach (ClientProxy client in m_server.Clients)
            if (client.replication != null) client.replication.MarkCreate(obj.id);
        return obj;
    }

    void Despawn(NetObject obj)
    {
        foreach (ClientProxy client in m_server.Clients)
            if (client.replication != null) client.replication.MarkDestroy(obj.id);
        OnNetObjectDestroyed(obj);
        m_linking.Unregister(obj.id);
        Destroy(obj.gameObject);
    }

    void Tick()
    {
        m_tick++;
        ApplyInputs();
        foreach (NetPlayer player in m_players.Values) player.history.Add(m_tick, player.networkPosition, player.networkRotation);
        foreach (ClientProxy client in m_server.Clients)
        {
            if (client.replication == null) continue;

            foreach (int id in m_linking.Ids) client.replication.MarkUpdate(id);
            List<byte[]> packets = client.replication.WritePackets(m_tick);
            for (int i = 0; i < packets.Count; i++)
                client.replication.OnSent(i, m_server.SendPacket(packets[i], client));
            m_server.SendEvents(client);
        }
    }

    void ApplyInputs()
    {
        if (m_players.ContainsKey(m_localId))
        {
            NetPlayer me = m_players[m_localId];
            PlayerInput input = ReadInput();
            m_predicted.Predict(input);
            ApplyInput(me, input);
            m_predicted.Reconcile(me.networkPosition, me.lastInput, true);     // the host has no latency, nothing to replay
        }
        foreach (ClientProxy client in m_server.Clients)
        {
            // Every input, once and in order, one per tick as the client made them. With jitter or a loss, a tick
            // gets none and the next one two: the spare one waits a tick, so the player keeps a steady speed.
            // If the queue grows (a long freeze), two per tick until it is back.
            int count = client.inputs.Count > MaxQueuedInputs ? 2 : 1;
            for (int i = 0; i < count && client.inputs.Count > 0; i++)
            {
                PlayerInput input = client.inputs.Dequeue();
                if (m_players.ContainsKey(client.playerId)) ApplyInput(m_players[client.playerId], input);
            }
        }
    }

    void ApplyInput(NetPlayer player, PlayerInput input)
    {
        if (m_state.winnerId < 0)
            player.SetNetworkState(Movement.Move(player.networkPosition, input), input.rotationY);
        player.lastInput = input.number;
    }

    public void OnChatRequest(int playerId, string text)
    {
        text = text.Trim();
        if (!IsPlayer(playerId) || text == "") return;
        if (text.Length > MaxChatLength) text = text.Substring(0, MaxChatLength);
        SendGameEvent(Messages.Text(m_names[playerId] + ": " + text));
    }

    void SendGameEvent(byte[] message)
    {
        OnGameEvent(message);
        foreach (ClientProxy client in m_server.Clients)
            if (client.replication != null) client.eventsOut.Send(message);
    }

    public void OnClientWelcomed(ClientProxy client)
    {
        client.replication = new ReplicationManagerServer(m_linking);
        client.delivery.onDeliverySuccess += client.replication.HandleDeliverySuccess;
        client.delivery.onDeliveryFailure += client.replication.HandleDeliveryFailure;
        foreach (int id in m_linking.Ids) client.replication.MarkCreate(id);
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

    public bool OnShootRequest(ShootDTO dto)
    {
        if (!m_players.ContainsKey(dto.playerId) || m_state.winnerId >= 0) return false;
        if (m_lastShot.ContainsKey(dto.playerId) && dto.time - m_lastShot[dto.playerId] < shootCooldown * 0.8f) return false;
        m_lastShot[dto.playerId] = dto.time;        // the shooter's clock, shots can arrive together after a loss

        Vector3 direction = new Vector3(dto.dirX, 0f, dto.dirZ).normalized;
        if (direction == Vector3.zero) return false;

        Vector3 offset = new Vector3(dto.x, dto.y, dto.z) - m_players[dto.playerId].networkPosition;
        offset.y = 0f;
        if (offset.magnitude > MaxShotOffset) return false;

        NetBullet bullet = (NetBullet)Spawn(NetObjectType.Bullet);
        bullet.ownerId = dto.playerId;
        bullet.direction = direction;
        bullet.timeLeft = bulletLifetime;
        bullet.rewind = Mathf.Clamp(m_tick - dto.tick, 0f, Interpolation.MaxStates);
        bullet.transform.position = new Vector3(dto.x, dto.y + 0.3f, dto.z) + direction * 0.6f;
        OnNetObjectCreated(bullet);
        CountShot(dto.playerId, false);
        return true;
    }

    void UpdateBullets()
    {
        for (int i = m_bullets.Count - 1; i >= 0; i--)
        {
            NetBullet bullet = m_bullets[i];
            bullet.timeLeft -= Time.deltaTime;

            bool blocked = bullet.Stopped || Movement.Blocked(bullet.transform.position, NetBullet.Radius);
            NetPlayer target = blocked ? null : HitPlayer(bullet);
            if (target != null)
            {
                CountShot(bullet.ownerId, true);
                OnHit(bullet.ownerId, target);
            }

            Vector3 p = bullet.transform.position;
            bool outside = Mathf.Abs(p.x) > Movement.ArenaSize + 1f || Mathf.Abs(p.z) > Movement.ArenaSize + 1f;
            if (target != null || blocked || outside || bullet.timeLeft <= 0f) Despawn(bullet);
        }
    }

    NetPlayer HitPlayer(NetBullet bullet)
    {
        foreach (NetPlayer player in m_players.Values)
        {
            if (player.playerId == bullet.ownerId) continue;

            Vector3 offset = bullet.transform.position - TargetPosition(player, bullet);
            if (Mathf.Abs(offset.y) > 1.2f) continue;
            offset.y = 0f;
            if (offset.magnitude < hitRadius) return player;
        }
        return null;
    }

    Vector3 TargetPosition(NetPlayer player, NetBullet bullet)
    {
        if (!lagCompensation || player.history.Count == 0) return player.networkPosition;

        float now = m_tick + m_sendTimer / Movement.Tick;
        return player.history.At(now - bullet.rewind);  // where the shooter saw it
    }

    void OnHit(int shooterId, NetPlayer target)
    {
        if (m_state.winnerId >= 0) return;

        target.health--;
        SendGameEvent(Messages.Hit(target.playerId));
        if (target.health > 0) return;

        target.health = maxHealth;
        target.SendToSpawn(SpawnPosition(target.playerId), SpawnRotation(target.playerId));
        SendGameEvent(Messages.Kill(shooterId, target.playerId));

        if (shooterId >= 0 && shooterId < m_state.points.Count) m_state.points[shooterId]++;
        Debug.Log("[GAME] " + m_names[shooterId] + " got " + m_names[target.playerId] + ", " + m_state.PointsOf(shooterId) + " points");

        if (m_state.PointsOf(shooterId) >= pointsToWin)
        {
            m_state.winnerId = shooterId;
            m_restartTime = Time.time + restartDelay;
            Debug.Log("[GAME] " + m_names[shooterId] + " wins");
        }
    }

    void UpdatePickups()
    {
        if (m_nextPickup == 0f) m_nextPickup = Time.time + pickupInterval;
        if (Time.time >= m_nextPickup && m_state.winnerId < 0)
        {
            m_nextPickup = Time.time + pickupInterval;
            Vector3 position;
            if (m_pickups.Count < maxPickups && TryFindPickupPosition(out position))
            {
                NetPickup pickup = (NetPickup)Spawn(NetObjectType.Pickup);
                pickup.position = position;
                OnNetObjectCreated(pickup);
            }
        }

        foreach (NetPickup pickup in m_pickups.ToArray())
        {
            foreach (NetPlayer player in m_players.Values)
            {
                Vector3 offset = player.networkPosition - pickup.position;
                offset.y = 0f;
                if (player.health >= maxHealth || offset.magnitude > pickupRadius) continue;

                player.health++;
                Despawn(pickup);
                break;
            }
        }
    }

    bool TryFindPickupPosition(out Vector3 position)
    {
        List<Vector3> free = new List<Vector3>();
        foreach (Transform point in pickupPoints)
            if (IsFarFromEverything(point.position)) free.Add(point.position);

        position = Vector3.zero;
        if (free.Count == 0) return false;
        position = free[Random.Range(0, free.Count)];
        return true;
    }

    bool IsFarFromEverything(Vector3 position)
    {
        position.y = 0f;
        foreach (NetPlayer player in m_players.Values)
        {
            Vector3 p = player.networkPosition;
            p.y = 0f;
            if (Vector3.Distance(p, position) < 3f) return false;
        }
        foreach (NetPickup pickup in m_pickups)
        {
            Vector3 p = pickup.position;
            p.y = 0f;
            if (Vector3.Distance(p, position) < 2f) return false;
        }
        return true;
    }

    void UpdateRounds()
    {
        if (m_state.winnerId < 0 || Time.time < m_restartTime) return;

        m_state.round++;
        m_state.winnerId = -1;
        for (int i = 0; i < m_state.points.Count; i++) m_state.points[i] = 0;
        foreach (NetPlayer player in m_players.Values)
        {
            player.health = maxHealth;
            player.SendToSpawn(SpawnPosition(player.playerId), SpawnRotation(player.playerId));
        }
        foreach (NetBullet bullet in m_bullets.ToArray()) Despawn(bullet);
        foreach (NetPickup pickup in m_pickups.ToArray()) Despawn(pickup);
        m_nextPickup = Time.time + pickupInterval;
        Debug.Log("[GAME] New round " + m_state.round);
    }
}
