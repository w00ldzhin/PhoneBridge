using System.Net;

namespace PhoneBridge.Core;

public sealed record MdnsServiceResponse(
    string ServiceType,
    string ServiceName,
    IPAddress Address,
    int Port);
