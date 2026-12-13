namespace PhoneBridge.Core;

/// <summary>
/// Устройство, обнаруженное через adb.
/// </summary>
public sealed record AndroidDevice(string Serial, DeviceState State)
{
    public bool IsUsable => State == DeviceState.Device;
}
