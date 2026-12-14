using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class DeliveryNotificationManager
{
    public float timeout = 0.5f;
    public float rtt;
    public int dispatched, delivered, dropped;
    public Action<int> onDeliverySuccess, onDeliveryFailure;

    int m_nextOutgoingSequence;
    int m_nextExpectedSequence;
    readonly List<(int sequence, float timeDispatched)> m_inFlight = new List<(int, float)>();     // oldest first
    readonly List<AckRange> m_pendingAcks = new List<AckRange>();

    public float Loss { get { return dropped + delivered == 0 ? 0f : dropped / (float)(dropped + delivered); } }

    public int WriteSequenceNumber(BinaryWriter writer)
    {
        int sequence = m_nextOutgoingSequence++;
        writer.Write(sequence);
        dispatched++;
        m_inFlight.Add((sequence, Time.time));
        return sequence;
    }

    public void WritePendingAcks(BinaryWriter writer)
    {
        bool hasAcks = m_pendingAcks.Count > 0;
        writer.Write(hasAcks);
        if (hasAcks)
        {
            m_pendingAcks[0].Write(writer);
            m_pendingAcks.RemoveAt(0);
        }
    }

    public bool ProcessSequenceNumber(BinaryReader reader)
    {
        int sequence = reader.ReadInt32();
        if (sequence < m_nextExpectedSequence) return false;       // old packet, drop it
        m_nextExpectedSequence = sequence + 1;
        AddPendingAck(sequence);
        return true;
    }

    void AddPendingAck(int sequence)
    {
        if (m_pendingAcks.Count == 0 || !m_pendingAcks[m_pendingAcks.Count - 1].ExtendIfShould(sequence))
            m_pendingAcks.Add(new AckRange(sequence));
    }

    public void ProcessAcks(BinaryReader reader)
    {
        if (!reader.ReadBoolean()) return;
        int nextAcked = reader.ReadInt32();
        int onePastAcked = nextAcked + reader.ReadByte();

        while (nextAcked < onePastAcked && m_inFlight.Count > 0)
        {
            var packet = m_inFlight[0];
            if (packet.sequence < nextAcked)
            {
                m_inFlight.RemoveAt(0);
                Failure(packet.sequence);
            }
            else if (packet.sequence == nextAcked)
            {
                m_inFlight.RemoveAt(0);
                Success(packet.sequence, packet.timeDispatched);
                nextAcked++;
            }
            else nextAcked = packet.sequence;                       // already timed out
        }
    }

    public void ProcessTimedOutPackets()
    {
        while (m_inFlight.Count > 0 && Time.time - m_inFlight[0].timeDispatched > timeout)
        {
            int sequence = m_inFlight[0].sequence;
            m_inFlight.RemoveAt(0);
            Failure(sequence);
        }
    }

    void Success(int sequence, float timeDispatched)
    {
        delivered++;
        rtt += (Time.time - timeDispatched - rtt) * 0.1f;
        onDeliverySuccess?.Invoke(sequence);
    }

    void Failure(int sequence)
    {
        dropped++;
        onDeliveryFailure?.Invoke(sequence);
    }
}

public class AckRange
{
    public int start;
    public byte count = 1;

    public AckRange(int sequence) { start = sequence; }

    public bool ExtendIfShould(int sequence)
    {
        if (sequence != start + count || count == 255) return false;
        count++;
        return true;
    }

    public void Write(BinaryWriter writer)
    {
        writer.Write(start);
        writer.Write(count);
    }
}
