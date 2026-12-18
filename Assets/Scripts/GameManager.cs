using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum MatchState
{
    WaitingForPlayers,
    Aiming,
    Simulating,
    GameOver
}

public class GameManager : NetworkBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Match rules")]
    [SerializeField] int startingBaseHp = 20;
    [SerializeField] int maxTurns = 50;
    [Tooltip("How many shots a player has per turn.")]
    [SerializeField] int shotsPerTurn = 1;
    [Tooltip("How much base HP the opponent loses for each of your balls in their zone (at the end of your turn).")]
    [SerializeField] int zoneDamagePerBall = 1;
    [Tooltip("How many balls (from the deck, in order) a player gets at the start of the match.")]
    [SerializeField] int startingBalls = 0;
    [Tooltip("How many new balls appear at the start of EACH player turn (keeps the game flowing).")]
    [SerializeField] int ballsPerTurn = 1;
    [Tooltip("Maximum number of living balls per player.")]
    [SerializeField] int maxBallsPerPlayer = 10;
    [Tooltip("A spawn point is free if no ball is closer than this distance.")]
    [SerializeField] float spawnClearRadius = 0.6f;
    [Tooltip("Time limit to shoot, in seconds. 0 = no limit.")]
    [SerializeField] float aimTimeLimit = 0f;
    [Tooltip("Emergency limit for simulation duration (s). After it, all balls are stopped.")]
    [SerializeField] float maxSimulationSeconds = 25f;
    [Tooltip("Which player starts: 0 = player 1, 1 = player 2.")]
    [SerializeField] int firstPlayer = 0;

    [Header("Board")]
    [Tooltip("Ball prefabs for player 1 (deck, dealt in order and cyclically). Must be in the Network Prefabs List.")]
    [SerializeField] NetworkObject[] deckPlayer1;
    [SerializeField] NetworkObject[] deckPlayer2;
    [Tooltip("Player spawn points (launcher). A new ball appears at the first FREE point.")]
    [SerializeField] Transform[] spawnPlayer1;
    [SerializeField] Transform[] spawnPlayer2;
    [SerializeField] BaseZone[] baseZones;
    [Tooltip("Scene to return to from the summary (must be in Build Settings).")]
    [SerializeField] string lobbySceneName = "MainMenu";

    public NetworkVariable<MatchState> State = new NetworkVariable<MatchState>(MatchState.WaitingForPlayers);
    public NetworkVariable<int> CurrentPlayer = new NetworkVariable<int>(0);
    public NetworkVariable<int> TurnNumber = new NetworkVariable<int>(0);
    public NetworkVariable<int> ShotsLeft = new NetworkVariable<int>(0);
    public NetworkVariable<int> BaseHpP1 = new NetworkVariable<int>(0);
    public NetworkVariable<int> BaseHpP2 = new NetworkVariable<int>(0);
    public NetworkVariable<int> Winner = new NetworkVariable<int>(-1);
    public NetworkVariable<ulong> ClientP1 = new NetworkVariable<ulong>(0);
    public NetworkVariable<ulong> ClientP2 = new NetworkVariable<ulong>(0);

    bool matchStarted;
    readonly int[] nextDeckIndex = new int[2];
    float aimDeadline;
    float simulationStart;

    public int GetBaseHp(int player) => player == 0 ? BaseHpP1.Value : BaseHpP2.Value;

    public int PlayerIndexOf(ulong clientId)
    {
        if (clientId == ClientP1.Value) return 0;
        if (clientId == ClientP2.Value) return 1;
        return -1;
    }

    public int LocalPlayerIndex => State.Value == MatchState.WaitingForPlayers ? -1 : PlayerIndexOf(NetworkManager.LocalClientId);

    public bool IsLocalPlayersTurn => LocalPlayerIndex >= 0 && CurrentPlayer.Value == LocalPlayerIndex;

    public bool CanLocalShoot(Ball ball)
    {
        return ball != null
               && State.Value == MatchState.Aiming
               && IsLocalPlayersTurn
               && ShotsLeft.Value > 0
               && ball.IsAlive
               && ball.OwnerPlayer.Value == LocalPlayerIndex;
    }

    public override void OnNetworkSpawn()
    {
        Instance = this;
        if (!IsServer) return;

        NetworkManager.SceneManager.OnSceneEvent += OnSceneEvent;
        NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
    }

    public override void OnNetworkDespawn()
    {
        if (Instance == this) Instance = null;

        if (IsServer && NetworkManager != null)
        {
            if (NetworkManager.SceneManager != null) NetworkManager.SceneManager.OnSceneEvent -= OnSceneEvent;
            NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }
    }

    void OnSceneEvent(SceneEvent e)
    {
        if (e.SceneEventType == SceneEventType.LoadEventCompleted ||
            e.SceneEventType == SceneEventType.SynchronizeComplete)
        {
            TryStartMatch();
        }
    }

    void OnClientDisconnected(ulong clientId)
    {
        if (!IsServer || !IsSpawned || !matchStarted || State.Value == MatchState.GameOver) return;

        int leaver = PlayerIndexOf(clientId);
        if (leaver >= 0) EndMatch(1 - leaver);
    }

    void TryStartMatch()
    {
        if (!IsServer || matchStarted) return;

        IReadOnlyList<ulong> ids = NetworkManager.ConnectedClientsIds;
        if (ids.Count < 2) return;

        matchStarted = true;
        ClientP1.Value = ids[0];
        ClientP2.Value = ids[1];

        BaseHpP1.Value = startingBaseHp;
        BaseHpP2.Value = startingBaseHp;
        Winner.Value = -1;
        TurnNumber.Value = 1;

        nextDeckIndex[0] = 0;
        nextDeckIndex[1] = 0;
        SpawnBalls(0, startingBalls);
        SpawnBalls(1, startingBalls);

        BeginTurn(firstPlayer);
    }

    void SpawnBalls(int player, int count)
    {
        NetworkObject[] deck = player == 0 ? deckPlayer1 : deckPlayer2;
        Transform[] points = player == 0 ? spawnPlayer1 : spawnPlayer2;
        if (deck == null || deck.Length == 0 || points == null || points.Length == 0) return;

        for (int i = 0; i < count; i++)
        {
            if (CountAliveBalls(player) >= maxBallsPerPlayer) return;

            Transform point = FindFreeSpawnPoint(points);
            if (point == null) return;

            NetworkObject prefab = deck[nextDeckIndex[player] % deck.Length];
            nextDeckIndex[player]++;

            NetworkObject instance = Instantiate(prefab, point.position, Quaternion.identity);
            instance.Spawn(true);
            instance.GetComponent<Ball>().InitServer(player);
        }
    }

    Transform FindFreeSpawnPoint(Transform[] points)
    {
        float clearSqr = spawnClearRadius * spawnClearRadius;
        foreach (Transform p in points)
        {
            if (p == null) continue;

            bool free = true;
            foreach (Ball b in Ball.All)
            {
                Vector2 delta = (Vector2)b.transform.position - (Vector2)p.position;
                if (delta.sqrMagnitude < clearSqr)
                {
                    free = false;
                    break;
                }
            }
            if (free) return p;
        }
        return null;
    }

    public void ServerRestart()
    {
        if (!IsServer) return;

        foreach (Ball b in new List<Ball>(Ball.All))
        {
            if (b != null && b.IsSpawned) b.NetworkObject.Despawn(true);
        }

        matchStarted = false;
        TryStartMatch();
    }

    public void ServerReturnToLobby()
    {
        if (!IsServer) return;
        NetworkManager.SceneManager.LoadScene(lobbySceneName, LoadSceneMode.Single);
    }

    void BeginTurn(int player)
    {
        CurrentPlayer.Value = player;

        SpawnBalls(player, ballsPerTurn);

        ShotsLeft.Value = shotsPerTurn;
        ArmAimTimer();
        State.Value = MatchState.Aiming;

        if (!HasAliveBall(player)) ResolveTurn();
    }

    void ArmAimTimer()
    {
        aimDeadline = aimTimeLimit > 0f ? Time.time + aimTimeLimit : float.PositiveInfinity;
    }

    public void ServerHandleShot(ulong senderClientId, NetworkObjectReference ballRef, Vector2 direction, float power01)
    {
        if (!IsServer) return;
        if (State.Value != MatchState.Aiming) return;
        if (ShotsLeft.Value <= 0) return;

        int shooter = PlayerIndexOf(senderClientId);
        if (shooter < 0 || shooter != CurrentPlayer.Value) return;

        if (!ballRef.TryGet(out NetworkObject no)) return;
        if (!no.TryGetComponent(out Ball ball)) return;
        if (!ball.IsAlive || ball.OwnerPlayer.Value != shooter) return;
        if (ball.Movement.IsMoving) return;

        if (float.IsNaN(direction.x) || float.IsNaN(direction.y) || float.IsNaN(power01)) return;
        if (direction.sqrMagnitude < 1e-6f) return;

        if (!ball.Movement.Launch(direction, power01)) return;

        ShotsLeft.Value--;
        simulationStart = Time.time;
        State.Value = MatchState.Simulating;
    }

    void Update()
    {
        if (!IsServer || !IsSpawned) return;

        if (State.Value == MatchState.Aiming && Time.time > aimDeadline)
        {
            ShotsLeft.Value = 0;
            ResolveTurn();
        }
    }

    void FixedUpdate()
    {
        if (!IsServer || !IsSpawned || State.Value != MatchState.Simulating) return;

        if (!AllBallsSettled())
        {
            if (Time.time - simulationStart < maxSimulationSeconds) return;

            foreach (Ball b in Ball.All) b.Movement.Stop();
        }

        OnSimulationFinished();
    }

    bool AllBallsSettled()
    {
        foreach (Ball b in Ball.All)
        {
            if (b.Movement != null && b.Movement.IsMoving) return false;
        }
        return true;
    }

    void OnSimulationFinished()
    {
        if (ShotsLeft.Value > 0)
        {
            ArmAimTimer();
            State.Value = MatchState.Aiming;
            return;
        }
        ResolveTurn();
    }

    void ResolveTurn()
    {
        int me = CurrentPlayer.Value;
        int enemy = 1 - me;

        BaseZone enemyZone = ZoneOf(enemy);
        if (enemyZone != null)
        {
            int inZone = enemyZone.CountBallsOf(me);
            if (inZone > 0) DamageBase(enemy, inZone * zoneDamagePerBall);
        }

        if (GetBaseHp(enemy) <= 0)
        {
            EndMatch(me);
            return;
        }

        if (TurnNumber.Value >= maxTurns)
        {
            DecideByHpThenBalls();
            return;
        }

        TurnNumber.Value++;
        BeginTurn(enemy);
    }

    BaseZone ZoneOf(int owner)
    {
        foreach (BaseZone z in baseZones)
        {
            if (z != null && z.OwnerPlayer == owner) return z;
        }
        Debug.LogError($"Missing BaseZone for player {owner} in GameManager.baseZones.", this);
        return null;
    }

    void DamageBase(int player, int amount)
    {
        if (player == 0) BaseHpP1.Value = Mathf.Max(0, BaseHpP1.Value - amount);
        else BaseHpP2.Value = Mathf.Max(0, BaseHpP2.Value - amount);
    }

    void DecideByHpThenBalls()
    {
        int h1 = BaseHpP1.Value, h2 = BaseHpP2.Value;
        if (h1 != h2)
        {
            EndMatch(h1 > h2 ? 0 : 1);
            return;
        }

        int b1 = CountAliveBalls(0), b2 = CountAliveBalls(1);
        EndMatch(b1 == b2 ? -1 : (b1 > b2 ? 0 : 1));
    }

    int CountAliveBalls(int player)
    {
        int n = 0;
        foreach (Ball b in Ball.All)
        {
            if (b.IsAlive && b.OwnerPlayer.Value == player) n++;
        }
        return n;
    }

    bool HasAliveBall(int player) => CountAliveBalls(player) > 0;

    void EndMatch(int winner)
    {
        Winner.Value = winner;
        State.Value = MatchState.GameOver;
    }
}
