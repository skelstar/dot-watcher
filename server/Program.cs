using DotWatcher.Server;
using Microsoft.OpenApi.Models;
using Serilog;
using Serilog.Context;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

var logBuffer = new LogBuffer();
builder.Services.AddSingleton(logBuffer);

builder.Host.UseSerilog((ctx, services, config) =>
{
    var seqUrl = Environment.GetEnvironmentVariable("SEQ_URL") ?? "https://seq.skelstar.io";
    // The Dockerfile always sets APP_VERSION, empty for local builds, so treat empty as unset.
    var appVersion = Environment.GetEnvironmentVariable("APP_VERSION");
    var version = (string.IsNullOrWhiteSpace(appVersion) ? null : appVersion)
        ?? typeof(Program).Assembly.GetName().Version?.ToString()
        ?? "unknown";
    config
        .ReadFrom.Configuration(ctx.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "dot-watcher")
        .Enrich.WithProperty("Version", version)
        .WriteTo.Console()
        .WriteTo.Seq(seqUrl);
});

builder.Services.AddSingleton<BearerTokenAuth>();
builder.Services.AddSingleton<UserTokenAuth>();
builder.Services.AddSingleton<RouteUploadTokenAuth>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AuthAttemptLimiter>();
builder.Services.AddSingleton<ClientErrorLimiter>();
builder.Services.AddSingleton<CrewCodeLimiter>();
builder.Services.AddSingleton<WatchLinkLimiter>();
builder.Services.AddSingleton<NearbyLimiter>();
builder.Services.AddSingleton<GuestJoinLimiter>();
builder.Services.AddHttpClient<BotServiceClient>((sp, client) =>
{
    // Bot-dots: set only where the bot service is deployed (see .ai/plans/bot-dot-army.md). Unset, the admin Bots tab says so.
    if (Uri.TryCreate(sp.GetRequiredService<IConfiguration>()["Bots:ServiceUrl"], UriKind.Absolute, out var url))
        client.BaseAddress = url;
    client.Timeout = TimeSpan.FromSeconds(15);
});
// Email (see .ai/plans/password-reset.md): Amazon SES when the secret has the AWS key, otherwise the log.
builder.Services.AddSingleton<IEmailSender>(sp => EmailSettings.HasSesKey(sp.GetRequiredService<IConfiguration>())
    ? new SesEmailSender(sp.GetRequiredService<IConfiguration>())
    : ActivatorUtilities.CreateInstance<LogEmailSender>(sp));
builder.Services.AddSingleton<Mailer>();
builder.Services.AddSingleton<EmailLimiter>();
// Sign in with Apple and Google (see .ai/plans/sso-sign-in.md).
builder.Services.AddSingleton<ISsoKeys, PublishedSsoKeys>();
builder.Services.AddSingleton<IdTokenVerifier>();
builder.Services.AddHttpClient<IAppleTokens, AppleTokenClient>(client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddSingleton<SignInReply>();
builder.Services.AddSingleton<BotServiceAuth>();
builder.Services.AddSingleton<CrewFinder>();
builder.Services.AddSingleton<FeatureFlags>();
builder.Services.AddSingleton<PaletteProvider>();
builder.Services.AddHostedService<CasualMaintenanceService>();
builder.Services.AddSingleton<ActivityRecorder>();
builder.Services.AddHostedService<ActivityWriterService>();
builder.Services.AddSingleton<WatchViewingTracker>();
builder.Services.AddHostedService<WatchViewingSweepService>();
builder.Services.AddSingleton(sp =>
{
    var connectionString = sp.GetRequiredService<IConfiguration>()["ConnectionString"]
        ?? throw new InvalidOperationException(
            "ConnectionString is not configured. Set it via appsettings or the ConnectionString environment variable.");
    var store = new SessionStore(connectionString);
    store.Initialize();
    return store;
});

builder.Services.AddControllers();
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "DotWatcher API",
        Version = "v1",
        Description = "REST API consumed by the DotWatcher web, iOS, and Android clients, plus " +
            "the bearer-token-authenticated admin/ops endpoints.",
    });

    var bearerScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Either a user access token from /auth/login (most endpoints) or the " +
            "shared admin bearer token (admin/ops endpoints).",
    };
    options.AddSecurityDefinition("Bearer", bearerScheme);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = [],
    });

    var xmlPath = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xmlPath))
        options.IncludeXmlComments(xmlPath);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();

