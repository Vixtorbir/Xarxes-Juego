using System;
using System.Collections.Generic;

[Serializable]
public struct ScoreDTO
{
    public int round;
    public int winnerId;
    public List<int> points;
    public List<int> deaths;
}
