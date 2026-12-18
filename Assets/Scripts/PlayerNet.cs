using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Komponent na PLAYER PREFABIE (NetworkManager -> Default Player Prefab).
/// Każdy gracz ma swój obiekt, którego jest właścicielem, więc może wołać RPC do serwera.
/// Zawiera tylko "drzwi" do serwera; cała walidacja jest w GameManager.
/// Prefab może być pustym obiektem z NetworkObject + PlayerNet.
/// </summary>
public class PlayerNet : NetworkBehaviour
{
    /// <summary>Obiekt gracza lokalnego (na tej maszynie).</summary>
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

    /// <summary>Klient -> serwer: strzał wybraną kulką. Serwer waliduje wszystko od nowa.</summary>
    [Rpc(SendTo.Server)]
    public void SubmitShotRpc(NetworkObjectReference ball, Vector2 direction, float power01)
    {
        if (GameManager.Instance != null)
            GameManager.Instance.ServerHandleShot(OwnerClientId, ball, direction, power01);
    }

    /// <summary>Tylko host może zrestartować mecz.</summary>
    [Rpc(SendTo.Server)]
    public void RequestRestartRpc()
    {
        if (OwnerClientId == NetworkManager.ServerClientId && GameManager.Instance != null)
            GameManager.Instance.ServerRestart();
    }

    /// <summary>Tylko host może odesłać wszystkich do lobby.</summary>
    [Rpc(SendTo.Server)]
    public void RequestReturnToLobbyRpc()
    {
        if (OwnerClientId == NetworkManager.ServerClientId && GameManager.Instance != null)
            GameManager.Instance.ServerReturnToLobby();
    }
}
