using System.Collections.Generic;
using UnityEngine;

public class PredictedPlayer
{
    public Vector3 position;
    public Vector3 previousPosition;                // where it was the tick before, to draw between the two
    public int corrections;

    readonly List<PlayerInput> m_pending = new List<PlayerInput>();     // sent, not applied by the server yet

    public PredictedPlayer(Vector3 start)
    {
        position = start;
        previousPosition = start;
    }

    public int Pending { get { return m_pending.Count; } }

    public void Predict(PlayerInput input)
    {
        m_pending.Add(input);
        previousPosition = position;
        position = Movement.Move(position, input);
    }

    public void Reconcile(Vector3 serverPosition, int lastInput, bool replay)
    {
        Vector3 before = position;
        m_pending.RemoveAll(i => i.number <= lastInput);
        position = serverPosition;
        if (replay)
            foreach (PlayerInput input in m_pending) position = Movement.Move(position, input);

        if (Vector3.Distance(before, position) > 0.01f) corrections++;
    }
}
