using System;
using System.Collections.Generic;
using UnityEngine;

public class Interpolation
{
    public const int MaxStates = 20;                // 1 s at 20 ticks per second

    readonly List<(int tick, Vector3 position, float rotation)> m_states = new List<(int, Vector3, float)>();     // oldest first

    public int Count { get { return m_states.Count; } }

    public void Add(int tick, Vector3 position, float rotation)
    {
        if (m_states.Count > 0 && m_states[m_states.Count - 1].tick >= tick) return;
        m_states.Add((tick, position, rotation));
        if (m_states.Count > MaxStates) m_states.RemoveAt(0);
    }

    public void Clear()
    {
        m_states.Clear();
    }

    public Vector3 At(float tick)
    {
        int a, b;
        float t = Find(tick, out a, out b);
        return Vector3.Lerp(m_states[a].position, m_states[b].position, t);
    }

    public float RotationAt(float tick)
    {
        int a, b;
        float t = Find(tick, out a, out b);
        return Mathf.LerpAngle(m_states[a].rotation, m_states[b].rotation, t);
    }

    // the two states around the tick, and how far from the first to the second
    float Find(float tick, out int a, out int b)
    {
        a = 0;
        b = 0;
        if (tick <= m_states[0].tick) return 0f;
        for (int i = 1; i < m_states.Count; i++)
        {
            if (m_states[i].tick < tick) continue;
            a = i - 1;
            b = i;
            return (tick - m_states[a].tick) / (m_states[b].tick - m_states[a].tick);
        }
        a = m_states.Count - 1;                     // nothing newer yet, hold
        b = a;
        return 0f;
    }
}

public class RenderClock
{
    const float Delay = 2f;                         // ticks behind the newest state

    public float renderTick;
    public int newestTick;

    public float ShownTick { get { return Math.Min(renderTick, newestTick); } }

    public void Update(float deltaTime)
    {
        renderTick += deltaTime / Movement.Tick;
    }

    public void OnPacket(int tick)
    {
        newestTick = tick;
        float target = tick - Delay;
        if (Math.Abs(renderTick - target) > Delay) renderTick = target;
    }
}
