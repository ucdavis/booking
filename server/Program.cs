using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Server.Core.Data;
using Server.Core.Domain;
using Server.Core.Notification;
using Server.Examples.Notifications;
using Server.Helpers;
using Server.Middleware;
using Server.Services;
using UCD.Rosetta.Client.Core.Extensions;

WebApplication? app = null;

try
{
    var builder = WebApplication.CreateBuilder(args);

    // setup configuration sources (last one wins)
    builder.Configuration
        .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
        .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true)
        .AddEnvFile(".env", optional: true) // secrets stored here
        .AddEnvFile($".env.{builder.Environment.EnvironmentName}", optional: true) // env-specific secrets
        .AddEnvironmentVariables(); // OS env vars override everything

    // Explicit local probe: exit before web authentication, database initialization, or hosting.
    if (args.Contains("--graph-calendar-test", StringComparer.Ordinal))
    {
        var probeBuilder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        probeBuilder.Services.AddSingleton<Server.Development.Graph.IGraphClientFactory, Server.Development.Graph.GraphClientFactory>();
        using var probeHost = probeBuilder.Build();
        Environment.ExitCode = await Server.Development.Graph.GraphCalendarProbe.RunAsync(
            builder.Configuration, builder.Environment, Console.Out,
            probeHost.Services.GetRequiredService<Server.Development.Graph.IGraphClientFactory>());
        return;
    }

    // setup logging and telemetry
    TelemetryHelper.ConfigureLogging(builder.Logging);
    // Hosting access logs include query strings. The Graph callback contains a code.
    builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
    TelemetryHelper.ConfigureOpenTelemetry(builder.Services);

    // handy for getting true client IP
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    });

    // Use Entra by default; the Docker sandbox explicitly enables local cookies.
    builder.Services.AddAuthenticationServices(builder.Configuration, builder.Environment);

    builder.Services.AddSingleton<Server.Development.Graph.IGraphClientFactory, Server.Development.Graph.GraphClientFactory>();

    builder.Services.AddSingleton<Server.Development.Graph.IGraphTokenCacheStore>(provider =>
        builder.Environment.IsDevelopment()
            ? new Server.Development.Graph.FileGraphTokenCacheStore(builder.Environment)
            : new Server.Development.Graph.KeyVaultGraphTokenCacheStore(
                provider.GetRequiredService<ISecretsService>(), builder.Environment));
    builder.Services.AddHttpClient("GraphCalendar", client => client.Timeout = TimeSpan.FromSeconds(60))
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    builder.Services.AddSingleton<Server.Development.Graph.IGraphCalendarAccess, Server.Development.Graph.GraphCalendarAccess>();

    // Keep Graph services lazy: startup never opens a token cache or starts Microsoft sign-in.
    builder.Services.AddSingleton<Server.Development.Graph.IDevelopmentGraphConnection, Server.Development.Graph.DevelopmentGraphConnection>();
    builder.Services.AddSingleton<Server.Development.Graph.GraphConnectionAttempts>();

    builder.Services.AddControllersWithViews().AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter<TeamRole>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));
    builder.Services.AddNotificationServices(builder.Configuration);
    builder.Services.AddNotificationExamples(builder.Configuration);

    // Add response caching for pages that opt-in
    // https://learn.microsoft.com/en-us/aspnet/core/performance/caching/middleware?view=aspnetcore-9.0
    builder.Services.AddResponseCaching();

    // add scoped services here
    builder.Services.AddScoped<IDbInitializer, DbInitializer>();
    builder.Services.AddScoped<IUserService, UserService>();
    builder.Services.AddScoped<TeamResourceService>();
    builder.Services.AddRosettaClientWithFactory(options => builder.Configuration.GetSection("RosettaClient").Bind(options));
    builder.Services.AddScoped<IRosettaService, RosettaService>();
    builder.Services.AddSecretsService(builder.Configuration);
    builder.Services.AddPaymentsService(builder.Configuration);
    builder.Services.AddAggieEnterpriseService(builder.Configuration);
    // add auth policies here

    // add db context (check secrets first, then config, then default)
    var conn = builder.Configuration["DB_CONNECTION"]
                ?? builder.Configuration.GetConnectionString("DefaultConnection");

    if (string.IsNullOrWhiteSpace(conn))
    {
        const string message = "No database connection string configured. Set the DB_CONNECTION environment variable or " +
                               "configure ConnectionStrings:DefaultConnection. For host-based local development use " +
                               "Server=localhost,14335;Database=Booking;User ID=sa;Password=LocalDev123!;Encrypt=False;TrustServerCertificate=True;. " +
                               "Inside the DevContainer use Server=sql,1433;Database=Booking;User ID=sa;Password=LocalDev123!;Encrypt=False;TrustServerCertificate=True;.";

        throw new InvalidOperationException(message);
    }

    builder.Services.AddDbContextPool<AppDbContext>(o => o.UseSqlServer(conn, opt => opt.MigrationsAssembly("server.core")));

    builder.Services
        .AddHealthChecks()
        .AddDbContextCheck<AppDbContext>();

    // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new() { Title = "Booking API", Version = "v1" });
    });

    // Configure data protection for auth cookies and related framework secrets.
    // This local key ring assumes one effective app instance. Before scaling out
    // or sharing cookies across deployment slots, move keys to shared storage such
    // as Azure Blob Storage or another ASP.NET Core Data Protection provider.
    var keysPath = Path.Combine(builder.Environment.ContentRootPath, "..", ".aspnet", "DataProtection-Keys");
    Directory.CreateDirectory(keysPath);

    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath));

    app = builder.Build();

    app.Logger.LogInformation("Starting up {AppName} in {Environment} environment", app.Environment.ApplicationName, app.Environment.EnvironmentName);

    // do db migrations at startup
    using (var scope = app.Services.CreateScope())
    {
        var init = scope.ServiceProvider.GetRequiredService<IDbInitializer>();
        var includeSampleData = builder.Configuration.GetValue<bool>("DevelopmentData:SeedOnStartup");
        await init.InitializeAsync(includeSampleData);
    }

    app.UseForwardedHeaders();

    app.Use(async (context, next) =>
    {
        context.Response.OnStarting(() =>
        {
            if (context.Response.StatusCode == StatusCodes.Status404NotFound &&
                IsAssetRequest(context.Request.Path))
            {
                ApplyNoStoreHeaders(context);
            }

            return Task.CompletedTask;
        });

        await next();
    });

    var staticFileOptions = new StaticFileOptions
    {
        OnPrepareResponse = context =>
        {
            if (string.Equals(context.File.Name, "index.html", StringComparison.OrdinalIgnoreCase))
            {
                ApplyNoStoreHeaders(context.Context);
                return;
            }

            if (IsAssetRequest(context.Context.Request.Path))
            {
                context.Context.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
            }
        }
    };

    app.UseDefaultFiles();
    app.UseStaticFiles(staticFileOptions);

    app.UseResponseCaching();

    // Configure the HTTP request pipeline.
    if (app.Environment.IsDevelopment())
    {
        // swagger only in development
        app.UseSwagger();
        app.UseSwaggerUI();
    }
    else
    {
        // only use HTTPS redirection in non-development environments
        app.UseHttpsRedirection();
    }


    app.UseAuthentication();
    app.UseMiddleware<EmulationMiddleware>();
    app.UseAuthorization();

    // enrich every log with request context
    app.UseRequestContextLogging();

    // app.UseHttpLogging(); // if you want extra logging. It's a little overkill though with the current logging setup

    app.MapControllers();

    var healthEndpoint = app.MapHealthChecks("/health");

    // Cache the health check response for 10 seconds to protect the database from rapid polling.
    healthEndpoint.WithMetadata(new ResponseCacheAttribute
    {
        Duration = 10,
        Location = ResponseCacheLocation.Any,
        NoStore = false,
    });

    app.MapFallbackToFile("/index.html", staticFileOptions).AllowAnonymous();

    app.Logger.LogInformation("Startup complete. Listening on {Urls}", string.Join(", ", app.Urls));
    app.Run();
    app.Logger.LogInformation("Shutting down {AppName} in {Environment} environment", app.Environment.ApplicationName, app.Environment.EnvironmentName);
}
catch (Exception ex)
{
    StartupLoggingHelper.LogStartupFailure(app, ex);
    throw;
}

static bool IsAssetRequest(PathString path)
{
    var value = path.Value;
    return value is not null &&
           (string.Equals(value, "/assets", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase));
}

static void ApplyNoStoreHeaders(HttpContext context)
{
    context.Response.Headers.CacheControl = "no-store,max-age=0";
    context.Response.Headers.Pragma = "no-cache";
    context.Response.Headers.Expires = "0";
}
