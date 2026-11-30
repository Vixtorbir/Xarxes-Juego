using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;

public class UdpChannel
{
    const int MaxPacketSize = 64 * 1024;

    struct Packet { public byte[] data; public EndPoint from; }

    readonly Socket m_socket;
    readonly ConcurrentQueue<Packet> m_inbox = new ConcurrentQueue<Packet>();
    volatile bool m_open = true;

    public NetSim sim;

    public UdpChannel(int port)
    {
        m_socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try { m_socket.Bind(new IPEndPoint(IPAddress.Any, port)); }
        catch (SocketException)
        {
            m_socket.Close();
            throw;
        }
        sim = new NetSim(m_socket);

        Thread thread = new Thread(ReceiveLoop);
        thread.IsBackground = true;
        thread.Start();
    }

    public void Send(byte[] data, EndPoint to)
    {
        if (m_open && to != null) sim.Send(data, to);
    }

    public void Update()
    {
        if (m_open) sim.Update();
    }

    public bool TryReceive(out byte[] data, out EndPoint from)
    {
        Packet packet;
        if (!m_inbox.TryDequeue(out packet))
        {
            data = null;
            from = null;
            return false;
        }

        data = packet.data;
        from = packet.from;
        NetDebugOverlay.CountReceived(data.Length);
        return true;
    }

    public void Close()
    {
        m_open = false;
        m_socket.Close();
    }

    void ReceiveLoop()
    {
        byte[] buffer = new byte[MaxPacketSize];
        while (m_open)
        {
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            int received;
            try { received = m_socket.ReceiveFrom(buffer, ref from); }
            catch (SocketException e)
            {
                if (e.SocketErrorCode == SocketError.ConnectionReset) continue;
                return;
            }
            catch (ObjectDisposedException) { return; }

            if (received == 0) continue;

            Packet packet = new Packet();
            packet.data = new byte[received];
            Array.Copy(buffer, packet.data, received);
            packet.from = from;
            m_inbox.Enqueue(packet);
        }
    }
}
