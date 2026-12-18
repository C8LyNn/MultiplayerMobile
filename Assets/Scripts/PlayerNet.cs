using Unity.Netcode;
using UnityEngine;

public class PlayerNet : NetworkBehaviour
{
    public static PlayerNet Local { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Local = null;

    public override void OnNetworkSpawn()
    {
        if (IsOwner) Local = this;
    }

    public override void OnNetworkDespawn()
    {
        if (Local == this) Local = null;
    }

    [Rpc(SendTo.Server)]
    public void SubmitShotRpc(NetworkObjectReference ball, Vector2 direction, float power01)
    {
        if (GameManager.Instance != null)
            GameManager.Instance.ServerHandleShot(OwnerClientId, ball, direction, power01);
    }

    [Rpc(SendTo.Server)]
    public void RequestRestartRpc()
    {
        if (OwnerClientId == NetworkManager.ServerClientId && GameManager.Instance != null)
            GameManager.Instance.ServerRestart();
    }

    [Rpc(SendTo.Server)]
    public void RequestReturnToLobbyRpc()
    {
        if (OwnerClientId == NetworkManager.ServerClientId && GameManager.Instance != null)
            GameManager.Instance.ServerReturnToLobby();
    }
}
