using Unity.Netcode;
using UnityEngine;

public class DebugHud : MonoBehaviour
{
    [SerializeField] float uiScale = 1.5f;
    [SerializeField] bool showBallHp = true;

    string sessionName = "Core Clash";
    string joinCode = "";
    string directIp = "127.0.0.1";

    void OnGUI()
    {
        DrawBallHp();

        GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f));
        GUILayout.BeginArea(new Rect(10, 10, Screen.width / uiScale - 20, Screen.height / uiScale - 20));

        NetworkManager nm = NetworkManager.Singleton;
        ConnectionManager cm = ConnectionManager.Instance;

        if (nm == null || cm == null) GUILayout.Label("NetworkManager or ConnectionManager missing in the scene.");
        else if (!nm.IsListening) DrawMenu(cm);
        else if (GameManager.Instance == null) DrawLobby(nm, cm);
        else DrawMatch(nm, GameManager.Instance);

        if (cm != null && !string.IsNullOrEmpty(cm.Status)) GUILayout.Label(cm.Status);

        GUILayout.EndArea();
    }

    void DrawMenu(ConnectionManager cm)
    {
        GUILayout.Label("CORE CLASH");
        GUI.enabled = !cm.IsBusy;

        GUILayout.Label("Online game (Relay)");
        sessionName = GUILayout.TextField(sessionName, 24);
        if (GUILayout.Button("Host game")) _ = cm.HostAsync(sessionName);

        GUILayout.BeginHorizontal();
        joinCode = GUILayout.TextField(joinCode, 8, GUILayout.Width(140));
        if (GUILayout.Button("Join by code")) _ = cm.JoinByCodeAsync(joinCode);
        GUILayout.EndHorizontal();

        if (GUILayout.Button("Refresh server list")) _ = cm.RefreshSessionsAsync();
        foreach (var s in cm.LastQuery)
        {
            string label = $"{s.Name}  ({s.MaxPlayers - s.AvailableSlots}/{s.MaxPlayers})";
            if (GUILayout.Button(label)) _ = cm.JoinByIdAsync(s.Id);
        }

        GUILayout.Space(10);
        GUILayout.Label("Offline (by IP)");
        directIp = GUILayout.TextField(directIp, 40);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Host (IP)")) cm.HostDirect();
        if (GUILayout.Button("Join (IP)")) cm.JoinDirect(directIp);
        GUILayout.EndHorizontal();

        GUI.enabled = true;
    }

    void DrawLobby(NetworkManager nm, ConnectionManager cm)
    {
        GUILayout.Label("LOBBY");
        if (!string.IsNullOrEmpty(cm.JoinCode)) GUILayout.Label($"Session code: {cm.JoinCode}");
        GUILayout.Label($"Players: {nm.ConnectedClientsIds.Count}/2");

        if (nm.IsServer)
        {
            GUI.enabled = nm.ConnectedClientsIds.Count >= 2;
            if (GUILayout.Button("Start game")) cm.StartGame();
            GUI.enabled = true;
        }
        else
        {
            GUILayout.Label("Waiting for the host to start the game...");
        }

        if (GUILayout.Button("Leave")) _ = cm.LeaveAsync();
    }

    void DrawMatch(NetworkManager nm, GameManager gm)
    {
        int me = gm.LocalPlayerIndex;
        GUILayout.Label($"You are: Player {me + 1}");
        GUILayout.Label($"Base P1: {gm.BaseHpP1.Value}   Base P2: {gm.BaseHpP2.Value}");
        GUILayout.Label($"Turn {gm.TurnNumber.Value}  |  moving: Player {gm.CurrentPlayer.Value + 1}  |  shots: {gm.ShotsLeft.Value}");

        switch (gm.State.Value)
        {
            case MatchState.WaitingForPlayers: GUILayout.Label("Waiting for players..."); break;
            case MatchState.Aiming: GUILayout.Label(gm.IsLocalPlayersTurn ? "YOUR TURN: drag your ball" : "Opponent's turn"); break;
            case MatchState.Simulating: GUILayout.Label("Balls in motion..."); break;
            case MatchState.GameOver:
                int w = gm.Winner.Value;
                GUILayout.Label(w < 0 ? "GAME OVER: draw" : $"GAME OVER: Player {w + 1} wins");
                if (nm.IsServer)
                {
                    if (GUILayout.Button("Restart")) gm.ServerRestart();
                    if (GUILayout.Button("Back to lobby")) gm.ServerReturnToLobby();
                }
                else
                {
                    GUILayout.Label("The host decides on a rematch.");
                }
                break;
        }
    }

    void DrawBallHp()
    {
        if (!showBallHp || Camera.main == null) return;

        GUI.matrix = Matrix4x4.identity;
        foreach (Ball b in Ball.All)
        {
            if (b == null) continue;
            Vector3 sp = Camera.main.WorldToScreenPoint(b.transform.position);
            if (sp.z < 0f) continue;
            GUI.Label(new Rect(sp.x - 20f, Screen.height - sp.y - 34f, 60f, 22f), b.Hp.Value.ToString());
        }
    }
}
