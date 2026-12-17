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
        using var tools = new PhoneTools(controller);
        var protocol = new McpProtocol(tools);
        var pipe = new InteractionPublisher();
        tools.OnInteraction += pipe.Publish;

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
