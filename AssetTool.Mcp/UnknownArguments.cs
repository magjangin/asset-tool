using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AssetTool.Mcp;

/// <summary>
/// 도구에 없는 인자를 거절한다. SDK는 모르는 인자를 버리고 기본값으로 실행해, <c>output_dir</c>를 잘못 적으면
/// 엉뚱한 폴더에 파일을 만들고도 성공으로 알렸다.
/// </summary>
internal static class UnknownArguments
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Reject(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        (context, cancellationToken) =>
        {
            if (context.MatchedPrimitive is McpServerTool tool
                && context.Params?.Arguments is { Count: > 0 } arguments
                && tool.ProtocolTool.InputSchema.TryGetProperty("properties", out var properties))
            {
                var unknown = arguments.Keys.Where(name => !properties.TryGetProperty(name, out _)).ToList();
                if (unknown.Count > 0)
                {
                    var allowed = string.Join(", ", properties.EnumerateObject().Select(p => p.Name));
                    return ValueTask.FromResult(new CallToolResult
                    {
                        IsError = true,
                        Content = [new TextContentBlock { Text = $"알 수 없는 인자입니다: {string.Join(", ", unknown)} (쓸 수 있는 인자: {allowed})" }],
                    });
                }
            }

            return next(context, cancellationToken);
        };
}
