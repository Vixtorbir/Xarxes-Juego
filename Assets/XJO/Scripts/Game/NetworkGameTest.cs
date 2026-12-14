using System;
using System.Collections.Generic;
using UnityEngine;

// Test mode, from the command line. -bot: the local player moves and shoots by itself.
// -testtime 60: write the numbers to the log and quit after 60 s.
// -noprediction -noreconciliation -nointerpolation -nolagcomp: start with that technique off.
public partial class NetworkGame
{
    const float BotAimRange = 6f;
    const float TestLogInterval = 10f;
    const float MaxReaction = 2f;

    bool m_bot;
    float m_testTime;
    float m_testStart;
    float m_nextTestLog;
    System.Random m_botRandom;
    Vector3 m_botDirection;
    float m_botNextTurn;

    // your own player: from the first input after a stop to the first frame it moves on screen
    bool m_botStopped = true;
    float m_reactionStart = -1f;
    Vector3 m_reactionFrom;
    float m_reactionSum;
    int m_reactions;

    // the other players, as drawn
    readonly Dictionary<int, Vector3> m_lastDrawn = new Dictionary<int, Vector3>();
    readonly Dictionary<int, Vector3> m_drawnVelocity = new Dictionary<int, Vector3>();
    int m_movingFrames;
    int m_unevenFrames;

    // shots
    int m_shotsFired;
    readonly Dictionary<int, int> m_shotsAccepted = new Dictionary<int, int>();
    readonly Dictionary<int, int> m_hitsBy = new Dictionary<int, int>();

