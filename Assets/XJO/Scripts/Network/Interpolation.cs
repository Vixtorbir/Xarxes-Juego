using System;
using System.Collections.Generic;
using UnityEngine;

public class Interpolation
{
    public const int MaxStates = 20;                // 1 s at 20 ticks per second

    readonly List<(int tick, Vector3 position)> m_states = new List<(int, Vector3)>();     // oldest first

    public int Count { get { return m_states.Count; } }

    public void Add(int tick, Vector3 position)
    {
        if (m_states.Count > 0 && m_states[m_states.Count - 1].tick >= tick) return;
        m_states.Add((tick, position));
        if (m_states.Count > MaxStates) m_states.RemoveAt(0);
    }

    public void Clear()
    {
        m_states.Clear();
    }

    public Vector3 At(float tick)
    {
        if (tick <= m_states[0].tick) return m_states[0].position;
        for (int i = 1; i < m_states.Count; i++)
        {
            if (m_states[i].tick < tick) continue;
            var (aTick, a) = m_states[i - 1];
            var (bTick, b) = m_states[i];
            return Vector3.Lerp(a, b, (tick - aTick) / (bTick - aTick));
        }
        return m_states[m_states.Count - 1].position;   // nothing newer yet, hold
    }
}

public class RenderClock
{
    const float Delay = 2f;                         // ticks behind the newest state
    const float TickTime = 0.05f;                   // the host's send interval

    public float renderTick;
    public int newestTick;

    public float ShownTick { get { return Math.Min(renderTick, newestTick); } }

    public void Update(float deltaTime)
    {
        renderTick += deltaTime / TickTime;
    }

    public void OnPacket(int tick)
    {
        newestTick = tick;
        float target = tick - Delay;
        if (Math.Abs(renderTick - target) > Delay) renderTick = target;
    }
}
