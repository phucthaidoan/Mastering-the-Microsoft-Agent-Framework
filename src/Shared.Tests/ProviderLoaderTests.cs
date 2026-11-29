using MasteringAgentFramework.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasteringAgentFramework.Shared.Tests;

[TestClass]
public class ProviderLoaderTests
{
    [TestMethod]
    public void Load_ReturnsActiveProvider()
    {
        string json = """{"active":"openrouter","providers":{"openrouter":{"apiKey":"sk","model":"openai/gpt-4o"}}}""";
        ProvidersFile result = ProviderLoader.LoadFromJson(json);
        Assert.AreEqual("openrouter", result.Active, ignoreCase: true);
    }

    [TestMethod]
    public void Load_ThrowsWhenJsonMissing()
    {
        Assert.ThrowsException<FileNotFoundException>(
            () => ProviderLoader.LoadFromPath("nonexistent_path.json"));
    }

    [TestMethod]
    public void Load_ThrowsWhenActiveIsUnknown()
    {
        string json = """{"active":"anthropic","providers":{}}""";
        Assert.ThrowsException<NotSupportedException>(
            () => ProviderLoader.LoadFromJson(json));
    }
}
