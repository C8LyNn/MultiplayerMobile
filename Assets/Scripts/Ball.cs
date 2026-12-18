using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class Ball : NetworkBehaviour
{
    public static readonly List<Ball> All = new List<Ball>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    [SerializeField] BallData data;
    [SerializeField] SpriteRenderer sprite;
    [SerializeField] Color player1Color = new Color(0.25f, 0.55f, 1f);
    [SerializeField] Color player2Color = new Color(1f, 0.4f, 0.3f);

    public NetworkVariable<int> OwnerPlayer = new NetworkVariable<int>(-1);
    public NetworkVariable<int> Hp = new NetworkVariable<int>(0);

    public BallData Data => data;
    public BallMovement Movement { get; private set; }
    public bool IsAlive => Hp.Value > 0;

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

    public void InitServer(int ownerPlayer)
    {
        if (!IsServer) return;
        OwnerPlayer.Value = ownerPlayer;
        Hp.Value = data != null ? data.maxHp : 20;
    }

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
