using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Dane kulki widoczne w sieci: właściciel i HP.
/// Ruch -> BallMovement, obrażenia ze zderzeń -> BallCollisionDamage.
/// Zmiany HP robi wyłącznie serwer (NetworkVariable ma domyślnie zapis tylko dla serwera).
/// </summary>
public class Ball : NetworkBehaviour
{
    /// <summary>Wszystkie istniejące kulki (serwer i klienci).</summary>
    public static readonly List<Ball> All = new List<Ball>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    [SerializeField] BallData data;
    [SerializeField] SpriteRenderer sprite;
    [SerializeField] Color player1Color = new Color(0.25f, 0.55f, 1f);
    [SerializeField] Color player2Color = new Color(1f, 0.4f, 0.3f);

    /// <summary>0 = gracz 1, 1 = gracz 2, -1 = brak.</summary>
    public NetworkVariable<int> OwnerPlayer = new NetworkVariable<int>(-1);
    public NetworkVariable<int> Hp = new NetworkVariable<int>(0);

    public BallData Data => data;
    public BallMovement Movement { get; private set; }
    public bool IsAlive => Hp.Value > 0;

    /// <summary>Wywoływane tylko na serwerze, tuż przed zniszczeniem kulki.</summary>
    public event Action<Ball> Died;

    void Awake()
    {
        Movement = GetComponent<BallMovement>();
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        OwnerPlayer.OnValueChanged += OnOwnerChanged;
        ApplyColor(OwnerPlayer.Value);
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        OwnerPlayer.OnValueChanged -= OnOwnerChanged;
    }

    void OnOwnerChanged(int previous, int current) => ApplyColor(current);

    void ApplyColor(int owner)
    {
        if (sprite == null) return;
        if (owner == 0) sprite.color = player1Color;
        else if (owner == 1) sprite.color = player2Color;
    }

    /// <summary>Serwer: ustawia właściciela i pełne HP zaraz po Spawn().</summary>
    public void InitServer(int ownerPlayer)
    {
        if (!IsServer) return;
        OwnerPlayer.Value = ownerPlayer;
        Hp.Value = data != null ? data.maxHp : 20;
    }

    /// <summary>Serwer: zadaje obrażenia. Przy 0 HP kulka znika.</summary>
    public void TakeDamage(int amount)
    {
        if (!IsServer || !IsSpawned || amount <= 0 || Hp.Value <= 0) return;

        Hp.Value = Mathf.Max(0, Hp.Value - amount);
        if (Hp.Value == 0)
        {
            Died?.Invoke(this);
            NetworkObject.Despawn(true);
        }
    }
}
