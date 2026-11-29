using System.ClientModel;
using System.Text.Json;
using Azure.AI.OpenAI;
using Azure.AI.Projects;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Foundry;
using Microsoft.Extensions.AI;
using OpenAI;

namespace MasteringAgentFramework.Shared;

public static class AgentClientFactory
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static IChatClient CreateChatClient()
    {
        return CreateChatClientFromConfig(ProviderLoader.Load());
    }

    internal static IChatClient CreateChatClientFromConfig(ProvidersFile config)
    {
        if (config.Active.Equals("azure", StringComparison.OrdinalIgnoreCase))
        {
            return CreateAzureChatClient(config);
        }

        if (config.Active.Equals("openrouter", StringComparison.OrdinalIgnoreCase))
        {
            OpenRouterProviderConfig orConfig = GetRequiredProviderConfig<OpenRouterProviderConfig>(config, "openrouter");
            OpenAIClient client = new(
                new ApiKeyCredential(orConfig.ApiKey),
                new OpenAIClientOptions { Endpoint = new Uri("https://openrouter.ai/api/v1") });
            return client.GetChatClient(orConfig.Model).AsIChatClient();
        }

        if (config.Active.Equals("cloudflare", StringComparison.OrdinalIgnoreCase))
        {
            CloudflareProviderConfig cfConfig = GetRequiredProviderConfig<CloudflareProviderConfig>(config, "cloudflare");
            string baseUrl = $"https://api.cloudflare.com/client/v4/accounts/{cfConfig.AccountId}/ai/v1";
            OpenAIClient client = new(
                new ApiKeyCredential(cfConfig.ApiKey),
                new OpenAIClientOptions { Endpoint = new Uri(baseUrl) });
            return client.GetChatClient(cfConfig.Model).AsIChatClient();
        }

        throw new NotSupportedException(
            $"Unknown provider '{config.Active}'. Valid values: azure, openrouter, cloudflare.");
    }

    private static IChatClient CreateAzureChatClient(ProvidersFile config)
    {
        AzureProviderConfig? azureConfig = TryGetProviderConfig<AzureProviderConfig>(config, "azure");
        string? rawEndpoint = azureConfig?.Endpoint;
        string? deployment = azureConfig?.Deployment;

        if (string.IsNullOrWhiteSpace(rawEndpoint) || string.IsNullOrWhiteSpace(deployment))
        {
            Console.Error.WriteLine("WARN: Reading Azure config from deprecated env vars. Add an 'azure' block to providers.json.");
            rawEndpoint = string.IsNullOrWhiteSpace(rawEndpoint) ? GetRequiredEnvironmentVariable("AZURE_OPENAI_ENDPOINT") : rawEndpoint;
            deployment = string.IsNullOrWhiteSpace(deployment) ? GetRequiredEnvironmentVariable("AZURE_OPENAI_DEPLOYMENT") : deployment;
        }

        string endpoint = NormalizeAzureOpenAIEndpoint(rawEndpoint);
        AzureCliCredential credential = new();
        AzureOpenAIClientOptions options = new(AzureOpenAIClientOptions.ServiceVersion.V2024_10_21);
        AzureOpenAIClient azureClient = new(new Uri(endpoint), credential, options);
        return azureClient.GetChatClient(deployment).AsIChatClient();
    }

    private static T? TryGetProviderConfig<T>(ProvidersFile config, string key) where T : class
    {
        if (!config.Providers.TryGetValue(key, out JsonElement element))
        {
            return null;
        }

        return element.Deserialize<T>(SerializerOptions);
    }

    private static T GetRequiredProviderConfig<T>(ProvidersFile config, string key) where T : class
    {
        return TryGetProviderConfig<T>(config, key)
            ?? throw new InvalidOperationException($"Missing '{key}' configuration block in providers.json.");
    }

    public static AIProjectClient CreateFoundryProjectClient()
    {
        return CreateFoundryProjectClientFromConfig(ProviderLoader.Load());
    }

    internal static AIProjectClient CreateFoundryProjectClientFromConfig(ProvidersFile config)
    {
        if (!config.Active.Equals("azure", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Provider '{config.Active}' does not support Azure AI Foundry agents. Set active to \"azure\" in providers.json to run this sample.");
        }

        AzureProviderConfig? azureConfig = TryGetProviderConfig<AzureProviderConfig>(config, "azure");
        string? projectEndpoint = azureConfig?.ProjectEndpoint;

        if (string.IsNullOrWhiteSpace(projectEndpoint))
        {
            Console.Error.WriteLine("WARN: Reading Azure AI Project endpoint from deprecated env vars. Add 'projectEndpoint' to the 'azure' block in providers.json.");
            projectEndpoint = Environment.GetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT")
                ?? GetRequiredEnvironmentVariable("AZURE_AI_PROJECT_ENDPOINT");
        }

        return new AIProjectClient(new Uri(projectEndpoint), new AzureCliCredential());
    }

    public static AIAgent CreateFoundryProjectAgent(string instructions, string name)
    {
        ProvidersFile config = ProviderLoader.Load();
        AIProjectClient projectClient = CreateFoundryProjectClientFromConfig(config);
        AzureProviderConfig? azureConfig = TryGetProviderConfig<AzureProviderConfig>(config, "azure");
        string? deploymentName = azureConfig?.ModelDeploymentName;

        if (string.IsNullOrWhiteSpace(deploymentName))
        {
            Console.Error.WriteLine("WARN: Reading Azure AI model deployment name from deprecated env vars. Add 'modelDeploymentName' to the 'azure' block in providers.json.");
            deploymentName = GetRequiredEnvironmentVariable("AZURE_AI_MODEL_DEPLOYMENT_NAME");
        }

        AIAgent agent = projectClient
            .AsAIAgent(model: deploymentName, instructions: instructions, name: name);

        return agent;
    }

    public static string GetAzureDeploymentName()
    {
        return GetAzureDeploymentNameFromConfig(ProviderLoader.Load());
    }

    internal static string GetAzureDeploymentNameFromConfig(ProvidersFile config)
    {
        AzureProviderConfig? azureConfig = TryGetProviderConfig<AzureProviderConfig>(config, "azure");
        string? deploymentName = !string.IsNullOrWhiteSpace(azureConfig?.ModelDeploymentName)
            ? azureConfig.ModelDeploymentName
            : azureConfig?.Deployment;

        if (string.IsNullOrWhiteSpace(deploymentName))
        {
            Console.Error.WriteLine("WARN: Reading Azure deployment name from deprecated env vars. Add 'modelDeploymentName' or 'deployment' to the 'azure' block in providers.json.");
            deploymentName = Environment.GetEnvironmentVariable("FOUNDRY_MODEL")
                ?? GetRequiredEnvironmentVariable("AZURE_AI_MODEL_DEPLOYMENT_NAME");
        }

        return deploymentName;
    }

    private static string NormalizeAzureOpenAIEndpoint(string endpoint)
    {
        // Portal pages show several endpoint forms; the SDK appends its own path, so longer forms can produce invalid URLs and 404s.
        string normalized = endpoint.Trim();
        string[] suffixes =
        [
            "/openai/v1/responses",
            "/openai/v1",
            "/responses",
            "/openai"
        ];

        while (true)
        {
            string trimmed = normalized.TrimEnd('/');

            if (trimmed.Length != normalized.Length)
            {
                normalized = trimmed;
                continue;
            }

            string? matchedSuffix = suffixes.FirstOrDefault(
                suffix => normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

            if (matchedSuffix is null)
            {
                return normalized;
            }

            normalized = normalized[..^matchedSuffix.Length].TrimEnd('/');
        }
    }

    private static string GetRequiredEnvironmentVariable(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Missing required environment variable '{name}'.");
        }

        return value;
    }
}
