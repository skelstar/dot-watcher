using System.Security.Cryptography;
using System.Text;
using BotDots.Service;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

var section = builder.Configuration.GetSection(BotDotsOptions.SectionName);
var settings = section.Get<BotDotsOptions>() ?? new BotDotsOptions();
settings.Validate();

builder.Services.Configure<BotDotsOptions>(section);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient<IBotServer, BotServerClient>(client =>
{
    client.BaseAddress = new Uri(settings.ServerUrl);
    client.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddSingleton<BotRegistry>();
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 10_000_000);

var app = builder.Build();

app.MapGet("/healthz", () => Results.Ok());

// Everything else needs the service token (the callers are inside the cluster).
var bots = app.MapGroup("/bots").AddEndpointFilter(async (context, next) =>
{
    var token = context.HttpContext.RequestServices.GetRequiredService<IOptions<BotDotsOptions>>().Value.ServiceToken;
    var given = context.HttpContext.Request.Headers.Authorization.ToString();
    var expected = $"Bearer {token}";
    return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected))
        ? await next(context)
        : Results.Unauthorized();
});

// Make a bot: join a group and follow the instruction. Sending the same botId again does nothing.
bots.MapPost("", (BotInstruction? instruction, BotRegistry registry, TimeProvider time) =>
{
    if (instruction is null)
        return Results.BadRequest(new { error = "Request body is required." });

    var movement = instruction.Validate(time.GetUtcNow(), out var error);
    if (movement is null)
        return Results.BadRequest(new { error });

    return registry.Start(instruction, movement) switch
    {
        StartOutcome.Started => Results.Accepted($"/bots/{instruction.BotId}", new { instruction.BotId, status = "started" }),
        StartOutcome.AlreadyExists => Results.Ok(new { instruction.BotId, status = "exists" }),
        _ => Results.Json(new { error = "Too many bots are running." }, statusCode: StatusCodes.Status429TooManyRequests),
    };
});

bots.MapGet("", (BotRegistry registry) => Results.Ok(registry.List()));

bots.MapDelete("{botId}", (string botId, BotRegistry registry) =>
    registry.Stop(botId) ? Results.NoContent() : Results.NotFound());

app.Run();
