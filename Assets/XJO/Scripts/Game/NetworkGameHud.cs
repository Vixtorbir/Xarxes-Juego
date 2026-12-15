using System.Collections.Generic;
using TMPro;
using UnityEngine;

public partial class NetworkGame
{
    const float HealthBarGap = 6f;

    const float RefAspect = 16f / 9f;
    const float RefFov = 60f;

    const float CameraSmoothing = 10f;
    static readonly Vector3 CameraOffset = new Vector3(0f, 16f, -13f);    // above and behind your player

    const int MaxChatLines = 6;
    const int MaxChatLength = 80;
    const float ChatLineTime = 8f;
    const float ChatBottom = 70f;
    const float ChatLineHeight = 24f;

    int m_lastKillerId = -1;
    int m_lastVictimId = -1;
    float m_killMessageUntil;

    readonly List<(string line, float until)> m_chat = new List<(string, float)>();
    bool m_chatOpen;
    string m_chatInput = "";

    void OnGUI()
    {
        if (m_names == null) return;

        Event e = Event.current;
        if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
        {
            if (m_chatOpen) SendChat();
            m_chatOpen = !m_chatOpen;
            e.Use();
        }
        else if (m_chatOpen && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            m_chatOpen = false;
            e.Use();
        }

        GUIStyle style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleLeft };
        float y = Screen.height - ChatBottom;
        for (int i = m_chat.Count - 1; i >= 0; i--)
        {
            if (!m_chatOpen && Time.time > m_chat[i].until) continue;
            y -= ChatLineHeight;
            float width = style.CalcSize(new GUIContent(m_chat[i].line)).x;
            GUI.Label(new Rect(10, y, width, ChatLineHeight - 2), m_chat[i].line, style);
        }

        if (m_chatOpen)
        {
            GUI.SetNextControlName("Chat");
            m_chatInput = GUI.TextField(new Rect(10, Screen.height - ChatBottom + 2, 420, ChatLineHeight), m_chatInput, MaxChatLength);
            GUI.FocusControl("Chat");
        }

