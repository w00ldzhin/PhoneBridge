using System.Text.Json.Nodes;

namespace PhoneBridge.MCPServer;

public sealed record ToolResult(JsonArray Content, bool IsError = false)
{
    public JsonObject ToJson()
    {
        var node = new JsonObject { ["content"] = Content };
        if (IsError)
        {
            node["isError"] = true;
        }

        return node;
    }

    public static ToolResult Text(string text, bool isError = false)
    {
        return new ToolResult(
            new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = text
                }
            },
            isError);
    }
}
