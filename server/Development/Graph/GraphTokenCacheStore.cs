using System.Text;
using System.Text.Json;
using Azure;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using Server.Services;

namespace Server.Development.Graph;

public sealed record GraphTokenCacheSnapshot(
    int Version, string Environment, string TenantId, string ClientId, string? CalendarEmail,
    string AccountId, string Cache, DateTimeOffset UpdatedAtUtc, string? CalendarId = null)
{
    public override string ToString() => "Graph token cache (credentials redacted)";
}

public interface IGraphTokenCacheStore
{
    Task<GraphTokenCacheSnapshot?> ReadAsync(GraphProbeSettings settings, CancellationToken cancellationToken);
    Task WriteAsync(GraphProbeSettings settings, GraphTokenCacheSnapshot snapshot, CancellationToken cancellationToken);
}

public static class GraphTokenCacheDocument
{
    public static string Serialize(GraphTokenCacheSnapshot snapshot) => JsonSerializer.Serialize(snapshot);

    public static GraphTokenCacheSnapshot Read(string value, GraphProbeSettings settings, string environment)
    {
        try
        {
            var snapshot = JsonSerializer.Deserialize<GraphTokenCacheSnapshot>(value);
            if (snapshot == null || (snapshot.Version != 1 && snapshot.Version != 2) || snapshot.Environment != environment ||
                snapshot.TenantId != settings.TenantId || snapshot.ClientId != settings.ClientId ||
                (snapshot.CalendarEmail != null && !GraphCalendarIdentity.IsValidOwner(snapshot.CalendarEmail)) ||
                (snapshot.Version == 2 && (string.IsNullOrWhiteSpace(snapshot.CalendarId) || !GraphCalendarIdentity.IsValidOwner(snapshot.CalendarEmail))) ||
                string.IsNullOrWhiteSpace(snapshot.AccountId) || string.IsNullOrWhiteSpace(snapshot.Cache))
                throw new JsonException();
            Convert.FromBase64String(snapshot.Cache);
            return snapshot;
        }
        catch (Exception ex) when (ex is JsonException || ex is FormatException)
        {
            throw new GraphProbeConfigurationException("The saved Graph connection is invalid or belongs to a different environment or application. Reconnect the calendar; no older cache version is loaded automatically.", reconnectAllowed: true);
        }
    }
}

/// <summary>Atomic local snapshots; reads the previous MSAL file format until the first successful save.</summary>
public sealed class FileGraphTokenCacheStore(IHostEnvironment environment) : IGraphTokenCacheStore
{
    private string DirectoryPath()
    {
        if (!environment.IsDevelopment())
            throw new InvalidOperationException("The plaintext Graph token cache is available only in Development.");
        var directory = Path.Combine(environment.ContentRootPath, ".graph-token-cache");
        Directory.CreateDirectory(directory);
        return directory;
    }

    public async Task<GraphTokenCacheSnapshot?> ReadAsync(GraphProbeSettings settings, CancellationToken cancellationToken)
    {
        var directory = DirectoryPath();
        var cacheId = $"{settings.TenantId}.{settings.ClientId}";
        var path = Path.Combine(directory, $"{cacheId}.connection.json");
        if (File.Exists(path))
            return GraphTokenCacheDocument.Read(await File.ReadAllTextAsync(path, cancellationToken), settings, environment.EnvironmentName);
        if (!File.Exists(Path.Combine(directory, $"{cacheId}.msalcache"))) return null;

        // Preserve existing local connections without copying tokens to another environment.
        var application = ConfidentialClientApplicationBuilder.Create(settings.ClientId).Build();
        var storage = new StorageCreationPropertiesBuilder($"{cacheId}.msalcache", directory).WithUnprotectedFile().Build();
        var helper = await MsalCacheHelper.CreateAsync(storage);
        helper.RegisterCache(application.UserTokenCache);
        try
        {
            var accounts = (await ((IClientApplicationBase)application).GetAccountsAsync()).ToArray();
            var accountPath = Path.Combine(directory, $"{cacheId}.account");
            var id = File.Exists(accountPath) ? await File.ReadAllTextAsync(accountPath, cancellationToken) : accounts.Length == 1 ? accounts[0].HomeAccountId.Identifier : null;
            if (id == null && accounts.Length == 0) return null;
            if (id == null || !accounts.Any(account => account.HomeAccountId.Identifier == id))
                throw new GraphProbeConfigurationException("The local cache has no selected Microsoft account. Reconnect the calendar.", reconnectAllowed: true);
            helper.UnregisterCache(application.UserTokenCache);
            byte[] bytes = [];
            application.UserTokenCache.SetAfterAccess(args => bytes = args.TokenCache.SerializeMsalV3());
            await ((IClientApplicationBase)application).GetAccountsAsync();
            application.UserTokenCache.SetAfterAccess((TokenCacheCallback?)null);
            return new(1, environment.EnvironmentName, settings.TenantId, settings.ClientId, null,
                id, Convert.ToBase64String(bytes), DateTimeOffset.UtcNow);
        }
        finally { helper.UnregisterCache(application.UserTokenCache); }
    }

    public async Task WriteAsync(GraphProbeSettings settings, GraphTokenCacheSnapshot snapshot, CancellationToken cancellationToken)
    {
        var path = Path.Combine(DirectoryPath(), $"{settings.TenantId}.{settings.ClientId}.connection.json");
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Options = FileOptions.Asynchronous,
            };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var stream = new FileStream(temporary, options))
            {
                await stream.WriteAsync(Encoding.UTF8.GetBytes(GraphTokenCacheDocument.Serialize(snapshot)), cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public sealed class KeyVaultGraphTokenCacheStore(
    ISecretsService secrets, IHostEnvironment environment) : IGraphTokenCacheStore
{
    public const int MaximumSecretBytes = 25 * 1024;
    public const string CacheSecretName = "graph-calendar-token-cache";

    public async Task<GraphTokenCacheSnapshot?> ReadAsync(GraphProbeSettings settings, CancellationToken cancellationToken)
    {
        const string name = CacheSecretName;
        string value;
        try { value = await secrets.GetSecretAsync(name, cancellationToken); }
        catch (RequestFailedException ex) when (ex.Status == 404 && ex.ErrorCode == "SecretNotFound") { return null; }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            throw new GraphProbeConfigurationException("Could not read the Graph token cache from Key Vault. Check vault access and configuration. No older version or local cache was used.");
        }
        return GraphTokenCacheDocument.Read(value, settings, environment.EnvironmentName);
    }

    public async Task WriteAsync(GraphProbeSettings settings, GraphTokenCacheSnapshot snapshot, CancellationToken cancellationToken)
    {
        const string name = CacheSecretName;
        var value = GraphTokenCacheDocument.Serialize(snapshot);
        if (Encoding.UTF8.GetByteCount(value) > MaximumSecretBytes)
            throw new GraphProbeConfigurationException("The encoded Graph token cache exceeds Key Vault's 25 KB secret limit. The new cache was not saved; move token persistence to another store.");
        try { await secrets.SetSecretAsync(name, value, cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            throw new GraphProbeConfigurationException("Could not confirm saving the Graph token cache to Key Vault. Check vault access and connection status before retrying; the save outcome may be uncertain.");
        }
    }
}
