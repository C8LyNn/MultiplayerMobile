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

    public Task HostAsync(string sessionName)
    {
        return Run("Creating session...", async () =>
        {
            await EnsureServicesAsync();
            var options = new SessionOptions
            {
                Name = string.IsNullOrWhiteSpace(sessionName) ? "Core Clash" : sessionName,
                MaxPlayers = maxPlayers,
                IsPrivate = false
            }.WithRelayNetwork();

            CurrentSession = await MultiplayerService.Instance.CreateSessionAsync(options);
            Status = $"Session created. Code: {CurrentSession.Code}";
        });
    }

    public Task JoinByCodeAsync(string code)
    {
        return Run("Joining by code...", async () =>
        {
            await EnsureServicesAsync();
            CurrentSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant());
            Status = "Joined the session.";
        });
    }

    public Task JoinByIdAsync(string sessionId)
    {
        return Run("Joining...", async () =>
        {
            await EnsureServicesAsync();
            CurrentSession = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId);
            Status = "Joined the session.";
        });
    }

    public Task RefreshSessionsAsync()
    {
        return Run("Searching for servers...", async () =>
        {
            await EnsureServicesAsync();
            QuerySessionsResults results = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions());
            LastQuery = new List<ISessionInfo>(results.Sessions);
            Status = LastQuery.Count == 0 ? "No sessions available." : $"Sessions found: {LastQuery.Count}";
        });
    }

    public void HostDirect()
    {
        var utp = NetworkManager.Singleton.GetComponent<UnityTransport>();
        utp.SetConnectionData("127.0.0.1", directPort, "0.0.0.0");
        Status = NetworkManager.Singleton.StartHost() ? "Host (IP) started." : "Failed to start host.";
    }

    public void JoinDirect(string ip)
    {
        var utp = NetworkManager.Singleton.GetComponent<UnityTransport>();
        utp.SetConnectionData(ip.Trim(), directPort);
        Status = NetworkManager.Singleton.StartClient() ? "Connecting..." : "Failed to start client.";
    }

    public void StartGame()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;

        if (nm.ConnectedClientsIds.Count < 2)
        {
            Status = "Waiting for the second player.";
            return;
        }
        nm.SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single);
    }

    public async Task LeaveAsync()
    {
        try
        {
            if (CurrentSession != null) await CurrentSession.LeaveAsync();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Error while leaving the session: {e.Message}");
        }

        CurrentSession = null;
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            NetworkManager.Singleton.Shutdown();

        Status = "";
    }

    static async Task EnsureServicesAsync()
    {
        if (UnityServices.State == ServicesInitializationState.Uninitialized)
        {
            var options = new InitializationOptions();
#if UNITY_EDITOR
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
            Status = $"Error: {e.Message}";
            Debug.LogException(e);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