        if (e.type == EventType.Repaint) DrawCrosshair(e.mousePosition);
    }

    void DrawCrosshair(Vector2 p)
    {
        DrawCross(p, 4f, 11f, 3f, Color.black);     // a dark outline, seen on the light floor
        DrawCross(p, 2f, 9f, 4f, Color.white);
        GUI.color = Color.white;
    }

    void DrawCross(Vector2 p, float thickness, float length, float gap, Color color)
    {
        GUI.color = color;
        float half = thickness * 0.5f;
        GUI.DrawTexture(new Rect(p.x - gap - length, p.y - half, length, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(p.x + gap, p.y - half, length, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(p.x - half, p.y - gap - length, thickness, length), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(p.x - half, p.y + gap, thickness, length), Texture2D.whiteTexture);
    }

    void SendChat()
    {
        string text = m_chatInput.Trim();
        m_chatInput = "";
        if (text == "") return;

        if (m_server != null) OnChatRequest(m_localId, text);
        else m_client.SendChat(text);
    }

    void AddChatLine(string line)
    {
        m_chat.Add((line, Time.time + ChatLineTime));
        if (m_chat.Count > MaxChatLines) m_chat.RemoveAt(0);
    }

    void ShowPlayerLabel(int id, bool show)
    {
        nameLabels[id].gameObject.SetActive(show);
        healthBars[id].gameObject.SetActive(show);
    }

    void FollowCamera()
    {
        if (!m_players.ContainsKey(m_localId)) return;

        Transform cam = Camera.main.transform;
        Vector3 target = m_players[m_localId].transform.position + CameraOffset;
        if (Vector3.Distance(cam.position, target) > 15f) cam.position = target;     // the start or a respawn
        else cam.position = Vector3.Lerp(cam.position, target, CameraSmoothing * Time.deltaTime);
        cam.rotation = Quaternion.LookRotation(-CameraOffset);
    }

    void LateUpdate()
    {
        FollowCamera();
        foreach (int id in m_players.Keys)
        {
            NetPlayer player = m_players[id];
            Transform label = nameLabels[id];
            HealthBar bar = healthBars[id];
            TMP_Text labelText = label.GetComponentInChildren<TMP_Text>();

            Vector3 screen = Camera.main.WorldToScreenPoint(player.transform.position + Vector3.up * 1.4f);
            label.gameObject.SetActive(screen.z > 0f);
            label.position = new Vector3(screen.x, screen.y, 0f);
            bar.gameObject.SetActive(screen.z > 0f);
            float labelHeight = ((RectTransform)label).rect.height;
            bar.transform.position = label.position + Vector3.up * (labelHeight + HealthBarGap) * label.lossyScale.y;

            labelText.text = m_names[id];
            if (player.isLocal) labelText.text += " (you)";
            bar.Show(player.health, maxHealth);
        }
        ShowObjectsInOverlay();
    }

    void ShowObjectsInOverlay()
    {
        NetDebugOverlay.NetworkedObjects = m_linking.Count;
        foreach (NetPlayer player in m_players.Values)
        {
            Vector3 p = player.transform.position;
            NetDebugOverlay.Label(player.gameObject, "id " + player.id);
            NetDebugOverlay.SetLine("Object " + player.id, "player " + player.playerId + " " + m_names[player.playerId] +
                ", HP " + player.health + " (" + p.x.ToString("0.0") + ", " + p.z.ToString("0.0") + ")");
        }
        foreach (NetBullet bullet in m_bullets) NetDebugOverlay.Label(bullet.gameObject, bullet.id.ToString());
        foreach (NetPickup pickup in m_pickups) NetDebugOverlay.Label(pickup.gameObject, pickup.id.ToString());

        if (m_client != null && m_predicted != null)
            NetDebugOverlay.SetLine("Prediction", (prediction ? "on" : "off") + ", reconciliation " + (reconciliation ? "on" : "off") +
                ", " + m_predicted.Pending + " inputs pending, " + m_predicted.corrections + " corrections");
        if (m_server != null) NetDebugOverlay.SetLine("Lag compensation", lagCompensation ? "on" : "off");
        if (m_client != null)
            NetDebugOverlay.SetLine("Interpolation", (interpolation ? "on" : "off") + ", drawing " +
                (m_clock.newestTick - m_clock.ShownTick).ToString("0.0") + " ticks behind the newest state");
    }

    void FitCamera()
    {
        Camera cam = Camera.main;
        float aspect = (float)Screen.width / Screen.height;

        if (aspect >= RefAspect)
        {
            cam.fieldOfView = RefFov;
            return;
        }

        float halfWidth = Mathf.Tan(RefFov * 0.5f * Mathf.Deg2Rad) * RefAspect;
        cam.fieldOfView = 2f * Mathf.Atan(halfWidth / aspect) * Mathf.Rad2Deg;
    }

    void UpdateHud()
    {
        if (m_state == null)
        {
            scoreText.text = "Waiting for the host...";
            winPanel.SetActive(false);
            return;
        }

        bool showKill = Time.time < m_killMessageUntil && IsPlayer(m_lastKillerId) && IsPlayer(m_lastVictimId);
        if (showKill) goalText.text = m_names[m_lastKillerId] + " got " + m_names[m_lastVictimId];
        else goalText.text = "First to " + pointsToWin + " points wins";

        string score = "Round " + (m_state.round + 1) + "      ";
        foreach (int id in m_players.Keys) score += m_names[id] + ": " + m_state.PointsOf(id) + "    ";
        scoreText.text = score;

        bool won = IsPlayer(m_state.winnerId);
        winPanel.SetActive(won);
        if (won) winText.text = m_names[m_state.winnerId] + " wins!";
    }

    void ShowKill(int killerId, int victimId)
    {
        m_lastKillerId = killerId;
        m_lastVictimId = victimId;
        m_killMessageUntil = Time.time + killMessageTime;
    }

    bool IsPlayer(int playerId)
    {
        return playerId >= 0 && playerId < m_names.Count;
    }
}
