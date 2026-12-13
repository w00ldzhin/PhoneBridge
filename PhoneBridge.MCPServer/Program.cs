using System.Text;
using PhoneBridge.Core;

namespace PhoneBridge.MCPServer;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        var adbPath = Environment.GetEnvironmentVariable("PHONEBRIDGE_ADB_PATH") ?? "adb";
        var controller = new AdbDeviceController(new AdbProcessRunner(adbPath));
        var protocol = new McpProtocol(new PhoneTools(controller));

        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        using var input = new StreamReader(Console.OpenStandardInput(), encoding);
        using var output = new StreamWriter(Console.OpenStandardOutput(), encoding)
        {
            AutoFlush = true
        };

        try
        {
            await McpStdioServer.RunAsync(input, output, protocol, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
        }

        return 0;
    }
}
