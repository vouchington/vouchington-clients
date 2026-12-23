using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Agent;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Agent;

public sealed partial class MemberMcpSessionTests
{
  private const string BioArguments = """{"option":"bio","arguments":{}}""";
  private const string HostnameArguments = """{"query":"example"}""";
  private const string HostnameResult =
      """{"success":true,"results":[],"page_info":{"has_next_page":false,"start_cursor":"","end_cursor":""}}""";

  [Fact]
  public async Task PublishedMergedAndDirectToolsSendTheirArgumentsAndValidateTheirOwnOutput()
  {
    var factory = new FakeFactory { Catalog = ProducerCatalog() };
    using var session = new MemberMcpSession(new FakeSessionStore("account-a"), new FakeStore(), factory);
    await session.ConnectAsync(TestContext.Current.CancellationToken);
    var snapshot = Assert.IsType<MemberMcpConnectedSnapshot>(session.ConnectedSnapshot());
    var bridge = new MemberMcpToolBridge(snapshot.Catalog);
    var bioResult = BioResult();

    Task<string> Call(string name, string arguments, string structured)
    {
      factory.Connections[0].ToolResult =
          MemberMcpOutputContractTests.Result(JsonSerializer.Deserialize<JsonElement>(structured));
      return bridge.ExecuteAsync(name, arguments, session, snapshot, TestContext.Current.CancellationToken);
    }

    await Call("read_my_profile", BioArguments, bioResult);
    await Call("read_hostnames", HostnameArguments, HostnameResult);
    Assert.Equal(2, factory.Connections[0].ToolCalls);
    await Assert.ThrowsAsync<InvalidDataException>(() => Call("read_my_profile", BioArguments, HostnameResult));
    await Assert.ThrowsAsync<InvalidDataException>(() => Call("read_hostnames", HostnameArguments, bioResult));
  }

  [Theory]
  [InlineData("read_my_profile", """{"option":"unknown","arguments":{}}""")]
  [InlineData("read_my_profile", """{"option":"bio","arguments":{"cards_limit":1}}""")]
  [InlineData("read_community", """{"option":"details","arguments":{"community_id":"one","item_type":"topic"}}""")]
  [InlineData("read_hostnames", """{"option":"list","arguments":{}}""")]
  public void PublishedToolsRejectUnknownOptionsAndAnotherOptionsArguments(string name, string arguments)
  {
    var bridge = new MemberMcpToolBridge(ProducerCatalog());
    Assert.Throws<InvalidDataException>(() => bridge.Validate(name, arguments));
  }

  [Theory]
  [InlineData("read_my_profile", """{"option":"overview","arguments":{"cards_limit":1}}""")]
  [InlineData("read_community", """{"option":"list_items","arguments":{"community_id":"one","item_type":"topic"}}""")]
  [InlineData("read_community", """{"option":"pinned_posts","arguments":{"community_id":"one"}}""")]
  [InlineData("discover_communities", """{"q":"travel"}""")]
  public void PublishedToolsAcceptTheirOwnArguments(string name, string arguments) =>
      new MemberMcpToolBridge(ProducerCatalog()).Validate(name, arguments);

  [Theory]
  [InlineData("root-oneOf")]
  [InlineData("untitled-arguments")]
  [InlineData("unknown-title")]
  [InlineData("repeated-title")]
  [InlineData("uncovered-option")]
  [InlineData("empty-enum")]
  [InlineData("repeated-enum")]
  [InlineData("optional-arguments")]
  [InlineData("open-envelope")]
  [InlineData("untyped-arguments")]
  public void MalformedPublishedEnvelopeFailsTheCatalog(string mutation)
  {
    var tool = JsonNode.Parse(ProducerCatalog().GetProperty("tools").EnumerateArray()
        .Single(item => item.GetProperty("name").GetString() == "read_my_profile").GetRawText())!.AsObject();
    var input = tool["inputSchema"]!.AsObject();
    var choices = input["properties"]!["option"]!["enum"]!.AsArray();
    var branches = input["properties"]!["arguments"]!["anyOf"]!.AsArray();
    switch (mutation)
    {
      case "root-oneOf":
        var branch = input.DeepClone().AsObject();
        branch.Remove("$defs");
        input.Remove("properties");
        input["oneOf"] = new JsonArray(branch);
        break;
      case "untitled-arguments": branches[1]!.AsObject().Remove("title"); break;
      case "unknown-title": branches[1]!["title"] = "unknown"; break;
      case "repeated-title": branches[1]!["title"] = "bio"; break;
      case "uncovered-option": branches[0]!["title"] = "bio"; break;
      case "empty-enum": choices.Clear(); break;
      case "repeated-enum": choices.Add("bio"); break;
      case "optional-arguments": input["required"] = new JsonArray("option"); break;
      case "open-envelope": input["additionalProperties"] = true; break;
      default: input["properties"]!["arguments"] = new JsonObject(); break;
    }
    using var catalog = JsonDocument.Parse(new JsonObject { ["tools"] = new JsonArray(tool) }.ToJsonString());
    Assert.Throws<InvalidDataException>(() => new MemberMcpToolBridge(catalog.RootElement));
  }

  private static string BioResult()
  {
    using var fixtures = JsonDocument.Parse(File.ReadAllText(ContractPaths.ApiFixture("mcp-results.json")));
    return fixtures.RootElement.GetProperty("cases").EnumerateArray()
        .Single(row => row.GetProperty("id").GetString() == "native.mcp.read-my-profile.bio")
        .GetProperty("structuredContent").GetRawText();
  }
}
