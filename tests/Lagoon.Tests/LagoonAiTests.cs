using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class LagoonAiTests
{
    [Fact]
    public void ServerErrorReadsFriendlyMessage()
    {
        var msg = CustomAi.ServerError("{\"error\":{\"message\":\"Дневной лимит Lagoon AI на сегодня исчерпан — попробуйте завтра, лимит сбрасывается ночью.\"}}");
        Assert.Contains("лимит", msg);
    }

    [Fact]
    public void ServerErrorIgnoresGarbage()
    {
        Assert.Null(CustomAi.ServerError("not json"));
        Assert.Null(CustomAi.ServerError("{}"));
        Assert.Null(CustomAi.ServerError("{\"error\":{\"message\":\"\"}}"));
    }

    [Fact]
    public void LagoonEndpointNormalizes()
    {
        Assert.EndsWith("/v1/chat/completions", CustomAi.NormalizeEndpoint(CustomAi.LagoonAiUrl));
    }
}
