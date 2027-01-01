using Voucha.Client.Core.Api;
using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed partial record PostRow
{
  private bool ProofVerified { get; init; }
  public bool ShowProofVerified => ProofVerified && ShowBodyContent;
  public string? ProofVerifiedLabel => ShowProofVerified ? L.Localize(UiMessageKey.SharedProofVerified) : null;

  internal UiText? ExperienceSummaryText { get; init; }
  public string? ExperienceSummary => ShowBodyContent && ExperienceSummaryText is { } summary ? L.Resolve(summary) : null;
  public bool HasExperienceSummary => ExperienceSummary is not null;

  private IReadOnlyList<ExperienceSeriesMember>? SeriesPreview { get; init; }

  // Hidden when the series holds nothing but this post.
  public IReadOnlyList<ExperienceSeriesLinkRow> SeriesLatest =>
      ShowBodyContent && SeriesPreview?.Any(member => member.Id != Id) == true
          ? ExperienceSeriesLinkRow.From(SeriesPreview, L, Id)
          : [];

  internal PostRow WithExperience(Post post) => this with
  {
    ProofVerified = post is { ProofVerified: true, DeletedAt: null, PlaceholderState: null },
    ExperienceSummaryText = ExperienceSummaryPresentation.Card(post),
    SeriesPreview = post.ExperienceSeriesPreview,
  };
}
