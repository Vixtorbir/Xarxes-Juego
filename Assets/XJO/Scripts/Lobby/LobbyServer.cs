using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class LobbyServer : MonoBehaviour
{
    public int port = 9050;
    public string hostName = "Host";
    public bool autoStart = false;
    public int startWithPlayers = 0;
    public float timeout = 5f;

    public GameObject createPanel;
    public GameObject roomPanel;
    public TMP_InputField nameInput;
    public TMP_InputField chatInput;
    public TMP_Text infoText;
    public TMP_Text playersText;
    public TMP_Text chatText;

    const int MaxChatLines = 14;
    const int MaxPlayers = 8;

    TcpAcceptor m_acceptor;
    UdpChannel m_udp;
    readonly List<ClientProxy> m_clients = new List<ClientProxy>();
    readonly Dictionary<EndPoint, ClientProxy> m_clientsByAddress = new Dictionary<EndPoint, ClientProxy>();
    readonly List<string> m_chat = new List<string>();
    readonly System.Random m_random = new System.Random();
    bool m_running;
    bool m_inGame;

    public List<string> gameNames = new List<string>();
    public NetworkGame game;

    public IEnumerable<ClientProxy> Clients { get { return m_clients; } }

    public NetSim Sim
    {
        get
        {
            if (m_udp == null) return null;
            return m_udp.sim;
        }
    }

    void Start()
    {
        Application.runInBackground = true;
        ParseCommandLine();

        nameInput.text = hostName;
        createPanel.SetActive(true);
        roomPanel.SetActive(false);

        if (autoStart) OnCreateButton();
    }

    void OnDestroy() { StopNetwork(); }

    void Update()
    {
        if (!m_running) return;

        AcceptClients();
        ReceiveTcp();
        ReceiveUdp();
        foreach (ClientProxy client in m_clients) client.delivery.ProcessTimedOutPackets();
        m_udp.Update();
        if (m_inGame) ShowClientsInOverlay();
    }

    void ShowClientsInOverlay()
    {
        NetDebugOverlay.SetLine("Me", "host " + hostName + ", player 0");
        foreach (ClientProxy client in m_clients)
        {
            string address = client.udpAddress != null ? client.udpAddress.ToString() : "no Hello yet";
            NetDebugOverlay.SetLine("Client " + client.playerId, client.name + ", object " + client.objectId + ", " + address +
                ", RTT " + Mathf.RoundToInt(client.delivery.rtt * 1000f) + " ms, loss " + Mathf.RoundToInt(client.delivery.Loss * 100f) +
                " %, silent " + (Time.time - client.lastSeen).ToString("0.0") + " s");
        }
    }

    void ParseCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-port" && i + 1 < args.Length) int.TryParse(args[++i], out port);
            else if (args[i] == "-name" && i + 1 < args.Length) hostName = args[++i];
            else if (args[i] == "-autostart") autoStart = true;
            else if (args[i] == "-startwith" && i + 1 < args.Length) int.TryParse(args[++i], out startWithPlayers);
        }
    }

    public void OnCreateButton()
    {
        if (m_running) return;

        hostName = Messages.CleanName(nameInput.text, "Host");
        m_chat.Clear();
        chatText.text = "";
        createPanel.SetActive(false);
        roomPanel.SetActive(true);

        try
        {
            m_acceptor = new TcpAcceptor(port);
            m_udp = new UdpChannel(port);
        }
        catch (SocketException e)
        {
            StopNetwork();
            Debug.LogWarning("[SERVER] Could not open port " + port + ": " + e.SocketErrorCode);
            infoText.text = "Could not open port " + port + ": " + e.SocketErrorCode;
            AddChatLine("* Another room may already be open on this PC. Press Close room and try again");
            return;
        }

        m_running = true;
        infoText.text = "Port " + port + "   host " + hostName;
        UpdatePlayersText();
        InvokeRepeating("CheckTimeouts", 1f, 1f);
        Debug.Log("[SERVER] Listening on " + port + " (TCP lobby, UDP game)");
    }

    public void OnSendButton()
    {
        if (!m_running || chatInput.text == "") return;

        string line = hostName + ": " + chatInput.text;
        AddChatLine(line);
        SendToAllTcp("CHAT:" + line);
        chatInput.text = "";
    }

    public void OnStartButton()
    {
        if (!m_running || m_inGame) return;
        if (CountPlayers() == 0)
        {
            AddChatLine("* At least one player has to join first");
            return;
        }

        foreach (ClientProxy client in m_clients.ToArray())
            if (client.name == null) RemoveClient(client, "was not in the room yet");

        m_inGame = true;
        gameNames.Add(hostName);
        foreach (ClientProxy client in m_clients)
        {
            client.playerId = gameNames.Count;
            client.token = m_random.Next();
            client.lastSeen = Time.time;
            gameNames.Add(client.name);
        }

        string names = string.Join(",", gameNames);
        foreach (ClientProxy client in m_clients)
            client.link.Send(Messages.Text("START:" + client.playerId + ":" + client.token + ":" + names));
        Debug.Log("[SERVER] Game started with " + names);

        DontDestroyOnLoad(gameObject);
        SceneManager.LoadScene("S_Game");
    }

    public void OnBackButton()
    {
        SceneManager.LoadScene("S_Menu");
    }

    public void OnCloseButton()
    {
        StopNetwork();
        SceneManager.LoadScene("S_Menu");
    }

    public void EndGame()
    {
        SendToAllTcp("END:");
        StopNetwork();
        Destroy(gameObject);
        SceneManager.LoadScene("S_Menu");
    }

    void UpdatePlayersText()
    {
        playersText.text = hostName + " (host)\n";
        foreach (ClientProxy client in m_clients)
            if (client.name != null) playersText.text += client.name + "\n";
    }

    void AddChatLine(string line)
    {
        m_chat.Add(line);
        if (m_chat.Count > MaxChatLines) m_chat.RemoveAt(0);
        chatText.text = string.Join("\n", m_chat);
    }

    void AcceptClients()
    {
        TcpLink link;
        while (m_acceptor.TryAccept(out link))
        {
            ClientProxy client = new ClientProxy();
            client.link = link;
            m_clients.Add(client);
            Debug.Log("[SERVER] New connection from " + link.RemoteAddress);
        }
    }

    void ReceiveTcp()
    {
        foreach (ClientProxy client in m_clients.ToArray())
        {
            byte[] message;
            while (m_clients.Contains(client) && client.link.TryReceive(out message))
                OnTcpMessage(client, message);

            if (m_clients.Contains(client) && client.link.Closed)
                RemoveClient(client, "left");
        }
    }

    void OnTcpMessage(ClientProxy client, byte[] data)
    {
        string type, content;
        if (!Messages.TryReadCommand(data, out type, out content))
        {
            Debug.LogWarning("[SERVER] Bad lobby message from " + client.link.RemoteAddress);
            return;
        }
        string from = client.name;
        if (from == null) from = client.link.RemoteAddress.ToString();
        Debug.Log("[SERVER] TCP " + type + ":" + content + " from " + from);

        if (type == "JOIN")
        {
            OnJoin(client, content);
            return;
        }
        if (client.name == null) return;

        if (type == "CHAT" && !m_inGame)
        {
            string line = client.name + ": " + content;
            AddChatLine(line);
            SendToAllTcp("CHAT:" + line);
        }
        else if (type == "LEAVE")
        {
            RemoveClient(client, "left");
        }
    }

    void OnJoin(ClientProxy client, string requestedName)
    {
        if (client.name != null) return;

        string name = Messages.CleanName(requestedName, "Player");
        string refusal = null;
        if (m_inGame) refusal = "The game has already started";
        else if (NameTaken(name)) refusal = "The name " + name + " is already taken";
        else if (1 + CountPlayers() >= MaxPlayers) refusal = "The room is full (" + MaxPlayers + " players)";

        if (refusal != null)
        {
            client.link.Send(Messages.Text("REFUSE:" + refusal));
            RemoveClient(client, "was refused");
            return;
        }

        client.name = name;
        AddChatLine(name + " joined");
        SendPlayerList();

        if (startWithPlayers > 0 && CountPlayers() >= startWithPlayers) OnStartButton();
    }

    bool NameTaken(string name)
    {
        if (string.Equals(name, hostName, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (ClientProxy client in m_clients)
            if (string.Equals(client.name, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    int CountPlayers()
    {
        int count = 0;
        foreach (ClientProxy client in m_clients)
            if (client.name != null) count++;
        return count;
    }

    void RemoveClient(ClientProxy client, string reason)
    {
        if (!m_clients.Remove(client)) return;

        client.link.Close();
        if (client.udpAddress != null) m_clientsByAddress.Remove(client.udpAddress);
        if (client.name == null) return;

        Debug.Log("[SERVER] " + client.name + " " + reason);
        if (m_inGame)
        {
            NetDebugOverlay.SetLine("Client " + client.playerId, null);
            if (game != null) game.RemovePlayer(client.playerId);
            return;
        }

        AddChatLine(client.name + " " + reason);
        SendPlayerList();
    }

    void SendPlayerList()
    {
        string list = hostName;
        foreach (ClientProxy client in m_clients)
            if (client.name != null) list += "," + client.name;

        SendToAllTcp("PLAYERS:" + list);
        UpdatePlayersText();
    }

    void SendToAllTcp(string text)
    {
        byte[] message = Messages.Text(text);
        foreach (ClientProxy client in m_clients)
            if (client.name != null) client.link.Send(message);
    }

    void ReceiveUdp()
    {
        byte[] data;
        EndPoint from;
        while (m_udp.TryReceive(out data, out from))
        {
            try { OnUdpPacket(data, from); }
            catch (Exception e)
            {
                Debug.LogWarning("[SERVER] Bad game packet from " + from + ": " + e.Message);
            }
        }
    }

    void OnUdpPacket(byte[] data, EndPoint from)
    {
        ClientProxy client;
        bool known = m_clientsByAddress.TryGetValue(from, out client);
        if (known) client.lastSeen = Time.time;

        BinaryReader content = new BinaryReader(new MemoryStream(data));
        DeliveryNotificationManager delivery = known ? client.delivery : new DeliveryNotificationManager();
        if (!delivery.ProcessSequenceNumber(content)) return;
        delivery.ProcessAcks(content);
        if (content.BaseStream.Position == data.Length) return;    // only the header

        MsgType type = (MsgType)content.ReadByte();
        if (type == MsgType.Hello)
        {
            OnHello(content.ReadInt32(), content.ReadInt32(), from, delivery);
            return;
        }
        if (!known) return;

        switch (type)
        {
            case MsgType.Transform:
                OnTransformReceived(client, Serializer.ReadTransformDTO(content));
                break;
            case MsgType.Events:
                client.eventsIn.ReadPacket(content, message => OnClientEvent(client, message));
                break;
        }
    }

    void OnClientEvent(ClientProxy client, byte[] message)
    {
        BinaryReader content;
        MsgType type = Messages.Read(message, out content);
        if (type == MsgType.Shoot) OnShootReceived(client, Serializer.ReadShootDTO(content));
        else if (type == MsgType.Text && game != null) game.OnChatRequest(client.playerId, content.ReadString());
    }

    void OnHello(int playerId, int token, EndPoint from, DeliveryNotificationManager delivery)
    {
        if (!m_inGame || game == null) return;
        ClientProxy client = FindClient(playerId, token);
        if (client == null) return;

        int objectId;
        if (!game.TryGetPlayerObject(playerId, out objectId)) return;

        bool newAddress = client.udpAddress == null || !client.udpAddress.Equals(from);
        if (client.udpAddress == null) Debug.Log("[SERVER] " + client.name + " plays from " + from + " with object " + objectId);
        else if (newAddress) m_clientsByAddress.Remove(client.udpAddress);

        client.udpAddress = from;
        client.objectId = objectId;
        client.lastSeen = Time.time;
        client.delivery = delivery;
        m_clientsByAddress[from] = client;

        WelcomeDTO welcome = new WelcomeDTO();
        welcome.playerId = playerId;
        welcome.objectId = objectId;
        SendPacket(Messages.Welcome(welcome), client);

        if (newAddress)
        {
            client.delivery.onDeliverySuccess += client.eventsOut.HandleDeliverySuccess;
            client.delivery.onDeliveryFailure += client.eventsOut.HandleDeliveryFailure;
            game.OnClientWelcomed(client);
        }
    }

    ClientProxy FindClient(int playerId, int token)
    {
        foreach (ClientProxy client in m_clients)
            if (client.playerId == playerId && client.token == token) return client;
        return null;
    }

    void OnTransformReceived(ClientProxy client, TransformDTO dto)
    {
        if (dto.objectId != client.objectId || dto.sequence <= client.lastStateSequence) return;
        int statesSinceLast = dto.sequence - client.lastStateSequence;
        client.lastStateSequence = dto.sequence;

        if (game != null) game.OnTransformReceived(dto, statesSinceLast);
    }

    void OnShootReceived(ClientProxy client, ShootDTO dto)
    {
        if (dto.playerId != client.playerId || game == null) return;
        game.OnShootRequest(dto);
    }

    public void SendEvents(ClientProxy client)
    {
        byte[] packet = client.eventsOut.WritePacket();
        if (packet != null) client.eventsOut.OnSent(SendPacket(packet, client));
    }

    public int SendPacket(byte[] bytes, ClientProxy client)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        int sequence = client.delivery.WriteSequenceNumber(writer);
        client.delivery.WritePendingAcks(writer);
        writer.Write(bytes);
        m_udp.Send(stream.ToArray(), client.udpAddress);
        return sequence;
    }

    void CheckTimeouts()
    {
        if (!m_inGame) return;

        foreach (ClientProxy client in m_clients.ToArray())
            if (Time.time - client.lastSeen > timeout) RemoveClient(client, "timed out");
    }

    void StopNetwork()
    {
        CancelInvoke();
        foreach (ClientProxy client in m_clients) client.link.Close();
        m_clients.Clear();
        m_clientsByAddress.Clear();

        if (m_acceptor != null) { m_acceptor.Close(); m_acceptor = null; }
        if (m_udp != null) { m_udp.Close(); m_udp = null; }
        if (m_running) Debug.Log("[SERVER] Stopped");
        m_running = false;
    }
}
