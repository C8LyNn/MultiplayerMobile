using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum MatchState
{
    WaitingForPlayers,
    Aiming,       // aktualny gracz celuje i strzela
    Simulating,   // kulki się poruszają
    GameOver
}

/// <summary>
/// Mechanizm tur/rund i zasad meczu. Obiekt umieszczony W SCENIE GRY z komponentem NetworkObject.
///
/// Pętla tury (tylko serwer):
///   Aiming -> (strzał) -> Simulating -> (wszystkie kulki stoją) -> rozliczenie tury:
///     1) kulki aktualnego gracza w strefie przeciwnika ranią bazę przeciwnika,
///     2) sprawdzenie zwycięstwa (baza 0 HP) lub limitu tur,
///     3) zmiana gracza -> Aiming.
///
/// "Runda" = jedna tura jednego gracza (TurnNumber); mecz kończy zwycięstwo albo limit tur.
/// Klienci tylko czytają NetworkVariable i wysyłają strzał przez PlayerNet.SubmitShotRpc.
/// </summary>
public class GameManager : NetworkBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Zasady meczu")]
    [SerializeField] int startingBaseHp = 20;
    [SerializeField] int maxTurns = 50;
    [Tooltip("Ile strzałów ma gracz w jednej turze.")]
    [SerializeField] int shotsPerTurn = 1;
    [Tooltip("Ile HP bazy traci przeciwnik za każdą Twoją kulkę w jego strefie (na koniec Twojej tury).")]
    [SerializeField] int zoneDamagePerBall = 1;
    [Tooltip("Limit czasu na strzał w sekundach. 0 = bez limitu.")]
    [SerializeField] float aimTimeLimit = 0f;
    [Tooltip("Awaryjny limit trwania symulacji (s). Po nim wszystkie kulki są zatrzymywane.")]
    [SerializeField] float maxSimulationSeconds = 25f;
    [Tooltip("Który gracz zaczyna: 0 = gracz 1, 1 = gracz 2.")]
    [SerializeField] int firstPlayer = 0;

    [Header("Plansza")]
    [Tooltip("Prefaby kulek gracza 1 (talia). Muszą być w Network Prefabs List.")]
    [SerializeField] NetworkObject[] deckPlayer1;
    [SerializeField] NetworkObject[] deckPlayer2;
    [Tooltip("Pozycje startowe; i-ta kulka z talii trafia na i-ty punkt.")]
    [SerializeField] Transform[] spawnPlayer1;
    [SerializeField] Transform[] spawnPlayer2;
    [SerializeField] BaseZone[] baseZones;
    [Tooltip("Scena, do której wracamy z podsumowania (musi być w Build Settings).")]
    [SerializeField] string lobbySceneName = "MainMenu";

    // --- Stan synchronizowany (zapis tylko serwer) ---
    public NetworkVariable<MatchState> State = new NetworkVariable<MatchState>(MatchState.WaitingForPlayers);
    public NetworkVariable<int> CurrentPlayer = new NetworkVariable<int>(0);
    public NetworkVariable<int> TurnNumber = new NetworkVariable<int>(0);
    public NetworkVariable<int> ShotsLeft = new NetworkVariable<int>(0);
    public NetworkVariable<int> BaseHpP1 = new NetworkVariable<int>(0);
    public NetworkVariable<int> BaseHpP2 = new NetworkVariable<int>(0);
    /// <summary>Po GameOver: 0 / 1 = zwycięzca, -1 = remis.</summary>
    public NetworkVariable<int> Winner = new NetworkVariable<int>(-1);
    public NetworkVariable<ulong> ClientP1 = new NetworkVariable<ulong>(0);
    public NetworkVariable<ulong> ClientP2 = new NetworkVariable<ulong>(0);

    // --- Stan lokalny serwera ---
    bool matchStarted;
    float aimDeadline;
    float simulationStart;

    // ------------------------------------------------------------------ pomocnicze (serwer i klient)

    public int GetBaseHp(int player) => player == 0 ? BaseHpP1.Value : BaseHpP2.Value;

    public int PlayerIndexOf(ulong clientId)
    {
        if (clientId == ClientP1.Value) return 0;
        if (clientId == ClientP2.Value) return 1;
        return -1;
    }

    /// <summary>Indeks gracza na tej maszynie (0/1), -1 jeśli mecz jeszcze się nie zaczął.</summary>
    public int LocalPlayerIndex => State.Value == MatchState.WaitingForPlayers ? -1 : PlayerIndexOf(NetworkManager.LocalClientId);

    public bool IsLocalPlayersTurn => LocalPlayerIndex >= 0 && CurrentPlayer.Value == LocalPlayerIndex;

    /// <summary>Tylko do UX po stronie klienta; serwer i tak sprawdza wszystko jeszcze raz.</summary>
    public bool CanLocalShoot(Ball ball)
    {
        return ball != null
               && State.Value == MatchState.Aiming
               && IsLocalPlayersTurn
               && ShotsLeft.Value > 0
               && ball.IsAlive
               && ball.OwnerPlayer.Value == LocalPlayerIndex;
    }

    // ------------------------------------------------------------------ cykl życia

    public override void OnNetworkSpawn()
    {
        Instance = this;
        if (!IsServer) return;

        // Start meczu dopiero, gdy obaj klienci mają załadowaną scenę.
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
        if (leaver >= 0) EndMatch(1 - leaver);   // walkower
    }

    // ------------------------------------------------------------------ start / restart (serwer)

    void TryStartMatch()
    {
        if (!IsServer || matchStarted) return;

        IReadOnlyList<ulong> ids = NetworkManager.ConnectedClientsIds;
        if (ids.Count < 2) return;

        matchStarted = true;
        ClientP1.Value = ids[0];   // host łączy się pierwszy, więc jest graczem 1
        ClientP2.Value = ids[1];

        BaseHpP1.Value = startingBaseHp;
        BaseHpP2.Value = startingBaseHp;
        Winner.Value = -1;
        TurnNumber.Value = 1;

        SpawnDeck(0, deckPlayer1, spawnPlayer1);
        SpawnDeck(1, deckPlayer2, spawnPlayer2);

        BeginTurn(firstPlayer);
    }

    void SpawnDeck(int player, NetworkObject[] deck, Transform[] points)
    {
        int count = Mathf.Min(deck.Length, points.Length);
        for (int i = 0; i < count; i++)
        {
            NetworkObject instance = Instantiate(deck[i], points[i].position, Quaternion.identity);
            instance.Spawn(true);   // true = zniszczy się razem ze sceną
            instance.GetComponent<Ball>().InitServer(player);
        }
    }

    /// <summary>Serwer: nowy mecz (rewanż) na tej samej scenie.</summary>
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

    /// <summary>Serwer: wszyscy wracają do sceny lobby/menu.</summary>
    public void ServerReturnToLobby()
    {
        if (!IsServer) return;
        NetworkManager.SceneManager.LoadScene(lobbySceneName, LoadSceneMode.Single);
    }

    // ------------------------------------------------------------------ tura (serwer)

    void BeginTurn(int player)
    {
        CurrentPlayer.Value = player;
        ShotsLeft.Value = shotsPerTurn;
        ArmAimTimer();
        State.Value = MatchState.Aiming;

        // Gracz bez żywych kulek nie ma czym strzelać: tura jest pomijana.
        if (!HasAliveBall(player)) ResolveTurn();
    }

    void ArmAimTimer()
    {
        aimDeadline = aimTimeLimit > 0f ? Time.time + aimTimeLimit : float.PositiveInfinity;
    }

    /// <summary>Wywoływane przez PlayerNet.SubmitShotRpc na serwerze. Pełna walidacja.</summary>
    public void ServerHandleShot(ulong senderClientId, NetworkObjectReference ballRef, Vector2 direction, float power01)
    {
        if (!IsServer) return;
        if (State.Value != MatchState.Aiming) return;
        if (ShotsLeft.Value <= 0) return;

        int shooter = PlayerIndexOf(senderClientId);
        if (shooter < 0 || shooter != CurrentPlayer.Value) return;           // nie Twoja tura

        if (!ballRef.TryGet(out NetworkObject no)) return;
        if (!no.TryGetComponent(out Ball ball)) return;
        if (!ball.IsAlive || ball.OwnerPlayer.Value != shooter) return;      // nie Twoja kulka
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

        // Przekroczony czas na strzał: tura przepada (rozliczenie strefy nadal działa).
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

            // Zabezpieczenie: nie zawieszamy gry, gdy coś nie chce stanąć.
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
            // Gracz ma jeszcze strzały w tej turze.
            ArmAimTimer();
            State.Value = MatchState.Aiming;
            return;
        }
        ResolveTurn();
    }

    /// <summary>Koniec tury aktualnego gracza.</summary>
    void ResolveTurn()
    {
        int me = CurrentPlayer.Value;
        int enemy = 1 - me;

        // 1) Kulki w strefie przeciwnika ranią jego bazę (po 1 HP za kulkę).
        BaseZone enemyZone = ZoneOf(enemy);
        if (enemyZone != null)
        {
            int inZone = enemyZone.CountBallsOf(me);
            if (inZone > 0) DamageBase(enemy, inZone * zoneDamagePerBall);
        }

        // 2) Zwycięstwo przez zbicie bazy.
        if (GetBaseHp(enemy) <= 0)
        {
            EndMatch(me);
            return;
        }

        // 3) Limit tur.
        if (TurnNumber.Value >= maxTurns)
        {
            DecideByHpThenBalls();
            return;
        }

        // 4) Następna tura, drugi gracz.
        TurnNumber.Value++;
        BeginTurn(enemy);
    }

    BaseZone ZoneOf(int owner)
    {
        foreach (BaseZone z in baseZones)
        {
            if (z != null && z.OwnerPlayer == owner) return z;
        }
        Debug.LogError($"Brak BaseZone dla gracza {owner} w GameManager.baseZones.", this);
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
        EndMatch(b1 == b2 ? -1 : (b1 > b2 ? 0 : 1));   // -1 = remis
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
