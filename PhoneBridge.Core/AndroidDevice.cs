namespace PhoneBridge.Core;

public sealed record AndroidDevice(string Serial, DeviceState State)
{
    public bool IsUsable => State == DeviceState.Device;
}
