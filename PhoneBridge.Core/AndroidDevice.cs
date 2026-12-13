namespace PhoneBridge.Core;

public sealed record AndroidDevice(string Serial, DeviceState State, string? Model = null, string? Product = null)
{
    public bool IsUsable => State == DeviceState.Device;
    
    public string DisplayName => !string.IsNullOrEmpty(Model) ? $"{Model} ({Serial})" : Serial;
}