using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

public class NetSim
{
    public float latency;
    public float jitter;
    public float dropChance;

    struct DelayedPacket { public float time; public byte[] data; public EndPoint to; }

    readonly Socket m_socket;
    readonly List<DelayedPacket> m_queue = new List<DelayedPacket>();

    public NetSim(Socket socket)
    {
        m_socket = socket;
        ReadCommandLine();
    }

    void ReadCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-latency") latency = ParseFloat(args[i + 1]);
            else if (args[i] == "-jitter") jitter = ParseFloat(args[i + 1]);
            else if (args[i] == "-loss") dropChance = ParseFloat(args[i + 1]);
        }
    }

    float ParseFloat(string text)
    {
        float value;
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return value;
    }

    public void Send(byte[] data, EndPoint to)
    {
        if (UnityEngine.Random.value < dropChance) return;

        float delay = latency + UnityEngine.Random.Range(-jitter, jitter);
        if (delay <= 0f && m_queue.Count == 0)
        {
            SendNow(data, to);
            return;
        }

        DelayedPacket packet = new DelayedPacket();
        packet.time = Time.time + delay;
        packet.data = data;
        packet.to = to;
        m_queue.Add(packet);
    }

    public void Update()
    {
        for (int i = 0; i < m_queue.Count; )
        {
            if (Time.time >= m_queue[i].time)
            {
                SendNow(m_queue[i].data, m_queue[i].to);
                m_queue.RemoveAt(i);
            }
            else i++;
        }
    }

    void SendNow(byte[] data, EndPoint to)
    {
        try
        {
            m_socket.SendTo(data, to);
            NetDebugOverlay.CountSent(data.Length);
        }
        catch (SocketException e) { Debug.LogWarning("[UDP] Send to " + to + " failed: " + e.SocketErrorCode); }
        catch (ObjectDisposedException) { }
    }
}
