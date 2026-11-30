using System.Collections.Generic;
using System.IO;

public class NetGameState : NetObject
{
    public int round;
    public int winnerId = -1;
    public int kills;
    public int lastKillerId = -1;
    public int lastVictimId = -1;
    public List<int> points = new List<int>();

    public override void Write(BinaryWriter writer)
    {
        writer.Write(round);
        writer.Write(winnerId);
        writer.Write(kills);
        writer.Write(lastKillerId);
        writer.Write(lastVictimId);
        writer.Write(points.Count);
        foreach (int p in points) writer.Write(p);
    }

    public override void Read(BinaryReader reader)
    {
        round = reader.ReadInt32();
        winnerId = reader.ReadInt32();
        kills = reader.ReadInt32();
        lastKillerId = reader.ReadInt32();
        lastVictimId = reader.ReadInt32();
        int count = reader.ReadInt32();
        if (count < 0 || count > 64) throw new InvalidDataException("bad player count " + count);
        points.Clear();
        for (int i = 0; i < count; i++) points.Add(reader.ReadInt32());
    }

    public int PointsOf(int playerId)
    {
        if (playerId < 0 || playerId >= points.Count) return 0;
        return points[playerId];
    }
}
