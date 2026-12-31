using System.Text.Encodings.Web;
using System.Text.Json;
using AssetTool.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;

var builder = Host.CreateApplicationBuilder(args);

// stdout carries the MCP protocol itself, so every log line goes to stderr.
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

// 기본 설정은 한글을 \uXXXX로 풀어 보내 경로를 읽을 수 없고 답이 몇 배로 길어진다.
var json = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly(serializerOptions: json)
    .WithRequestFilters(filters => filters.AddCallToolFilter(UnknownArguments.Reject));

await builder.Build().RunAsync();
