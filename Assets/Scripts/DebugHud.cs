using Unity.Netcode;
using UnityEngine;

/// <summary>
/// TYMCZASOWY interfejs (IMGUI) do testowania: menu hostuj/dołącz, lobby, podgląd tury i HP.
/// Umieść na tym samym obiekcie co ConnectionManager (przetrwa zmianę sceny).
/// Docelowe UI (Canvas) zrobi reszta zespołu, bazując na tych samych wywołaniach.
/// </summary>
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

        if (nm == null || cm == null) GUILayout.Label("Brak NetworkManager lub ConnectionManager w scenie.");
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

        GUILayout.Label("Gra online (Relay)");
        sessionName = GUILayout.TextField(sessionName, 24);
        if (GUILayout.Button("Hostuj grę")) _ = cm.HostAsync(sessionName);

        GUILayout.BeginHorizontal();
        joinCode = GUILayout.TextField(joinCode, 8, GUILayout.Width(140));
        if (GUILayout.Button("Dołącz kodem")) _ = cm.JoinByCodeAsync(joinCode);
        GUILayout.EndHorizontal();

        if (GUILayout.Button("Odśwież listę serwerów")) _ = cm.RefreshSessionsAsync();
        foreach (var s in cm.LastQuery)
        {
            string label = $"{s.Name}  ({s.MaxPlayers - s.AvailableSlots}/{s.MaxPlayers})";
            if (GUILayout.Button(label)) _ = cm.JoinByIdAsync(s.Id);
        }

        GUILayout.Space(10);
        GUILayout.Label("Bez internetu (po IP)");
        directIp = GUILayout.TextField(directIp, 40);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Host (IP)")) cm.HostDirect();
        if (GUILayout.Button("Dołącz (IP)")) cm.JoinDirect(directIp);
        GUILayout.EndHorizontal();

        GUI.enabled = true;
    }

    void DrawLobby(NetworkManager nm, ConnectionManager cm)
    {
        GUILayout.Label("LOBBY");
        if (!string.IsNullOrEmpty(cm.JoinCode)) GUILayout.Label($"Kod sesji: {cm.JoinCode}");
        GUILayout.Label($"Gracze: {nm.ConnectedClientsIds.Count}/2");

        if (nm.IsServer)
        {
            GUI.enabled = nm.ConnectedClientsIds.Count >= 2;
            if (GUILayout.Button("Start gry")) cm.StartGame();
            GUI.enabled = true;
        }
        else
        {
            GUILayout.Label("Czekamy, aż host rozpocznie grę...");
        }

        if (GUILayout.Button("Wyjdź")) _ = cm.LeaveAsync();
    }

    void DrawMatch(NetworkManager nm, GameManager gm)
    {
        int me = gm.LocalPlayerIndex;
        GUILayout.Label($"Jesteś: Gracz {me + 1}");
        GUILayout.Label($"Baza G1: {gm.BaseHpP1.Value}   Baza G2: {gm.BaseHpP2.Value}");
        GUILayout.Label($"Tura {gm.TurnNumber.Value}  |  rusza się: Gracz {gm.CurrentPlayer.Value + 1}  |  strzałów: {gm.ShotsLeft.Value}");

        switch (gm.State.Value)
        {
            case MatchState.WaitingForPlayers: GUILayout.Label("Czekamy na graczy..."); break;
            case MatchState.Aiming: GUILayout.Label(gm.IsLocalPlayersTurn ? "TWOJA TURA: przeciągnij swoją kulkę" : "Tura przeciwnika"); break;
            case MatchState.Simulating: GUILayout.Label("Kulki w ruchu..."); break;
            case MatchState.GameOver:
                int w = gm.Winner.Value;
                GUILayout.Label(w < 0 ? "KONIEC: remis" : $"KONIEC: wygrywa Gracz {w + 1}");
                if (nm.IsServer)
                {
                    if (GUILayout.Button("Restart")) gm.ServerRestart();
                    if (GUILayout.Button("Powrót do lobby")) gm.ServerReturnToLobby();
                }
                else
                {
                    GUILayout.Label("Host decyduje o rewanżu.");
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