    void ReadTestOptions()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-bot") m_bot = true;
            else if (args[i] == "-testtime" && i + 1 < args.Length) float.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out m_testTime);
            else if (args[i] == "-noprediction") prediction = false;
            else if (args[i] == "-noreconciliation") reconciliation = false;
            else if (args[i] == "-nointerpolation") interpolation = false;
            else if (args[i] == "-nolagcomp") lagCompensation = false;
        }
        if (!m_bot) return;

        Application.targetFrameRate = 60;
        m_botRandom = new System.Random(1000 + m_localId);
        m_testStart = Time.time;
        m_nextTestLog = Time.time + TestLogInterval;
    }

    Vector3 BotDirection()
    {
        Vector3 position = m_predicted != null ? m_predicted.position : Vector3.zero;
        if (Time.time >= m_botNextTurn)
        {
            m_botNextTurn = Time.time + 0.5f + (float)m_botRandom.NextDouble() * 1.5f;
            if (m_botRandom.NextDouble() < 0.25) m_botDirection = Vector3.zero;
            else m_botDirection = Quaternion.Euler(0f, (float)m_botRandom.NextDouble() * 360f, 0f) * Vector3.forward;
        }

        float edge = Movement.ArenaSize - 1f;               // near a wall, head back to the middle
        if ((position.x > edge && m_botDirection.x > 0f) || (position.x < -edge && m_botDirection.x < 0f) ||
            (position.z > edge && m_botDirection.z > 0f) || (position.z < -edge && m_botDirection.z < 0f))
        {
            m_botDirection = new Vector3(-position.x, 0f, -position.z).normalized;
        }
        return m_botDirection;
    }

    void OnBotInput(Vector3 direction)
    {
        bool stopped = direction == Vector3.zero;
        if (m_botStopped && !stopped && m_players.ContainsKey(m_localId))
        {
            m_reactionStart = Time.time;
            m_reactionFrom = m_players[m_localId].transform.position;
        }
        m_botStopped = stopped;
    }

    bool BotWantsToShoot(NetPlayer me, ref Vector3 direction)
    {
        if (m_server != null || Time.time < m_nextShot) return false;      // only the clients shoot, the host has no latency

        NetPlayer target = null;
        float best = BotAimRange;
        foreach (NetPlayer player in m_players.Values)
        {
            if (player.isLocal) continue;
            float distance = Vector3.Distance(player.transform.position, me.transform.position);
            if (distance < best) { best = distance; target = player; }
        }
        if (target == null) return false;

        // aim where the bullet meets the target as this screen draws it: a shot that looks right
        Vector3 relative = target.transform.position - me.transform.position;
        relative.y = 0f;
        Vector3 velocity = m_drawnVelocity.ContainsKey(target.playerId) ? m_drawnVelocity[target.playerId] : Vector3.zero;
        velocity.y = 0f;
        float a = Vector3.Dot(velocity, velocity) - bulletSpeed * bulletSpeed;
        float b = 2f * Vector3.Dot(relative, velocity);
        float c = Vector3.Dot(relative, relative);
        float t = (-b - Mathf.Sqrt(b * b - 4f * a * c)) / (2f * a);
        Vector3 aim = relative + velocity * Mathf.Max(t, 0f);
        if (aim == Vector3.zero) return false;

        direction = aim.normalized;
        m_rotationY = Quaternion.LookRotation(direction).eulerAngles.y;
        m_shotsFired++;
        return true;
    }

    void CountShot(int shooterId, bool hit)
    {
        Dictionary<int, int> counter = hit ? m_hitsBy : m_shotsAccepted;
        counter[shooterId] = (counter.ContainsKey(shooterId) ? counter[shooterId] : 0) + 1;
    }

    void UpdateTest(NetPlayer me)
    {
        if (!m_bot) return;

        if (me != null && m_reactionStart >= 0f && Vector3.Distance(me.transform.position, m_reactionFrom) > 0.001f)
        {
            float reaction = Time.time - m_reactionStart;
            if (reaction < MaxReaction) { m_reactionSum += reaction; m_reactions++; }
            m_reactionStart = -1f;
        }

        float dt = Time.deltaTime;
        foreach (NetPlayer player in m_players.Values)
        {
            if (player.isLocal) continue;
            Vector3 p = player.transform.position;
            if (m_lastDrawn.ContainsKey(player.playerId) && dt > 0f)
            {
                float step = Vector3.Distance(p, m_lastDrawn[player.playerId]);
                if (step < 4f)                              // a respawn teleports, not counted
                {
                    m_drawnVelocity[player.playerId] = (p - m_lastDrawn[player.playerId]) / dt;
                    float speed = step / dt;
                    bool frozen = step < 0.0001f && Vector3.Distance(p, player.networkPosition) > 0.3f;
                    bool moving = speed > 0.1f;
                    if (moving || frozen)
                    {
                        m_movingFrames++;
                        if (frozen || Mathf.Abs(speed - Movement.Speed) > Movement.Speed * 0.5f) m_unevenFrames++;
                    }
                }
            }
            m_lastDrawn[player.playerId] = p;
        }

        bool done = m_testTime > 0f && Time.time - m_testStart >= m_testTime;
        if (Time.time >= m_nextTestLog || done)
        {
            m_nextTestLog = Time.time + TestLogInterval;
            Debug.Log(TestLine());
        }
        if (done) Application.Quit();
    }

    string TestLine()
    {
        float seconds = Time.time - m_testStart;
        if (m_server != null)
        {
            string line = "[TEST] host t=" + seconds.ToString("0") + " ticks/s=" + (m_tick / Mathf.Max(seconds, 1f)).ToString("0.0") + " fps=" + (Time.frameCount / Time.time).ToString("0") + " lagcomp=" + lagCompensation;
            foreach (ClientProxy client in m_server.Clients)
            {
                int shots = m_shotsAccepted.ContainsKey(client.playerId) ? m_shotsAccepted[client.playerId] : 0;
                int hits = m_hitsBy.ContainsKey(client.playerId) ? m_hitsBy[client.playerId] : 0;
                line += " | player " + client.playerId + " rtt=" + Mathf.RoundToInt(client.delivery.rtt * 1000f) +
                    " loss=" + Mathf.RoundToInt(client.delivery.Loss * 100f) + " shots=" + shots + " hits=" + hits;
            }
            return line;
        }

        DeliveryNotificationManager delivery = m_client.Delivery;
        return "[TEST] client " + m_localId + " t=" + seconds.ToString("0") +
            " prediction=" + prediction + " reconciliation=" + reconciliation + " interpolation=" + interpolation +
            " rtt=" + Mathf.RoundToInt(delivery.rtt * 1000f) + " loss=" + Mathf.RoundToInt(delivery.Loss * 100f) +
            " reaction=" + (m_reactions > 0 ? Mathf.RoundToInt(m_reactionSum / m_reactions * 1000f) : -1) + "ms(" + m_reactions + ")" +
            " corrections=" + (m_predicted != null ? m_predicted.corrections : 0) +
            " biggest=" + (m_predicted != null ? m_predicted.biggestCorrection : 0f).ToString("0.00") +
            " behind=" + (m_clock.newestTick - m_clock.ShownTick).ToString("0.0") +
            " uneven=" + (m_movingFrames > 0 ? 100f * m_unevenFrames / m_movingFrames : 0f).ToString("0.0") + "%(" + m_movingFrames + ")" +
            " fired=" + m_shotsFired + " fps=" + (Time.frameCount / Time.time).ToString("0");
    }
}
