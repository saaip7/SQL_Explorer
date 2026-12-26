using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using SQLExplorer.Analysis;
using SQLExplorer.Api;
using SQLExplorer.Parser;

const int maxSourceLength = 2_000_000;

int port = 0;
bool openBrowser = true;
for (int index = 0; index < args.Length; index++)
{
    switch (args[index])
    {
        case "--no-browser":
            openBrowser = false;
            break;
        case "--port" when index + 1 < args.Length && int.TryParse(args[index + 1], out port)
            && port is >= 0 and <= 65535:
            index++;
            break;
        default:
            Console.Error.WriteLine("Usage: SQLExplorer [--no-browser] [--port 0-65535]");
            return 2;
    }
}

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = [],
    ContentRootPath = AppContext.BaseDirectory,
    EnvironmentName = Environments.Production
});
builder.Configuration.Sources.Clear();
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.WebHost.ConfigureKestrel(options =>
{
    options.Listen(IPAddress.Loopback, port);
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 6L * maxSourceLength + 8192;
});
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

var app = builder.Build();
app.Use(async (context, next) =>
{
    int localPort = context.Connection.LocalPort;
    string authority = localPort == 80 ? "127.0.0.1" : $"127.0.0.1:{localPort}";
    if (!string.Equals(context.Request.Host.Host, "127.0.0.1", StringComparison.Ordinal)
        || (context.Request.Host.Port ?? 80) != localPort)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    var origin = context.Request.Headers.Origin;
    if (HttpMethods.IsPost(context.Request.Method) && origin.Count > 0 && origin.ToString() != $"http://{authority}")
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; "
        + "img-src 'self' data:; font-src 'self'; connect-src 'self'; worker-src 'self' blob:; frame-ancestors 'none'; base-uri 'none'";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.CacheControl = "no-store";
    await next(context);
});
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapPost("/api/analyze", (AnalyzeRequest request) =>
{
    if (request.Sql is null || request.Sql.Length > maxSourceLength || request.Name?.Length > 260)
    {
        return Results.BadRequest(new { error = "Choose a SQL file under 2 MB or a smaller excerpt." });
    }

    string fileName = Path.GetFileName(request.Name?.Trim()) is { Length: > 0 } suppliedName
        ? suppliedName : "Untitled.sql";
    var result = TSqlAnalyzer.Analyze(TSqlScriptParser.Parse(request.Sql));
    return Results.Ok(ViewerDocument.Create(fileName, result));
});

await app.StartAsync();
string url = app.Urls.Single();
Console.WriteLine($"SQL Explorer is ready at {url}");
Console.WriteLine("Keep this window open while using the viewer. Press Ctrl+C to quit.");
if (openBrowser)
{
    try
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
    catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
    {
        Console.WriteLine("Open the address above in a browser.");
    }
}

await app.WaitForShutdownAsync();
return 0;
