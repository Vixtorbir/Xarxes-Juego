using System.Net;

public class ClientProxy
{
    public TcpLink link;
    public string name;
    public int playerId = -1;
    public int token;
    public int objectId;
    public EndPoint udpAddress;
    public float lastSeen;
    public int lastStateSequence;
    public DeliveryNotificationManager delivery = new DeliveryNotificationManager();
    public ReplicationManagerServer replication;
    public ReliableChannel eventsIn = new ReliableChannel(MsgType.Events);
    public ReliableChannel eventsOut = new ReliableChannel(MsgType.Events);
}
