namespace PhoneBridge.Core;

/// <summary>
/// Ошибка выполнения операции над устройством или запуска adb.
/// </summary>
public sealed class PhoneBridgeException : Exception
{
    public PhoneBridgeException(string message)
        : base(message)
    {
    }

    public PhoneBridgeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
