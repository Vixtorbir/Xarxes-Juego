using System;

// The host's answer to Hello: who you are and which object is yours. The objects themselves
// come in the Replication packets
[Serializable]
public struct WelcomeDTO
{
    public int playerId;
    public int objectId;
}
