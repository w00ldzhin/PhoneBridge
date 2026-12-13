namespace PhoneBridge.Core;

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
