using Server.Services;

namespace Server.Tests.Development;

internal sealed class GraphSecretStub : ISecretsService
{
    public string Value { get; set; } = "synthetic-client-secret";
    public Exception? Failure { get; set; }
    public List<(string Name, CancellationToken Token)> Reads { get; } = [];

    public Task<string> GetSecretAsync(string secretName, CancellationToken cancellationToken = default)
    {
        Reads.Add((secretName, cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        return Failure == null ? Task.FromResult(Value) : Task.FromException<string>(Failure);
    }

    public Task SetSecretAsync(string secretName, string value, CancellationToken cancellationToken = default)
        => throw new InvalidOperationException("The calendar must not write its application credential.");
}
