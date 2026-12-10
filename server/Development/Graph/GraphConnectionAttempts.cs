using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace Server.Development.Graph;

/// <summary>Short-lived, one-use authorization attempts. Tokens are never stored here.</summary>
public sealed class GraphConnectionAttempts : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 32 });
    private readonly object _lock = new();
    public static string RandomValue() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public void Add(string correlation, string state, string verifier, string session)
    {
        _cache.Set(correlation, new Attempt(state, verifier, session), new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10), Size = 1,
        });
        if (!_cache.TryGetValue(correlation, out _))
            throw new GraphProbeConfigurationException("Too many pending calendar connections. Finish an existing attempt or retry after it expires.");
    }

    public Attempt? Take(string? correlation, string session)
    {
        if (string.IsNullOrEmpty(correlation)) return null;
        lock (_lock)
        {
            if (!_cache.TryGetValue<Attempt>(correlation, out var attempt)) return null;
            _cache.Remove(correlation);
            return attempt?.Session == session ? attempt : null;
        }
    }

    public void SetError(string session, string message)
    {
        _cache.Set($"error:{session}", message, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10), Size = 1,
        });
    }

    public string? TakeError(string session)
    {
        lock (_lock)
        {
            var key = $"error:{session}";
            var message = _cache.Get<string>(key);
            _cache.Remove(key);
            return message;
        }
    }

    public sealed class Attempt(string state, string verifier, string session)
    {
        public string State { get; } = state;
        public string Verifier { get; } = verifier;
        public string Session { get; } = session;
    }

    public void Dispose() => _cache.Dispose();
}
