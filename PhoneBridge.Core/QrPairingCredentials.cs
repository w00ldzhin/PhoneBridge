using System.Security.Cryptography;

namespace PhoneBridge.Core;

public sealed record QrPairingCredentials(string ServiceName, string Password)
{
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    public static QrPairingCredentials CreateRandom()
    {
        return new QrPairingCredentials(
            $"studio-{RandomNumberGenerator.GetString(Alphabet, 10)}",
            RandomNumberGenerator.GetString(Alphabet, 12));
    }

    public string ToQrPayload()
        => $"WIFI:T:ADB;S:{ServiceName};P:{Password};;";
}
