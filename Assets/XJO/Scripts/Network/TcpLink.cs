using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;

// One TCP connection, for the lobby and the chat. Each message goes with its length first.
// A thread receives the messages into a queue, and the main thread reads them with TryReceive
public class TcpLink
{
    const int MaxMessageSize = 64 * 1024;

    readonly Socket m_socket;
    readonly ConcurrentQueue<byte[]> m_inbox = new ConcurrentQueue<byte[]>();
    volatile bool m_open = true;

    public IPAddress RemoteAddress;

    public TcpLink(Socket socket)
    {
        m_socket = socket;
        m_socket.NoDelay = true;
        RemoteAddress = ((IPEndPoint)socket.RemoteEndPoint).Address;

        Thread thread = new Thread(ReceiveLoop);
        thread.IsBackground = true;
        thread.Start();
    }

    // The other side closed the connection and every message it sent has been read
    public bool Closed
    {
        get { return !m_open && m_inbox.IsEmpty; }
    }

    public bool TryReceive(out byte[] message)
    {
        return m_inbox.TryDequeue(out message);
    }

    public void Send(byte[] message)
    {
        if (!m_open) return;

        byte[] framed = new byte[4 + message.Length];
        BitConverter.GetBytes(message.Length).CopyTo(framed, 0);
        message.CopyTo(framed, 4);

        try { m_socket.Send(framed); }
        catch (SocketException) { m_open = false; }
        catch (ObjectDisposedException) { m_open = false; }
    }

    public void Close()
    {
        m_open = false;
        try { m_socket.Shutdown(SocketShutdown.Both); } catch { }
        m_socket.Close();
    }

    void ReceiveLoop()
    {
        byte[] header = new byte[4];
        while (m_open)
        {
            if (!ReadExactly(header)) break;

            int size = BitConverter.ToInt32(header, 0);
            if (size <= 0 || size > MaxMessageSize) break;

            byte[] message = new byte[size];
            if (!ReadExactly(message)) break;

            m_inbox.Enqueue(message);
        }
        m_open = false;
    }

    bool ReadExactly(byte[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read;
            try { read = m_socket.Receive(buffer, total, buffer.Length - total, SocketFlags.None); }
            catch (SocketException) { return false; }
            catch (ObjectDisposedException) { return false; }

            if (read == 0) return false;
            total += read;
        }
        return true;
    }
}
