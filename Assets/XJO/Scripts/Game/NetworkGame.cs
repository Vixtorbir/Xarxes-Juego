using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public partial class NetworkGame : MonoBehaviour
{
    public float smoothing = 15f;
    public bool prediction = true;
    public bool reconciliation = true;
    public bool interpolation = true;
    public bool lagCompensation = true;

    public float shootCooldown = 0.4f;
    public float bulletSpeed = 15f;
    public float bulletLifetime = 2f;
    public float hitRadius = 0.7f;
    public int maxHealth = 3;
    public int pointsToWin = 3;
    public float restartDelay = 4f;

    public float pickupInterval = 6f;
    public int maxPickups = 2;
    public float pickupRadius = 1f;
    public float killMessageTime = 2.5f;

    public GameObject playerPrefab;
    public GameObject bulletPrefab;
    public GameObject gameStatePrefab;
    public GameObject pickupPrefab;
    public Material[] playerMaterials;

    public Transform[] spawnPoints;
    public Transform[] nameLabels;
    public HealthBar[] healthBars;
    public Transform[] pickupPoints;

    public TMP_Text goalText;
    public TMP_Text scoreText;
    public TMP_Text leaveButtonText;
    public GameObject winPanel;
    public TMP_Text winText;

    const float GroundY = 1f;

    LobbyServer m_server;
    LobbyClient m_client;
    List<string> m_names;
    int m_localId;

    readonly LinkingContext m_linking = new LinkingContext();
    ReplicationManagerClient m_replicationClient;
    readonly RenderClock m_clock = new RenderClock();

    readonly Dictionary<int, NetPlayer> m_players = new Dictionary<int, NetPlayer>();
    readonly List<NetBullet> m_bullets = new List<NetBullet>();
    readonly List<NetPickup> m_pickups = new List<NetPickup>();
    NetGameState m_state;

    PredictedPlayer m_predicted;
    float m_sendTimer;
    float m_nextShot;
    int m_nextInput;
    float m_rotationY;
    int m_appliedRespawns;

    void Start()
    {
        m_server = FindAnyObjectByType<LobbyServer>();
        m_client = FindAnyObjectByType<LobbyClient>();
        Movement.SetObstacles(FindObjectsByType<Obstacle>(FindObjectsSortMode.None));

        if (m_server != null)
        {
            m_server.game = this;
            m_names = m_server.gameNames;
            m_localId = 0;
            CreateWorld();
        }
        else if (m_client != null)
        {
            m_client.game = this;
            m_names = m_client.gameNames;
            m_localId = m_client.localId;
            m_replicationClient = new ReplicationManagerClient(m_linking, this);
        }
        else
        {
            SceneManager.LoadScene("S_Menu");
            return;
        }

        goalText.text = "First to " + pointsToWin + " points wins";
        leaveButtonText.text = m_server != null ? "End game" : "Leave";
        UpdateHud();
        SetUpDebugOverlay();
        ReadTestOptions();
        Cursor.visible = false;                     // the crosshair takes its place
    }

    void OnDestroy()
    {
        Cursor.visible = true;
    }

    void SetUpDebugOverlay()
    {
        NetSim sim = m_server != null ? m_server.Sim : m_client.Sim;
        if (sim == null) return;
        NetDebugOverlay.AddSlider("Latency (s)", () => sim.latency, v => sim.latency = v, 0f, 0.5f);
        NetDebugOverlay.AddSlider("Jitter (s)", () => sim.jitter, v => sim.jitter = v, 0f, 0.1f);
        NetDebugOverlay.AddSlider("Packet loss", () => sim.dropChance, v => sim.dropChance = v, 0f, 0.5f);
        if (m_client != null)
        {
            NetDebugOverlay.AddButton("Prediction on / off", () => prediction = !prediction);
            NetDebugOverlay.AddButton("Reconciliation on / off", () => reconciliation = !reconciliation);
            NetDebugOverlay.AddButton("Interpolation on / off", () => interpolation = !interpolation);
        }
        if (m_server != null) NetDebugOverlay.AddButton("Lag compensation on / off", () => lagCompensation = !lagCompensation);
        NetDebugOverlay.AddButton(m_server != null ? "End game" : "Disconnect", OnLeaveButton);
    }

    public NetObject CreateNetObject(NetObjectType type)
    {
        GameObject prefab = null;
        if (type == NetObjectType.Player) prefab = playerPrefab;
        else if (type == NetObjectType.Bullet) prefab = bulletPrefab;
        else if (type == NetObjectType.GameState) prefab = gameStatePrefab;
        else if (type == NetObjectType.Pickup) prefab = pickupPrefab;
        if (prefab == null) return null;

        NetObject obj = Instantiate(prefab).GetComponent<NetObject>();
        obj.type = type;
        if (type == NetObjectType.Bullet) ((NetBullet)obj).speed = bulletSpeed;
        return obj;
    }

    public void OnNetObjectCreated(NetObject obj)
    {
        if (obj.type == NetObjectType.Player)
        {
            SetUpPlayer((NetPlayer)obj);
        }
        else if (obj.type == NetObjectType.Bullet)
        {
            NetBullet bullet = (NetBullet)obj;
            bullet.GetComponent<Renderer>().sharedMaterial = PlayerMaterial(bullet.ownerId);
            m_bullets.Add(bullet);
        }
        else if (obj.type == NetObjectType.Pickup)
        {
            m_pickups.Add((NetPickup)obj);
        }
        else if (obj.type == NetObjectType.GameState)
        {
            m_state = (NetGameState)obj;
        }
    }

    public void OnNetObjectDestroyed(NetObject obj)
    {
        NetDebugOverlay.SetLine("Object " + obj.id, null);
        if (obj.type == NetObjectType.Player)
        {
            ShowPlayerLabel(((NetPlayer)obj).playerId, false);
            m_players.Remove(((NetPlayer)obj).playerId);
        }
        else if (obj.type == NetObjectType.Bullet)
        {
            m_bullets.Remove((NetBullet)obj);
        }
        else if (obj.type == NetObjectType.Pickup)
        {
            m_pickups.Remove((NetPickup)obj);
        }
    }

    void SetUpPlayer(NetPlayer player)
    {
        int id = player.playerId;
        if (id < 0 || id >= m_names.Count || id >= spawnPoints.Length || m_players.ContainsKey(id))
        {
            Debug.LogWarning("[GAME] Ignoring player object " + player.id + " for player " + id);
            return;
        }

        player.name = "Player " + id + " " + m_names[id];
        player.GetComponent<Renderer>().sharedMaterial = PlayerMaterial(id);
        player.isLocal = id == m_localId;
        player.transform.position = player.networkPosition;
        player.transform.rotation = Quaternion.Euler(0f, player.networkRotation, 0f);
        if (player.isLocal)
        {
            m_appliedRespawns = player.respawns;
            m_rotationY = player.networkRotation;
            m_predicted = new PredictedPlayer(player.networkPosition);
        }

        m_players[id] = player;
        ShowPlayerLabel(id, true);
    }

    Material PlayerMaterial(int playerId)
    {
        return playerMaterials[Mathf.Abs(playerId) % playerMaterials.Length];
    }

    void Update()
    {
        if (m_names == null) return;

        FitCamera();

        NetPlayer me = null;
        if (m_players.ContainsKey(m_localId))
        {
            me = m_players[m_localId];
            CheckRespawn(me);
            if (!m_bot) Aim(me);
            if (m_state != null && m_state.winnerId < 0) TryShoot(me);
        }
        m_clock.Update(Time.deltaTime);
        foreach (NetPlayer player in m_players.Values)
        {
            if (player.isLocal && (m_server != null || prediction)) DrawLocalPlayer(player);
            else if (!player.isLocal && m_client != null && interpolation && player.history.Count > 0) DrawRemotePlayer(player);
            else player.MoveTowardsNetworkState(smoothing);
        }

        if (m_server != null)
        {
            UpdateBullets();
            UpdatePickups();
            UpdateRounds();
        }
        UpdateHud();
        UpdateTest(me);

        m_sendTimer += Time.deltaTime;
        if (m_sendTimer >= Movement.Tick)
        {
            m_sendTimer = Mathf.Min(m_sendTimer - Movement.Tick, Movement.Tick);
            if (m_server != null) Tick();
            else
            {
                SendInput(me);
                m_client.SendEvents();
            }
        }
    }

    Vector3 SpawnPosition(int id)
    {
        Vector3 position = spawnPoints[id].position;
        position.y = GroundY;
        return position;
    }

    Quaternion SpawnRotation(int id)
    {
        return spawnPoints[id].rotation;
    }

    void CheckRespawn(NetPlayer me)
    {
        if (me.respawns == m_appliedRespawns) return;

        m_appliedRespawns = me.respawns;
        m_rotationY = SpawnRotation(me.playerId).eulerAngles.y;
    }

    void DrawLocalPlayer(NetPlayer me)
    {
        Vector3 from = m_predicted.previousPosition;
        if (Vector3.Distance(from, m_predicted.position) > 4f) from = m_predicted.position;    // a respawn, no slide
        me.transform.position = Vector3.Lerp(from, m_predicted.position, m_sendTimer / Movement.Tick);
        me.transform.rotation = Quaternion.Euler(0f, m_rotationY, 0f);
    }

    void DrawRemotePlayer(NetPlayer player)
    {
        player.transform.position = player.history.At(m_clock.ShownTick);
        player.transform.rotation = Quaternion.Euler(0f, player.history.RotationAt(m_clock.ShownTick), 0f);
    }

    void Aim(NetPlayer me)
    {
        Mouse mouse = Mouse.current;
        Camera cam = Camera.main;
        if (mouse == null || cam == null || m_chatOpen) return;

        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
        Plane ground = new Plane(Vector3.up, me.transform.position);     // the height of the player
        float distance;
        if (!ground.Raycast(ray, out distance)) return;

        Vector3 direction = ray.GetPoint(distance) - me.transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.01f) m_rotationY = Quaternion.LookRotation(direction).eulerAngles.y;
    }

    PlayerInput ReadInput()
    {
        Vector3 direction = Vector3.zero;
        Keyboard keyboard = Keyboard.current;
        if (m_bot && m_state != null && m_state.winnerId < 0) direction = BotDirection();
        else if (keyboard != null && !m_chatOpen && m_state != null && m_state.winnerId < 0)     // nobody moves while the round is over
        {
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) direction.z += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) direction.z -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) direction.x += 1f;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) direction.x -= 1f;
        }

        if (m_bot) OnBotInput(direction);
        if (direction != Vector3.zero)
        {
            direction.Normalize();
            if (m_bot) m_rotationY = Quaternion.LookRotation(direction).eulerAngles.y;     // the others aim with the mouse
        }

        PlayerInput input = new PlayerInput();
        input.number = m_nextInput++;
        input.x = direction.x;
        input.z = direction.z;
        input.rotationY = m_rotationY;
        return input;
    }

    void TryShoot(NetPlayer me)
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        bool overButton = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        Vector3 direction = Quaternion.Euler(0f, m_rotationY, 0f) * Vector3.forward;
        bool pressed = m_bot ? BotWantsToShoot(me, ref direction) :
            (keyboard != null && keyboard.fKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame && !overButton);
        if (!pressed || m_chatOpen || Time.time < m_nextShot) return;
        m_nextShot = Time.time + shootCooldown;

        Vector3 position = me.transform.position;
        ShootDTO dto = new ShootDTO();
        dto.playerId = m_localId;
        dto.time = Time.time;
        dto.tick = m_server != null ? m_tick : m_clock.ShownTick;     // the moment the shooter saw the others
        dto.x = position.x;
        dto.y = position.y;
        dto.z = position.z;
        dto.dirX = direction.x;
        dto.dirZ = direction.z;

        me.ShowShot();
        if (m_server != null) OnShootRequest(dto);
        else m_client.SendShoot(dto);
    }

    void SendInput(NetPlayer me)
    {
        if (me == null)
        {
            m_client.SendEmpty();
            return;
        }

        PlayerInput input = ReadInput();
        if (prediction) m_predicted.Predict(input);
        m_client.SendInput(input);
    }

    public void OnReplicationPacket(BinaryReader content)
    {
        m_replicationClient.ReadPacket(content);
        m_clock.OnPacket(m_replicationClient.LastTick);
    }

    public void OnNetObjectRead(NetObject obj)
    {
        if (obj.type != NetObjectType.Player) return;

        NetPlayer player = (NetPlayer)obj;
        if (player.isLocal) m_predicted.Reconcile(player.networkPosition, player.lastInput, reconciliation);
        else player.history.Add(m_replicationClient.LastTick, player.networkPosition, player.networkRotation);
    }

    public void OnGameEvent(byte[] message)
    {
        BinaryReader content;
        MsgType type = Messages.Read(message, out content);
        if (type == MsgType.Hit) ShowHit(content.ReadInt32());
        else if (type == MsgType.Kill) ShowKill(content.ReadInt32(), content.ReadInt32());
        else if (type == MsgType.Text) AddChatLine(content.ReadString());
    }

    void ShowHit(int victimId)
    {
        if (m_players.ContainsKey(victimId)) m_players[victimId].Flash();
    }

    public void OnLeaveButton()
    {
        if (m_server != null) m_server.EndGame();
        else m_client.LeaveGame();
    }
}
