using System.Text.Json;

namespace MasteringAgentFramework.Shared;

public static class ProviderLoader
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Lazy<ProvidersFile> CachedConfig = new(() =>
    {
        string path = Path.Combine(FindRepoRoot(), "providers.json");
        return LoadFromPathOrFallback(path);
    });

    internal static readonly string[] KnownProviders = ["azure", "openrouter", "cloudflare"];

    public static ProvidersFile Load() => CachedConfig.Value;

    internal static ProvidersFile LoadFromPathOrFallback(string path)
    {
        if (!File.Exists(path) && HasLegacyAzureEnvironmentVariables())
        {
            Console.Error.WriteLine("WARN: providers.json not found; falling back to deprecated Azure environment variables. Copy providers.json.template to providers.json.");
            return new ProvidersFile("azure", new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase));
        }

        return LoadFromPath(path);
    }

    private static bool HasLegacyAzureEnvironmentVariables()
    {
        return !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT"))
            || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AZURE_AI_PROJECT_ENDPOINT"))
            || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT"));
    }

    internal static ProvidersFile LoadFromPath(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"providers.json not found at '{path}'. Copy providers.json.template to providers.json and fill in your credentials.",
                path);
        }

        string json = File.ReadAllText(path);
        return LoadFromJson(json);
    }

    internal static ProvidersFile LoadFromJson(string json)
    {
        ProvidersFile? parsed = JsonSerializer.Deserialize<ProvidersFile>(json, SerializerOptions)
            ?? throw new InvalidOperationException("providers.json could not be parsed.");

        if (string.IsNullOrWhiteSpace(parsed.Active) ||
            !KnownProviders.Contains(parsed.Active, StringComparer.OrdinalIgnoreCase))
        {
            throw new NotSupportedException(
                $"Unknown provider '{parsed.Active}'. Valid values: azure, openrouter, cloudflare.");
        }

        Dictionary<string, JsonElement> caseInsensitiveProviders = parsed.Providers is not null
            ? new Dictionary<string, JsonElement>(parsed.Providers, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);

        return new ProvidersFile(parsed.Active.Trim(), caseInsensitiveProviders);
    }

    internal static string FindRepoRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);

        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "MasteringAgentFramework.sln")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        return Directory.GetCurrentDirectory();
    }
}
