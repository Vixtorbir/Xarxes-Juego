using System.Net;

// What the host knows about one player. The TCP link is its lobby connection, the UDP address
// is where its game packets come from.
public class ClientProxy
{
    public TcpLink link;
    public string name;             // null until its JOIN arrives
    public int playerId = -1;       // given when the host presses Start
    public int token;               // sent in START over TCP, the UDP Hello has to repeat it
    public int objectId;            // the network ID of its player object, sent in Welcome
    public EndPoint udpAddress;     // from the UDP Hello, null until it arrives
    public float lastSeen;          // last UDP packet, for the timeout in the game
    public int pingMs;              // reported by the client in each Ping, for the debug overlay
}
