namespace PhoneBridge.Core;

public static class AdbTimeouts
{
    public static readonly TimeSpan Default = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan ScreenCapture = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan UiTree = TimeSpan.FromSeconds(15);
}
