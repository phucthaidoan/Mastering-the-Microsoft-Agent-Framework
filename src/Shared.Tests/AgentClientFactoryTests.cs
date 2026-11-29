using System.Text.Json;
using MasteringAgentFramework.Shared;
using Microsoft.Extensions.AI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasteringAgentFramework.Shared.Tests;

[TestClass]
public class AgentClientFactoryTests
{
    [TestMethod]
    public void CreateChatClient_OpenRouter_ReturnsIChatClient()
    {
        string json = """{"active":"openrouter","providers":{"openrouter":{"apiKey":"sk-or-test","model":"openai/gpt-4o"}}}""";
        ProvidersFile config = ProviderLoader.LoadFromJson(json);
        IChatClient client = AgentClientFactory.CreateChatClientFromConfig(config);
        Assert.IsNotNull(client);
    }

    [TestMethod]
    public void CreateChatClient_Cloudflare_ReturnsIChatClient()
    {
        string json = """{"active":"cloudflare","providers":{"cloudflare":{"accountId":"acc123","apiKey":"tok","model":"@cf/meta/llama-3.3-70b-instruct-fp8-fast"}}}""";
        ProvidersFile config = ProviderLoader.LoadFromJson(json);
        IChatClient client = AgentClientFactory.CreateChatClientFromConfig(config);
        Assert.IsNotNull(client);
    }

    [TestMethod]
    public void CreateChatClient_UnknownProvider_ThrowsNotSupportedException()
    {
        ProvidersFile config = new("unknown", new Dictionary<string, JsonElement>());
        Assert.ThrowsException<NotSupportedException>(
            () => AgentClientFactory.CreateChatClientFromConfig(config));
    }

    [TestMethod]
    public void CreateChatClient_AzureMissingBlockAndNoEnvVars_ThrowsInvalidOperationException()
    {
        string? prevEndpoint = Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT");
        string? prevDeployment = Environment.GetEnvironmentVariable("AZURE_OPENAI_DEPLOYMENT");
        try
        {
            Environment.SetEnvironmentVariable("AZURE_OPENAI_ENDPOINT", null);
            Environment.SetEnvironmentVariable("AZURE_OPENAI_DEPLOYMENT", null);

            string json = """{"active":"azure","providers":{}}""";
            ProvidersFile config = ProviderLoader.LoadFromJson(json);

            Assert.ThrowsException<InvalidOperationException>(
                () => AgentClientFactory.CreateChatClientFromConfig(config));
        }
        finally
        {
            Environment.SetEnvironmentVariable("AZURE_OPENAI_ENDPOINT", prevEndpoint);
            Environment.SetEnvironmentVariable("AZURE_OPENAI_DEPLOYMENT", prevDeployment);
        }
    }

    [TestMethod]
    public void CreateChatClient_AzureJsonConfigWinsOverEnvVars()
    {
        string? prevEndpoint = Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT");
        string? prevDeployment = Environment.GetEnvironmentVariable("AZURE_OPENAI_DEPLOYMENT");
        try
        {
            Environment.SetEnvironmentVariable("AZURE_OPENAI_ENDPOINT", "not-a-valid-uri");
            Environment.SetEnvironmentVariable("AZURE_OPENAI_DEPLOYMENT", "env-deployment");

            string json = """{"active":"azure","providers":{"azure":{"endpoint":"https://json-resource.openai.azure.com","deployment":"json-deployment"}}}""";
            ProvidersFile config = ProviderLoader.LoadFromJson(json);

            IChatClient client = AgentClientFactory.CreateChatClientFromConfig(config);
            Assert.IsNotNull(client);
        }
        finally
        {
            Environment.SetEnvironmentVariable("AZURE_OPENAI_ENDPOINT", prevEndpoint);
            Environment.SetEnvironmentVariable("AZURE_OPENAI_DEPLOYMENT", prevDeployment);
        }
    }
}
