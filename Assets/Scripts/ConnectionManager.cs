using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Hostowanie i dołączanie do gry. Umieść na obiekcie w scenie menu (razem z DebugHud),
/// obok obiektu z NetworkManager. Obiekt przetrwa zmianę sceny.
///
/// Ścieżka internetowa: Multiplayer Services SDK (sesja + Relay). SDK samo uruchamia
///   NetworkManager jako host/klient, więc NIE wołasz StartHost()/StartClient().
/// Ścieżka awaryjna: bezpośrednio po IP (LAN, uczelnia bez dostępu do internetu).
///   Używaj jednej ścieżki na uruchomienie (po próbie Relay zrestartuj Play, zanim spróbujesz po IP).
/// </summary>
public class ConnectionManager : MonoBehaviour
{
    public static ConnectionManager Instance { get; private set; }

    [SerializeField] string gameSceneName = "Game";
    [SerializeField] int maxPlayers = 2;
    [SerializeField] ushort directPort = 7777;

    public ISession CurrentSession { get; private set; }
    public string JoinCode => CurrentSession != null ? CurrentSession.Code : null;
    public string Status { get; private set; } = "";
    public bool IsBusy { get; private set; }
    public List<ISessionInfo> LastQuery { get; private set; } = new List<ISessionInfo>();

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // ------------------------------------------------------------------ internet (sesje + Relay)

    public Task HostAsync(string sessionName)
    {
        return Run("Tworzenie sesji...", async () =>
        {
            await EnsureServicesAsync();
            var options = new SessionOptions
            {
                Name = string.IsNullOrWhiteSpace(sessionName) ? "Core Clash" : sessionName,
                MaxPlayers = maxPlayers,
                IsPrivate = false          // false = widoczna na liście serwerów
            }.WithRelayNetwork();

            CurrentSession = await MultiplayerService.Instance.CreateSessionAsync(options);
            Status = $"Sesja utworzona. Kod: {CurrentSession.Code}";
        });
    }

    public Task JoinByCodeAsync(string code)
    {
        return Run("Dołączanie kodem...", async () =>
        {
            await EnsureServicesAsync();
            CurrentSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant());
            Status = "Dołączono do sesji.";
        });
    }

    public Task JoinByIdAsync(string sessionId)
    {
        return Run("Dołączanie...", async () =>
        {
            await EnsureServicesAsync();
            CurrentSession = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId);
            Status = "Dołączono do sesji.";
        });
    }

    /// <summary>Wyszukiwarka serwerów: publiczne, niepełne sesje.</summary>
    public Task RefreshSessionsAsync()
    {
        return Run("Szukanie serwerów...", async () =>
        {
            await EnsureServicesAsync();
            QuerySessionsResults results = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions());
            LastQuery = new List<ISessionInfo>(results.Sessions);
            Status = LastQuery.Count == 0 ? "Brak dostępnych sesji." : $"Znaleziono sesji: {LastQuery.Count}";
        });
    }

    // ------------------------------------------------------------------ bezpośrednio po IP

    public void HostDirect()
    {
        var utp = NetworkManager.Singleton.GetComponent<UnityTransport>();
        utp.SetConnectionData("127.0.0.1", directPort, "0.0.0.0");   // nasłuch na wszystkich interfejsach
        Status = NetworkManager.Singleton.StartHost() ? "Host (IP) uruchomiony." : "Nie udało się uruchomić hosta.";
    }

    public void JoinDirect(string ip)
    {
        var utp = NetworkManager.Singleton.GetComponent<UnityTransport>();
        utp.SetConnectionData(ip.Trim(), directPort);
        Status = NetworkManager.Singleton.StartClient() ? "Łączenie..." : "Nie udało się uruchomić klienta.";
    }

    // ------------------------------------------------------------------ start gry / wyjście

    /// <summary>Host: przenosi wszystkich graczy na scenę gry (wymaga 2 podłączonych graczy).</summary>
    public void StartGame()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;

        if (nm.ConnectedClientsIds.Count < 2)
        {
            Status = "Czekamy na drugiego gracza.";
            return;
        }
        nm.SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single);
    }

    /// <summary>Wychodzi z sesji i zamyka połączenie. Potem załaduj scenę menu zwykłym SceneManager.LoadScene.</summary>
    public async Task LeaveAsync()
    {
        try
        {
            if (CurrentSession != null) await CurrentSession.LeaveAsync();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Błąd przy wychodzeniu z sesji: {e.Message}");
        }

        CurrentSession = null;
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            NetworkManager.Singleton.Shutdown();

        Status = "";
    }

    // ------------------------------------------------------------------ narzędzia

    static async Task EnsureServicesAsync()
    {
        if (UnityServices.State == ServicesInitializationState.Uninitialized)
        {
            var options = new InitializationOptions();
#if UNITY_EDITOR
            // Multiplayer Play Mode: każdy edytor (gracz wirtualny) potrzebuje własnej tożsamości.
            options.SetProfile(Guid.NewGuid().ToString("N").Substring(0, 12));
#endif
            await UnityServices.InitializeAsync(options);
        }

        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    async Task Run(string busyText, Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        Status = busyText;
        try
        {
            await action();
        }
        catch (Exception e)
        {
            Status = $"Błąd: {e.Message}";
            Debug.LogException(e);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
