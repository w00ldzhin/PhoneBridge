namespace PhoneBridge.MCPServer;

public static class McpStdioServer
{
    public static async Task RunAsync(
        TextReader input,
        TextWriter output,
        McpProtocol protocol,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                break;
            }

            var response = await protocol.HandleLineAsync(line, cancellationToken)
                .ConfigureAwait(false);
            if (response is not null)
            {
                await output.WriteLineAsync(response).ConfigureAwait(false);
            }
        }
    }
}
