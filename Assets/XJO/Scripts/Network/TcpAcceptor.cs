using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;

// The host's TCP listening socket. A thread accepts the players and the main thread takes them
// with TryAccept. The constructor throws SocketException if the port is already in use.
public class TcpAcceptor
{
    readonly Socket m_listener;
    readonly ConcurrentQueue<TcpLink> m_accepted = new ConcurrentQueue<TcpLink>();

    public TcpAcceptor(int port)
    {
        m_listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            m_listener.Bind(new IPEndPoint(IPAddress.Any, port));
            m_listener.Listen(10);
        }
        catch (SocketException)
        {
            m_listener.Close();
            throw;
        }

        Thread thread = new Thread(AcceptLoop);
        thread.IsBackground = true;
        thread.Start();
    }

    public bool TryAccept(out TcpLink link)
    {
        return m_accepted.TryDequeue(out link);
    }

    public void Close()
    {
        m_listener.Close();
        TcpLink link;
        while (m_accepted.TryDequeue(out link)) link.Close();
    }

    void AcceptLoop()
    {
        while (true)
        {
            Socket socket;
            try { socket = m_listener.Accept(); }
            catch (SocketException) { return; }
            catch (ObjectDisposedException) { return; }

            m_accepted.Enqueue(new TcpLink(socket));
        }
    }
}
