using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed class StaffProofViewModel
{
  private readonly Post post;
  private readonly ISessionStore session;
  private readonly VouchaApiClient client;
  private readonly (string? AccountId, long Epoch) owner;
  private readonly JsonArray facts;
  private IReadOnlyList<UiText>? experience;
  private bool closed;
  private string? savedToken;

  private StaffProofViewModel(Post post, ISessionStore session, VouchaApiClient client)
  {
    this.post = post;
    this.session = session;
    this.client = client;
    owner = session.Current.MemberBinding;
    facts = RenderedFacts(post);
  }

  public static StaffProofViewModel? ForPost(Post? post, ISessionStore session, VouchaApiClient client)
  {
    ArgumentNullException.ThrowIfNull(session);
    ArgumentNullException.ThrowIfNull(client);
    return post is { DeletedAt: null, PostType: not (null or "comment" or "topic_recommendation") } &&
      !CommentPlaceholder.IsPlaceholder(post) && Administrator(session.Current) ? new(post, session, client) : null;
  }

  private static bool Administrator(SessionSnapshot viewer) =>
      !viewer.IsStaffMfaRequired && viewer.Identity is { SuspendedAt: null, Id.Length: > 0 } user &&
      user.Roles?.Contains("administrator", StringComparer.Ordinal) == true;

  private static JsonArray RenderedFacts(Post post)
  {
    var ratings = (post.ReviewTopicRatings ?? []).OrderBy(r => r.TopicId, StringComparer.Ordinal)
        .Select(r => new { topic_id = r.TopicId, rating = r.Rating });
    var details = post.StructuredData?.ReceivedFields is { } fields
        ? JsonSerializer.SerializeToNode(fields, VouchaApiJson.Options)
        : JsonSerializer.SerializeToNode(post.StructuredData, VouchaApiJson.Options);
    var array = new JsonArray(details,
        JsonSerializer.SerializeToNode(ratings, VouchaApiJson.Options));
    if (!string.IsNullOrEmpty(post.ExperienceTemplateKey)) array.Add(post.ExperienceTemplateKey);
    return array;
  }

  public IReadOnlyList<UiText> Experience => Active ? experience ?? [] : [];
  public IReadOnlyList<ReviewRating> Ratings => Active ? post.ReviewTopicRatings ?? [] : [];
  public bool Active => !closed && owner == session.Current.MemberBinding && Administrator(session.Current);
  public bool Matches(Post? current) => Active && current is not null && current == post && JsonNode.DeepEquals(facts, RenderedFacts(current));
  public PostProofStatus? Status { get; private set; }
  public UiMessageKey? Message { get; private set; }
  public bool Busy { get; private set; }
  public bool CanDownload => Active && !Busy && Status is { HasProof: true } status && Guid.TryParseExact(status.ProofId, "D", out _);
  public bool MayVerify => CanDownload && experience is not null && post.CreatedById != owner.AccountId && Status is { CanVerify: true, ProofVerified: false };
  public bool NeedsRefresh => MayVerify && !FactsMatch(Status!);
  public bool CanVerify => MayVerify && !NeedsRefresh && savedToken == Status!.ProofId;

  private bool FactsMatch(PostProofStatus status)
  {
    try { return status.ProofFacts is { } json && JsonNode.DeepEquals(facts, JsonNode.Parse(json)); }
    catch (JsonException) { return false; }
  }

  public void RejectPreview()
  {
    if (!Active) return;
    savedToken = null;
    Status = null;
    Message = UiMessageKey.SharedProofLoadFailed;
  }

  public void Close()
  {
    closed = true;
    savedToken = null;
    Status = null;
    Message = null;
  }

  private async Task ReadAsync()
  {
    Status = null;
    var request = VouchaApiEndpoints.PostProof(post.Id) with { ExpectedSessionEpoch = owner.Epoch };
    var status = await client.SendAsync<PostProofStatus>(request).ConfigureAwait(true);
    if (Active) Status = status;
  }

  public Task LoadAsync() => RunAsync(async () =>
  {
    experience = null;
    await ReadAsync().ConfigureAwait(true);
    if (!Active || Status?.HasProof != true) return;
    // Referral summaries only have slugs for a subset of claims. Keep names scoped to these immutable facts.
    var names = new Dictionary<string, string>(StringComparer.Ordinal);
    if (post.StructuredData?.TopicIds is { } ids)
    {
      if (ids.Count > 5) return;
      foreach (var id in ids)
      {
        if (!Active || !Guid.TryParseExact(id, "D", out _) || names.ContainsKey(id)) return;
        var request = VouchaApiEndpoints.Topic(id) with { ExpectedSessionEpoch = owner.Epoch };
        var topic = (await client.SendAsync<TopicResponse>(request).ConfigureAwait(true)).Topic;
        if (!Active) return;
        if (topic?.Id != id || string.IsNullOrWhiteSpace(topic.Name)) throw new JsonException();
        names.Add(id, topic.Name);
      }
    }
    experience = StaffProofExperience.Rows(post, facts[0], names);
  }, UiMessageKey.SharedProofLoadFailed);

  public Task DownloadAsync(Func<byte[], Func<bool>, Task<bool>> save)
  {
    if (!CanDownload) return Task.CompletedTask;
    var token = Status!.ProofId!;
    return RunAsync(async () =>
    {
      var bytes = await client.DownloadProofAsync(post.Id, token, owner.Epoch).ConfigureAwait(true);
      if (!Active || !await save(bytes, () => Active).ConfigureAwait(true) || !Active) return;
      await ReadAsync().ConfigureAwait(true);
      if (Status?.ProofId == token && FactsMatch(Status)) savedToken = token;
    }, UiMessageKey.SharedProofLoadFailed);
  }

  public Task VerifyAsync(Func<Task> refresh)
  {
    if (!CanVerify) return Task.CompletedTask;
    var token = savedToken!;
    return RunAsync(async () =>
    {
      await ReadAsync().ConfigureAwait(true);
      if (!Active || Status is not { ProofVerified: false, HasProof: true, CanVerify: true } ||
          Status.ProofId != token || !FactsMatch(Status)) return;
      await client.VerifyProofAsync(post.Id, token, owner.Epoch).ConfigureAwait(true);
      if (!Active) return;
      Status = null;
      await refresh().ConfigureAwait(true);
      if (Active) await ReadAsync().ConfigureAwait(true);
    }, UiMessageKey.SharedProofUpdateFailed);
  }

  [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031:Do not catch general exception types",
      Justification = "File paths, evidence and server errors are private.")]
  private async Task RunAsync(Func<Task> action, UiMessageKey failure)
  {
    if (!Active || Busy) return;
    Busy = true;
    savedToken = null;
    Message = null;
    try { await action().ConfigureAwait(true); }
    catch (Exception)
    {
      if (!Active) return;
      Status = null;
      Message = failure;
    }
    finally { Busy = false; }
  }
}