// Environment isn't set via ASPNETCORE_ENVIRONMENT in deployed containers, so it's derived from the
// request host instead, matching the "main" -> dot-watcher-server / "staging" -> dot-watcher-server-staging
// deployment naming convention. A ".local" host is this Mac reached by name from a phone on the same WiFi.
static string ResolveEnvironment(string host) =>
    host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.StartsWith("127.0.0.1")
        || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
        ? "Local"
        : host.Contains("staging", StringComparison.OrdinalIgnoreCase)
            ? "Staging"
            : "Production";

app.Use(async (ctx, next) =>
{
    var sw = Stopwatch.StartNew();
    var path = ctx.Request.Path.Value ?? "/";
    // A watch link's secret is its whole credential, so it never goes into the logs.
    var isWatchLink = path.StartsWith("/watch/", StringComparison.Ordinal);
    if (isWatchLink) path = "/watch/{token}";
    var method = ctx.Request.Method;
    var requestUrl = $"{ctx.Request.Scheme}://{ctx.Request.Host}{ctx.Request.PathBase}{(isWatchLink ? path : ctx.Request.Path.Value)}{ctx.Request.QueryString}";
    var environment = ResolveEnvironment(ctx.Request.Host.Host);

    // /me/crew/codes responses carry live crew codes (single-use credentials), so like /auth they
    // are not copied into the logs. (The code in the request path of preview/redeem/revoke is
    // logged, as session invite codes are; it is dead once used or after 24 hours.)
    // Watch-link responses carry a live position, and creating one returns the secret itself.
    var captureBody = !path.StartsWith("/auth") && !path.EndsWith("/recording") && !path.StartsWith("/me/crew/codes")
        && !path.StartsWith("/me/email")
        // Its reply is a sign-in, with an access token.
        && !path.StartsWith("/me/account")
        && !isWatchLink && !path.StartsWith("/casual/watch-link");
    var originalBody = ctx.Response.Body;
    MemoryStream? capture = null;
    if (captureBody)
    {
        capture = new MemoryStream();
        ctx.Response.Body = capture;
    }

    // Pushed to the ambient LogContext (rather than only attached to the summary log below) so
    // every log statement emitted while handling this request - including ILogger calls from
    // controllers - carries the RequestUrl and Environment that produced them.
    using var _ = LogContext.PushProperty("RequestUrl", requestUrl);
    using var __ = LogContext.PushProperty("Environment", environment);

    try { await next(); }
    finally
    {
        sw.Stop();

        string? responseBody = null;
        if (capture != null)
        {
            capture.Seek(0, SeekOrigin.Begin);
            var raw = await new StreamReader(capture).ReadToEndAsync();
            if (!string.IsNullOrWhiteSpace(raw))
                responseBody = raw.Length > 2048 ? raw[..2048] + "…" : raw;
            capture.Seek(0, SeekOrigin.Begin);
            await capture.CopyToAsync(originalBody);
            ctx.Response.Body = originalBody;
        }

        var status = ctx.Response.StatusCode;
        var log = Log.ForContext("RequestMethod", method)
                     .ForContext("RequestPath", path)
                     .ForContext("StatusCode", status)
                     .ForContext("Elapsed", sw.Elapsed.TotalMilliseconds);

        if (ctx.GetRouteValue("sessionId") is string sessionId)
            log = log.ForContext("SessionId", sessionId);

        if (ctx.Request.Headers.TryGetValue("X-Device-Name", out var deviceName) && !string.IsNullOrWhiteSpace(deviceName))
            log = log.ForContext("DeviceName", deviceName.ToString());

        if (ctx.Request.Headers.TryGetValue("X-Device-Id", out var deviceId) && !string.IsNullOrWhiteSpace(deviceId))
            log = log.ForContext("DeviceId", deviceId.ToString());

        if (ctx.Request.Headers.TryGetValue("X-Browser-Id", out var browserId) && !string.IsNullOrWhiteSpace(browserId))
            log = log.ForContext("BrowserId", browserId.ToString());

        if (ctx.Request.Headers.TryGetValue("X-Api-Version", out var apiVersion) && !string.IsNullOrWhiteSpace(apiVersion))
            log = log.ForContext("ApiVersion", apiVersion.ToString());

        if (ctx.Request.Headers.TryGetValue("X-Client-Id", out var clientId) && !string.IsNullOrWhiteSpace(clientId))
            log = log.ForContext("ClientId", clientId.ToString());

        // The client's operating system, e.g. "Android 14 (API 34)", so a bug report from one
        // device can be matched to the OS it ran on (auth requests included, as they come first).
        if (ctx.Request.Headers.TryGetValue("X-OS-Version", out var osVersion) && !string.IsNullOrWhiteSpace(osVersion))
            log = log.ForContext("OsVersion", osVersion.ToString());

        // The client app's own version and build, e.g. "0.2.2 (5)". Not the same as "Version" (the
        // server's own, from APP_VERSION) or ApiVersion (the compatibility integer).
        if (ctx.Request.Headers.TryGetValue("X-App-Version", out var appVersion) && !string.IsNullOrWhiteSpace(appVersion))
            log = log.ForContext("AppVersion", appVersion.ToString());


        var userAuth = ctx.RequestServices.GetRequiredService<UserTokenAuth>();
        var isSignedIn = userAuth.TryAuthenticate(ctx.Request, out var user);
        if (isSignedIn)
        {
            log = log.ForContext("UserId", user.UserId);
            log = log.ForContext("Username", user.Username);
        }

        // The admin Activity tab's flow (see .ai/plans/activity-flow.md and Activity/activity-events.json).
        ActivityCapture.Capture(ctx, status, isSignedIn ? user.UserId : null);

        foreach (var (key, value) in ctx.Items)
            if (key is string k && k.StartsWith("Log:") && value is not null)
                log = log.ForContext(k[4..], value);

        if (responseBody != null)
            log = log.ForContext("ResponseBody", responseBody);

        if (path != "/log") // skip noisy debug-panel polling
        {
            var hasRunner = ctx.Items.TryGetValue("Log:Runner", out var logRunner);

            // Requests that don't name a runner themselves (GET /locations/..., GET /me/sessions,
            // leaving a session, logout...) still say who made them, for the native apps: fall back
            // to the signed-in account's display name, which is its initials. Web and admin traffic
            // is left as it was.
            var isNativeClient = clientId.ToString() is "ios" or "android";
            if (!hasRunner && isNativeClient && isSignedIn)
            {
                logRunner = user.DisplayName;
                hasRunner = true;
                log = log.ForContext("Runner", logRunner);
            }
            var hasCode = ctx.Items.TryGetValue("Log:Code", out var logCode);
            var message = hasRunner
                ? hasCode ? $"{method} {path} - {logRunner} - {logCode}" : $"{method} {path} - {logRunner}"
                : $"{method} {path}";
            // The message is passed as a Serilog template, so braces in it (the "{token}" of a watch
            // link's path) would read as a missing property; doubling them logs them as plain text.
            var template = message.Replace("{", "{{").Replace("}", "}}");
            if (status >= 500) log.Error(template);
            else if (status >= 400) log.Warning(template);
            else log.Information(template);

            // Write directly to the DI-scoped LogBuffer — avoids global Log.Logger isolation issues in tests
            var buffer = ctx.RequestServices.GetRequiredService<LogBuffer>();
            var level = status >= 500 ? "ERR" : status >= 400 ? "WRN" : "INF";
            var contextSuffix = "";
            if (ctx.Items.TryGetValue("Log:Session", out var logSession) && hasRunner)
                contextSuffix = $" [{logSession}] {logRunner}";
            buffer.Add($"[{DateTimeOffset.UtcNow:HH:mm:ss} {level}] {message}{contextSuffix}");
        }
    }
});

