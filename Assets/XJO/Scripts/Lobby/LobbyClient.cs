using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// A player. The lobby and the chat go over TCP, so if the host closes we know at once. When the
// game starts we open a UDP socket, say Hello until the Welcome arrives, and play over UDP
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
    const int ShotCopies = 3;
    const float ShotCopySpacing = 0.05f;

    struct ShotCopy { public float time; public byte[] data; }

    TcpLink m_link;
    UdpChannel m_udp;
    IPAddress m_serverAddress;
    EndPoint m_serverEndPoint;
    readonly List<string> m_chat = new List<string>();
    readonly List<ShotCopy> m_shotCopies = new List<ShotCopy>();
    bool m_connecting;
    Socket m_connectSocket;
    volatile bool m_connectDone;
    volatile string m_connectError;
    int m_token;
    bool m_welcomed;
    bool m_inGame;
    float m_lastReceived;

    // Filled by the START message of the server
    public List<string> gameNames = new List<string>();
    public int localId;
    public NetworkGame game;

    public int PingMs { get; private set; }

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
            SendShotCopies();
            if (m_udp != null) m_udp.Update();
        }
        if (m_inGame) NetDebugOverlay.SetLine("Me", userName + ", player " + localId + ", ping " + PingMs + " ms");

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

    // ---------------------------------------------------------------------------------- UI ---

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

    // Connect waits until the host answers, so it runs in its own thread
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

    // --------------------------------------------------------------------------------- TCP ---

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

    // START:<myId>:<token>:<name0>,<name1>,...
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

        m_inGame = true;
        m_lastReceived = Time.time;
        InvokeRepeating("SendHello", 0f, helloInterval);
        InvokeRepeating("SendPing", 1f, 1f);
        Debug.Log("[CLIENT] Game started, my player is " + localId);

        // This object goes on to the game scene, so the game uses the same sockets as the lobby
        DontDestroyOnLoad(gameObject);
        SceneManager.LoadScene("S_Game");
    }

    // --------------------------------------------------------------------------------- UDP ---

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
        BinaryReader content;
        switch (Messages.Read(data, out content))
        {
            case MsgType.Welcome:
                WelcomeDTO welcome = Serializer.ReadWelcomeDTO(content);
                if (m_welcomed) break;
                m_welcomed = true;
                Debug.Log("[CLIENT] Welcome from the host, my object is " + welcome.objectId);
                break;
            case MsgType.Pong:
                PingMs = Mathf.RoundToInt((Time.realtimeSinceStartup - content.ReadSingle()) * 1000f);
                break;
            case MsgType.Replication:
                // Before the game scene is loaded there is nobody to read it. Creates are
                // repeated for 1 s and every Update carries the type, so nothing is missed
                if (game != null) game.OnReplicationPacket(content);
                break;
        }
    }

    // UDP can lose the Hello, so it is repeated until the Welcome arrives
    void SendHello()
    {
        if (m_welcomed)
        {
            CancelInvoke("SendHello");
            return;
        }
        SendUdp(Messages.Hello(localId, m_token));
    }

    void SendPing()
    {
        SendUdp(Messages.Ping(Time.realtimeSinceStartup, PingMs));
    }

    public void SendTransform(TransformDTO dto)
    {
        SendUdp(Messages.Transform(dto));
    }

    // A shot happens once and is not state, so a lost one would be lost for good. It is sent
    // 3 times, 50 ms apart, and the host keeps the first copy (redundancy, like the Creates)
    public void SendShoot(ShootDTO dto)
    {
        byte[] data = Messages.Shoot(dto);
        for (int i = 0; i < ShotCopies; i++)
        {
            ShotCopy copy = new ShotCopy();
            copy.time = Time.time + i * ShotCopySpacing;
            copy.data = data;
            m_shotCopies.Add(copy);
        }
        SendShotCopies();
    }

    void SendShotCopies()
    {
        for (int i = 0; i < m_shotCopies.Count; )
        {
            if (Time.time >= m_shotCopies[i].time)
            {
                SendUdp(m_shotCopies[i].data);
                m_shotCopies.RemoveAt(i);
            }
            else i++;
        }
    }

    void SendUdp(byte[] data)
    {
        if (m_udp != null) m_udp.Send(data, m_serverEndPoint);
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
