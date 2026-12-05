using System.Text.Json;

namespace MasteringAgentFramework.Shared;

public record ProvidersFile(string Active, IReadOnlyDictionary<string, JsonElement> Providers);

public record AzureProviderConfig(
    string? Endpoint,
    string? Deployment,
    string? EmbeddingDeployment,
    string? ProjectEndpoint,
    string? ModelDeploymentName);

public record OpenRouterProviderConfig(string ApiKey, string Model);

public record CloudflareProviderConfig(string AccountId, string ApiKey, string Model);