// Rejects requests from clients whose X-Api-Version is below the configured floor. A missing/
// unparseable header is always allowed — every currently-installed client predates this header,
// and dev/ops tooling (Bruno, the simulator, live-run.sh) never sends it. Admin-bearer-authenticated
// traffic bypasses the check entirely since it's internal tooling, not an app-store-released client.
var minimumApiVersion = app.Configuration.GetValue<int>("MinimumApiVersion", 1);
app.Use(async (ctx, next) =>
{
    var bearerAuth = ctx.RequestServices.GetRequiredService<BearerTokenAuth>();
    if (!bearerAuth.IsAuthorized(ctx.Request)
        && ctx.Request.Headers.TryGetValue("X-Api-Version", out var versionHeader)
        && int.TryParse(versionHeader, out var clientVersion)
        && clientVersion < minimumApiVersion)
    {
        ctx.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
        await ctx.Response.WriteAsJsonAsync(new { error = "Please update the app to continue." });
        return;
    }

    await next();
});

// The server's root is what the front proxy exposes as /api/ (the proxy strips that prefix), so a
// browser landing there is sent to the site's landing page instead. Locally the proxy is the Vite dev
// server on the same host; redirecting to "/" there would loop.
app.MapGet("/", (HttpContext ctx) =>
    Results.Redirect(ResolveEnvironment(ctx.Request.Host.Host) == "Local" ? $"http://{ctx.Request.Host.Host}:5173/" : "/"))
    .ExcludeFromDescription();

