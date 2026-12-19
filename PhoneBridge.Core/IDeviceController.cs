namespace PhoneBridge.Core;

public interface IDeviceController
{
    Task<IReadOnlyList<AndroidDevice>> GetDevicesAsync(CancellationToken cancellationToken = default);

    Task TapAsync(
        string? serial,
        int x,
        int y,
        CancellationToken cancellationToken = default);

    Task SwipeAsync(
        string? serial,
        int x1,
        int y1,
        int x2,
        int y2,
        int durationMs = 300,
        CancellationToken cancellationToken = default);

    Task InputTextAsync(
        string? serial,
        string text,
        CancellationToken cancellationToken = default);

    Task<byte[]> CaptureScreenAsync(
        string? serial,
        CancellationToken cancellationToken = default);

    Task<string> GetUiTreeAsync(
        string? serial,
        CancellationToken cancellationToken = default);

    Task<string> GetCurrentAppAsync(
        string? serial,
        CancellationToken cancellationToken = default);

    Task SendKeyEventAsync(
        string? serial,
        string keyEvent,
        CancellationToken cancellationToken = default);

    Task SendTextUnicodeAsync(
        string? serial,
        string text,
        CancellationToken cancellationToken = default);

    Task<DeviceInfo> GetDeviceInfoAsync(
        string? serial,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WifiDevice>> ScanWifiDevicesAsync(
        CancellationToken cancellationToken = default);

    Task<string> SendRawAdbCommandAsync(
        string command,
        string[] args,
        CancellationToken cancellationToken = default);

    Task<string> OpenAppAsync(
        string? serial,
        string app,
        CancellationToken cancellationToken = default);

    Task<(int Width, int Height)> GetScreenSizeAsync(
        string? serial,
        CancellationToken cancellationToken = default);

    Task InstallAppAsync(
        string path,
        CancellationToken cancellationToken = default);

    Task PushFileAsync(
        string localPath,
        string remotePath,
        CancellationToken cancellationToken = default);

    Task PullFileAsync(
        string remotePath,
        string localPath,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> ListAppsAsync(
        CancellationToken cancellationToken = default);

    Task ForceStopAppAsync(
        string package,
        CancellationToken cancellationToken = default);

    Task ClearAppDataAsync(
        string package,
        CancellationToken cancellationToken = default);

    Task GrantPermissionAsync(
        string package,
        string permission,
        CancellationToken cancellationToken = default);

    Task UninstallAppAsync(
        string package,
        CancellationToken cancellationToken = default);

    Task<string> LogcatAsync(
        int lines,
        CancellationToken cancellationToken = default);

    Task<string> RecordScreenAsync(
        int seconds,
        CancellationToken cancellationToken = default);
}
