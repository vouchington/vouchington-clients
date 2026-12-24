namespace Voucha.Client.Core.Api;

public static partial class VouchaApiEndpoints
{
  public static ApiRequest MyExperienceSeries(string? after = null) =>
      Get("/api/v1/my/experience-series", Query(("limit", 25), ("after", after)));

  public static ApiRequest RemoveExperienceSeriesRelationship(string id, string predicate) =>
      new(HttpMethod.Delete, $"/api/v1/my/experience-series/{Path(id)}/{Path(predicate)}");
}
