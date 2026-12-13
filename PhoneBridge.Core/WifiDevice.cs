namespace PhoneBridge.Core;

public sealed record WifiDevice(
    string IpAddress,
    int Port,
    string? Model = null,
    string? Serial = null,
    bool IsAuthorized = false)
{
    public string DisplayName => !string.IsNullOrEmpty(Model) ? $"{Model} ({IpAddress}:{Port})" : $"{IpAddress}:{Port}";
}