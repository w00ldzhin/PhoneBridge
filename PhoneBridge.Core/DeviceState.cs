namespace PhoneBridge.Core;

/// <summary>
/// Состояние устройства в выводе adb devices.
/// </summary>
public enum DeviceState
{
    Device,
    Offline,
    Unauthorized,
    Unknown
}