app.MapControllers();

_ = app.Services.GetRequiredService<BearerTokenAuth>();
_ = app.Services.GetRequiredService<UserTokenAuth>();
var store = app.Services.GetRequiredService<SessionStore>();

var demoSessionConfig = app.Configuration.GetSection("DemoSession");
store.EnsureDemoSession(
    demoSessionConfig["InviteCode"] ?? "ABC123",
    demoSessionConfig["DisplayName"] ?? "DW",
    demoSessionConfig.GetValue<double>("AnchorLatitude", -41.2865),
    demoSessionConfig.GetValue<double>("AnchorLongitude", 174.7762),
    demoSessionConfig.GetValue<double>("LoopRadiusMeters", 150),
    demoSessionConfig.GetValue<double>("LoopPeriodSeconds", 360));

store.EnsureCasualSession();
store.CasualSnapshotLifetime = TimeSpan.FromSeconds(app.Configuration.GetValue<double>("Casual:SnapshotSeconds", 5));

// Migrate any existing NDJSON recordings into SQLite
var recordingsPath = app.Configuration.GetValue<string>("RecordingsPath", "recordings")!;
if (Directory.Exists(recordingsPath))
{
    foreach (var file in Directory.GetFiles(recordingsPath, "*.ndjson"))
    {
        var code = Path.GetFileNameWithoutExtension(file)!.ToUpperInvariant();
        if (!store.HasRecording(code))
        {
            try
            {
                store.SaveRecording(code, File.ReadAllText(file));
                app.Logger.LogInformation("Migrated recording {Session} from NDJSON", code);
            }
            catch (Exception ex) when (ex is JsonException or LocationUpdateValidationException)
            {
                app.Logger.LogWarning(ex, "Skipped invalid legacy NDJSON recording {Session}", code);
            }
        }
    }
}

app.Run();

public partial class Program;
