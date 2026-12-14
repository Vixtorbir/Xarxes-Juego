using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class LobbyClient : MonoBehaviour
{
    public string serverIp = "127.0.0.1";
    public int port = 9050;
    public string userName = "Player";
    public bool autoJoin = false;
    public float timeout = 5f;
    public float helloInterval = 0.5f;

    public GameObject joinPanel;
    public GameObject roomPanel;
    public TMP_InputField nameInput;
    public TMP_InputField ipInput;
    public TMP_Text statusText;
    public TMP_Text infoText;
    public TMP_Text playersText;
    public TMP_Text chatText;
    public TMP_InputField chatInput;

    const int MaxChatLines = 14;

    TcpLink m_link;
    UdpChannel m_udp;
    DeliveryNotificationManager m_delivery;
    public DeliveryNotificationManager Delivery { get { return m_delivery; } }
    ReliableChannel m_eventsOut;
    ReliableChannel m_eventsIn;
    ReliableChannel m_inputsOut;
    IPAddress m_serverAddress;
    EndPoint m_serverEndPoint;
    readonly List<string> m_chat = new List<string>();
    bool m_connecting;
    Socket m_connectSocket;
    volatile bool m_connectDone;
    volatile string m_connectError;
    int m_token;
    bool m_welcomed;
    bool m_inGame;
    float m_lastReceived;

    public List<string> gameNames = new List<string>();
    public int localId;
    public NetworkGame game;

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

        nameInput.text = userName;
        ipInput.text = serverIp;
        ShowJoinPanel("");

        if (autoJoin) OnJoinButton();
    }

    void OnDestroy() { StopNetwork(); }

    void Update()
    {
        if (m_connecting && m_connectDone) FinishConnecting();
        if (m_link != null) ReceiveTcp();
        if (m_udp != null)
        {
            ReceiveUdp();
            m_delivery.ProcessTimedOutPackets();
            if (m_udp != null) m_udp.Update();
        }
        if (m_inGame) NetDebugOverlay.SetLine("Me", userName + ", player " + localId + ", RTT " + Mathf.RoundToInt(m_delivery.rtt * 1000f) +
            " ms, loss " + Mathf.RoundToInt(m_delivery.Loss * 100f) + " %");

        if (m_inGame && Time.time - m_lastReceived > timeout)
        {
            Debug.Log("[CLIENT] Nothing from the host for " + timeout + " s");
            QuitGame();
        }
    }

    void ParseCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-ip" && i + 1 < args.Length) serverIp = args[++i];
            else if (args[i] == "-port" && i + 1 < args.Length) int.TryParse(args[++i], out port);
            else if (args[i] == "-name" && i + 1 < args.Length) userName = args[++i];
            else if (args[i] == "-autojoin") autoJoin = true;
        }
    }

    public void OnJoinButton()
    {
        if (m_link != null || m_connecting) return;

        userName = Messages.CleanName(nameInput.text, "Player");
        serverIp = ipInput.text.Trim();
        if (!IPAddress.TryParse(serverIp, out m_serverAddress))
        {
            ShowJoinPanel("Invalid IP: " + serverIp);
            return;
        }

        infoText.text = serverIp + ":" + port + "   name " + userName;
        playersText.text = "";
        m_chat.Clear();
        AddChatLine("* Connecting to " + serverIp + "...");
        joinPanel.SetActive(false);
        roomPanel.SetActive(true);

        m_connecting = true;
        m_connectDone = false;
        m_connectError = null;
        m_connectSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        Thread thread = new Thread(ConnectThread);
        thread.IsBackground = true;
        thread.Start();
    }

    void ConnectThread()
    {
        try { m_connectSocket.Connect(m_serverAddress, port); }
        catch (SocketException e)
        {
            if (e.SocketErrorCode == SocketError.ConnectionRefused) m_connectError = "nobody is hosting there";
            else m_connectError = e.SocketErrorCode.ToString();
        }
        catch (ObjectDisposedException)
        {
            m_connectError = "cancelled";
        }
        m_connectDone = true;
    }

    void FinishConnecting()
    {
        m_connecting = false;
        if (m_connectError != null)
        {
            m_connectSocket.Close();
            ShowJoinPanel("Could not connect to " + serverIp + ": " + m_connectError);
            return;
        }

        m_link = new TcpLink(m_connectSocket);
        m_serverEndPoint = new IPEndPoint(m_serverAddress, port);
        m_chat.Clear();
        chatText.text = "";
        m_link.Send(Messages.Text("JOIN:" + userName));
        Debug.Log("[CLIENT] Connected to " + serverIp + ":" + port);
    }

    public void OnSendButton()
    {
        if (m_link == null || chatInput.text == "") return;

        m_link.Send(Messages.Text("CHAT:" + chatInput.text));
        chatInput.text = "";
    }

    public void OnLeaveButton()
    {
        if (m_link != null) m_link.Send(Messages.Text("LEAVE:"));
        StopNetwork();
        ShowJoinPanel("");
    }

    public void OnBackButton()
    {
        SceneManager.LoadScene("S_Menu");
    }

    public void LeaveGame()
    {
        if (m_link != null) m_link.Send(Messages.Text("LEAVE:"));
        QuitGame();
    }

    void ShowJoinPanel(string status)
    {
        joinPanel.SetActive(true);
        roomPanel.SetActive(false);
        statusText.text = status;
    }

    void AddChatLine(string line)
    {
        m_chat.Add(line);
        if (m_chat.Count > MaxChatLines) m_chat.RemoveAt(0);
        chatText.text = string.Join("\n", m_chat);
    }

    void ReceiveTcp()
    {
        byte[] message;
        while (m_link != null && m_link.TryReceive(out message))
            OnTcpMessage(message);

        if (m_link != null && m_link.Closed) OnHostLost();
    }

    void OnTcpMessage(byte[] data)
    {
        string type, content;
        if (!Messages.TryReadCommand(data, out type, out content))
        {
            Debug.LogWarning("[CLIENT] Bad lobby message");
            return;
        }
        Debug.Log("[CLIENT] TCP " + type + ":" + content);

        if (type == "PLAYERS" && !m_inGame)
        {
            playersText.text = content.Replace(",", "\n");
        }
        else if (type == "CHAT" && !m_inGame)
        {
            AddChatLine(content);
        }
        else if (type == "REFUSE")
        {
            StopNetwork();
            ShowJoinPanel(content);
        }
        else if (type == "START")
        {
            StartGame(content);
        }
        else if (type == "END")
        {
            QuitGame();
        }
    }

    void OnHostLost()
    {
        Debug.Log("[CLIENT] The host closed the connection");
        if (m_inGame)
        {
            QuitGame();
            return;
        }
        StopNetwork();
        ShowJoinPanel("The host closed the room");
    }

    void StartGame(string content)
    {
        if (m_inGame) return;

        string[] parts = content.Split(new[] { ':' }, 3);
        if (parts.Length < 3 || !int.TryParse(parts[0], out localId) || !int.TryParse(parts[1], out m_token))
        {
            Debug.LogWarning("[CLIENT] Bad START message: " + content);
            return;
        }
        gameNames.AddRange(parts[2].Split(','));

        try { m_udp = new UdpChannel(0); }
        catch (SocketException e)
        {
            Debug.LogWarning("[CLIENT] Could not open a UDP socket: " + e.SocketErrorCode);
            LeaveGame();
            return;
        }

        m_delivery = new DeliveryNotificationManager();
        m_eventsOut = new ReliableChannel(MsgType.Events);
        m_eventsIn = new ReliableChannel(MsgType.Events);
        m_inputsOut = new ReliableChannel(MsgType.Input);
        m_delivery.onDeliverySuccess += m_eventsOut.HandleDeliverySuccess;
        m_delivery.onDeliveryFailure += m_eventsOut.HandleDeliveryFailure;
        m_delivery.onDeliverySuccess += m_inputsOut.HandleDeliverySuccess;
        m_delivery.onDeliveryFailure += m_inputsOut.HandleDeliveryFailure;
        m_inGame = true;
        m_lastReceived = Time.time;
        InvokeRepeating("SendHello", 0f, helloInterval);
        Debug.Log("[CLIENT] Game started, my player is " + localId);

        DontDestroyOnLoad(gameObject);
        SceneManager.LoadScene("S_Game");
    }

    void ReceiveUdp()
    {
        byte[] data;
        EndPoint from;
        while (m_udp != null && m_udp.TryReceive(out data, out from))
        {
            m_lastReceived = Time.time;
            try { OnUdpPacket(data); }
            catch (Exception e)
            {
                Debug.LogWarning("[CLIENT] Bad game packet: " + e.Message);
            }
        }
    }

    void OnUdpPacket(byte[] data)
    {
        BinaryReader content = new BinaryReader(new MemoryStream(data));
        if (!m_delivery.ProcessSequenceNumber(content)) return;
        m_delivery.ProcessAcks(content);
        if (content.BaseStream.Position == data.Length) return;    // only the header

        switch ((MsgType)content.ReadByte())
        {
            case MsgType.Welcome:
                WelcomeDTO welcome = Serializer.ReadWelcomeDTO(content);
                if (m_welcomed) break;
                m_welcomed = true;
                Debug.Log("[CLIENT] Welcome from the host, my object is " + welcome.objectId);
                break;
            case MsgType.Replication:
                if (game != null) game.OnReplicationPacket(content);
                break;
            case MsgType.Events:
                m_eventsIn.ReadPacket(content, OnServerEvent);
                break;
        }
    }

    void OnServerEvent(byte[] message)
    {
        if (game != null) game.OnGameEvent(message);
    }

    void SendHello()
    {
        if (m_welcomed)
        {
            CancelInvoke("SendHello");
            return;
        }
        SendPacket(Messages.Hello(localId, m_token));
    }

    public void SendInput(PlayerInput input)
    {
        m_inputsOut.Send(Messages.Input(input));
        byte[] packet = m_inputsOut.WritePacket();
        if (packet != null) m_inputsOut.OnSent(SendPacket(packet));
    }

    public void SendEmpty()
    {
        SendPacket(new byte[0]);
    }

    public void SendShoot(ShootDTO dto)
    {
        m_eventsOut.Send(Messages.Shoot(dto));
    }

    public void SendChat(string text)
    {
        m_eventsOut.Send(Messages.Text(text));
    }

    public void SendEvents()
    {
        byte[] packet = m_eventsOut.WritePacket();
        if (packet != null) m_eventsOut.OnSent(SendPacket(packet));
    }

    int SendPacket(byte[] bytes)
    {
        if (m_udp == null) return -1;

        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        int sequence = m_delivery.WriteSequenceNumber(writer);
        m_delivery.WritePendingAcks(writer);
        writer.Write(bytes);
        m_udp.Send(stream.ToArray(), m_serverEndPoint);
        return sequence;
    }

    void QuitGame()
    {
        m_inGame = false;
        StopNetwork();
        Destroy(gameObject);
        SceneManager.LoadScene("S_Menu");
    }

    void StopNetwork()
    {
        CancelInvoke();
        if (m_connecting)
        {
            m_connecting = false;
            m_connectSocket.Close();
        }
        if (m_link != null) { m_link.Close(); m_link = null; }
        if (m_udp != null) { m_udp.Close(); m_udp = null; }
        m_welcomed = false;
    }
}
