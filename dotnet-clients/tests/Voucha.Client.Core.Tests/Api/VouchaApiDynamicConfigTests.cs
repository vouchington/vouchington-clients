using System.Text.Json;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class VouchaApiDynamicConfigTests
{
  [Fact]
  public void EndpointsEncodeNamespaceAndPatchOneField()
  {
    var request = VouchaApiEndpoints.UpdateDynamicConfigField(
        "feature flags", "fediverse", DynamicConfigValues.From(false), DynamicConfigValues.From(true));

    Assert.Equal(HttpMethod.Patch, request.Method);
    Assert.Equal("/api/v1/dynamic-config/namespaces/feature%20flags", request.Path);
    var body = Assert.IsType<DynamicConfigPatchBody>(request.Body);
    var value = Assert.IsType<DynamicConfigBooleanValue>(Assert.Single(body.Config).Value);
    Assert.False(value.Value);
    Assert.Equal("fediverse", Assert.Single(body.Expected).Key);
    Assert.True(Assert.IsType<DynamicConfigBooleanValue>(body.Expected["fediverse"]).Value);
  }

  [Fact]
  public void DecodesExplicitMaximumExemption()
  {
    var field = JsonSerializer.Deserialize<DynamicConfigField>("""
        {"name":"limit","type":"integer","description":"Limit","value":5,
         "max_value_exemption":"The effective ceiling is bounded by the configured contribution payload size."}
        """, VouchaApiJson.Options);
    Assert.Equal(
        "The effective ceiling is bounded by the configured contribution payload size.",
        field?.MaxValueExemption);
  }

  [Fact]
  public void AllEightFixturesRoundTripStrictModels()
  {
    var fixtureTypes = new Dictionary<string, Type>
    {
      ["native.feature-flags.default"] = typeof(FeatureFlagsResponse),
      ["native.captcha-config.default"] = typeof(CaptchaConfigResponse),
      ["native.hacker-news-config.default"] = typeof(HackerNewsConfigResponse),
      ["native.dynamic-config.namespaces.developer"] = typeof(DynamicConfigNamespacesResponse),
      ["native.dynamic-config.namespace.typed"] = typeof(DynamicConfigNamespaceResponse),
      ["native.dynamic-config.namespace.string"] = typeof(DynamicConfigNamespaceResponse),
      ["native.dynamic-config.namespace.integer"] = typeof(DynamicConfigNamespaceResponse),
      ["native.dynamic-config.update.changed"] = typeof(DynamicConfigUpdateResponse),
      ["native.dynamic-config.update.no-op"] = typeof(DynamicConfigUpdateResponse),
      ["native.dynamic-config.history.default"] = typeof(DynamicConfigHistoryResponse),
    };

    foreach (var fixture in fixtureTypes)
    {
      var value = JsonSerializer.Deserialize(ApiFixtureLoader.LoadResponse(fixture.Key), fixture.Value, VouchaApiJson.Options);
      Assert.NotNull(value);
    }

    var integerNamespace = JsonSerializer.Deserialize<DynamicConfigNamespaceResponse>(
        ApiFixtureLoader.LoadResponse("native.dynamic-config.namespace.integer"), VouchaApiJson.Options);
    Assert.NotNull(integerNamespace);
    var links = integerNamespace.Namespace.Fields.Single(field => field.Name == "review_experience_links_max_items");
    Assert.Equal(100, links.MaxValue);
    Assert.Null(links.MaxValueExemption);
    var topics = integerNamespace.Namespace.Fields.Single(field => field.Name == "experience_topic_ids_max_items");
    Assert.Equal(5, Assert.IsType<DynamicConfigNumericValue>(topics.Value).Value);
    var stringNamespace = JsonSerializer.Deserialize<DynamicConfigNamespaceResponse>(
        ApiFixtureLoader.LoadResponse("native.dynamic-config.namespace.string"), VouchaApiJson.Options);
    Assert.Null(stringNamespace?.Namespace.Fields.Single(field => field.Name == "request_signing_mode").DefaultValue);
  }
}
