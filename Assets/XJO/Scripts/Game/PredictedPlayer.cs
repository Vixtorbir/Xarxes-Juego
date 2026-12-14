using System.Collections.Generic;
using UnityEngine;

public class PredictedPlayer
{
    public Vector3 position;
    public Vector3 previousPosition;                // where it was the tick before, to draw between the two
    public int corrections;                         // wrong predictions, not counting respawns
    public float biggestCorrection;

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

        float distance = Vector3.Distance(before, position);
        if (distance >= 4f) return;                 // a respawn, not a wrong prediction
        if (distance > 0.01f) corrections++;
        biggestCorrection = Mathf.Max(biggestCorrection, distance);
    }
}
