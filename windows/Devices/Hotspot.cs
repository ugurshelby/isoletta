using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;
using Manager = Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager;

namespace Isoletta;

internal static class Hotspot
{
    public enum Status { Unavailable, Off, On, Changing }
    public enum Reason { None, NoConnection, WifiOff, BlockedByPolicy, Other }

    static Manager? Open(out Reason reason)
    {
        reason = Reason.NoConnection;
        var profile = NetworkInformation.GetInternetConnectionProfile();
        if (profile == null) return null;
        var capability = Manager.GetTetheringCapabilityFromConnectionProfile(profile);
        reason = capability switch
        {
            TetheringCapability.Enabled => Reason.None,
            TetheringCapability.DisabledByGroupPolicy or TetheringCapability.DisabledByOperator => Reason.BlockedByPolicy,
            _ => Reason.Other
        };
        return reason == Reason.None ? Manager.CreateFromConnectionProfile(profile) : null;
    }

    public static Task<(Status State,string Name,int Clients)> State() => Task.Run(() =>
    {
        try
        {
            var manager = Open(out _);
            if (manager != null)
            {
                var state = manager.TetheringOperationalState switch
                {
                    TetheringOperationalState.On => Status.On,
                    TetheringOperationalState.Off => Status.Off,
                    TetheringOperationalState.InTransition => Status.Changing,
                    _ => Status.Unavailable
                };
                return (state,manager.GetCurrentAccessPointConfiguration().Ssid,(int)manager.ClientCount);
            }
        }
        catch (Exception) { }
        return (Status.Unavailable,"",0);
    });

    public static async Task<(bool Success,Reason Reason)> Set(bool on)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            return await Task.Run(async () =>
            {
                var manager = Open(out var reason);
                if (manager == null) return (false,reason);
                limit.Token.ThrowIfCancellationRequested();
                var operation = on ? manager.StartTetheringAsync() : manager.StopTetheringAsync();
                var result = await operation.AsTask(limit.Token);
                return result.Status switch
                {
                    TetheringOperationStatus.Success => (true,Reason.None),
                    TetheringOperationStatus.WiFiDeviceOff => (false,Reason.WifiOff),
                    TetheringOperationStatus.NetworkLimitedConnectivity => (false,Reason.NoConnection),
                    TetheringOperationStatus.EntitlementCheckFailure => (false,Reason.BlockedByPolicy),
                    _ => (false,Reason.Other)
                };
            }).WaitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (Exception) { return (false,Reason.Other); }
    }
}
