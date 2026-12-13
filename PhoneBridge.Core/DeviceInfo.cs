namespace PhoneBridge.Core;

public sealed record DeviceInfo(
    string Serial,
    string Model,
    string Brand,
    string Manufacturer,
    string AndroidVersion,
    string SdkVersion,
    string ScreenResolution,
    string BatteryLevel,
    string IpAddress)
{
    public string DisplayName => $"{Model} ({Brand}) - Android {AndroidVersion}";
}