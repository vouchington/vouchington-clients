using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class PostInlineImagesContractTests
{
  [Fact]
  public void DetailAcceptsFixturePlacementsAndMissingImages()
  {
    var detail = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.comments.post-detail.default"))!;
    var withoutImages = JsonSerializer.Deserialize<PostResponse>(detail.ToJsonString(), VouchaApiJson.Options)!;
    Assert.Null(withoutImages.Post.Images);
    var placements = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.posts.images.placement.default"))!;
    detail["post"]!["images"] = placements["images"]!.DeepClone();
    var response = JsonSerializer.Deserialize<PostResponse>(detail.ToJsonString(), VouchaApiJson.Options)!;
    var image = Assert.Single(response.Post.Images!);
    Assert.Equal("00000000-0000-7000-8000-000000000803", image.PlacementId);
    Assert.Equal("00000000-0000-7000-8000-000000000802", image.ImageId);
    Assert.Equal(1, image.PlacementRevision);
    var item = detail["post"]!["images"]![0]!.AsObject();
    item.Remove("order_index");
    Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PostResponse>(detail.ToJsonString(), VouchaApiJson.Options));
  }
}
