using Voucha.Client.Core.Api;
using Voucha.Client.Core.Settings;
namespace Voucha.Client.Core.Tests.Settings;

public sealed partial class SettingsViewModelActionsTests
{
  private sealed partial class RecordingSettingsService : ISettingsService
  {
    public Func<bool> PinAccountSession() => PinAccountSessionOverride?.Invoke() ?? (() => true);

    public Func<Func<bool>>? PinAccountSessionOverride { get; set; }

    public int FetchMyIdentityCount { get; private set; }

    public Func<int, Task<MyIdentityResponse>>? FetchMyIdentityOverride { get; set; }

    public int FetchApiKeysCount { get; private set; }

    public string? LastFetchedUserId { get; private set; }

    public int CancelMembershipCount { get; private set; }

    public int RevokeAuthSessionsCount { get; private set; }

    public Func<Task>? DeleteAuthSessionOverride { get; set; }

    public Func<Task>? RevokeAuthSessionsOverride { get; set; }

    public Func<Task<DeleteUserResponse>>? DeleteUserOverride { get; set; }

    public string? LastCreatedUserDataRequestUserId { get; private set; }

    public string? LastCreatedApiKeyLabel { get; private set; }

    public string? LastCreatedApiKeyType { get; private set; }

    public int? LastCreatedApiKeyLifetimeDays { get; private set; }

    public IReadOnlyList<string> UserRoles { get; set; } = ["member"];

    public System.Net.HttpStatusCode? RotateStatus { get; set; }

    public string? LastRotatedApiKeyId { get; private set; }

    public int RotateApiKeyCount { get; private set; }

    public Func<Task<ApiKeyCreationResponse>>? CreateApiKeyOverride { get; set; }

    public ApiKey? RotatedApiKey { get; private set; }

    public Func<int, Task<ApiKeyListResponse>>? FetchApiKeysOverride { get; set; }

    public Func<string, Task<ApiKeyCreationResponse>>? RotateApiKeyOverride { get; set; }

    public string? LastDeletedApiKeyId { get; private set; }

    public string? LastDeletedPushSubscriptionId { get; private set; }

    public int DeleteUserCallCount { get; private set; }

    public string? LastDeletedUserId { get; private set; }

    public Func<long?>? LastDeletionBinding { get; private set; }

    public string? LastDeletedAuthSessionId { get; private set; }

    public UpdateUserPrivacyBody? LastPrivacyUpdateBody { get; private set; }

    public MembershipCheckoutBody? LastCheckoutBody { get; private set; }

    public MembershipPortalBody? LastPortalBody { get; private set; }

    public UserDataRequestResponse? UserDataRequestResult { get; set; } = CreateDataRequest();
    public string? UserUiLocale { get; set; } = "en";

    public Task<MyIdentityResponse> FetchMyIdentityAsync(CancellationToken cancellationToken = default)
    {
      FetchMyIdentityCount++;
      if (FetchMyIdentityOverride is { } fetch) return fetch(FetchMyIdentityCount);
      return Task.FromResult(CreateIdentity());
    }

    public Func<UpdateMyIdentityBody, Task<MyIdentityResponse>>? UpdateIdentityOverride { get; set; }

    public Task<MyIdentityResponse> UpdateMyIdentityAsync(
        UpdateMyIdentityBody body,
        CancellationToken cancellationToken = default) =>
        UpdateIdentityOverride?.Invoke(body) ?? Task.FromResult(CreateIdentity());

    public Task<MyProfileResponse> FetchMyProfileAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateProfile());

    public Task<MyProfileResponse> UpdateMyProfileAsync(
        string markdown,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateProfile());

    public Task<AuthSessionListResponse> FetchAuthSessionsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AuthSessionListResponse([CreateSession()], new PageInfo(null, false, null)));

    public Task DeleteAuthSessionAsync(string id, CancellationToken cancellationToken = default)
    {
      LastDeletedAuthSessionId = id;
      return DeleteAuthSessionOverride?.Invoke() ?? Task.CompletedTask;
    }

    public Task RevokeAuthSessionsAsync(CancellationToken cancellationToken = default)
    {
      RevokeAuthSessionsCount++;
      return RevokeAuthSessionsOverride?.Invoke() ?? Task.CompletedTask;
    }

    public Task<UserResponse> FetchUserAsync(
        string idOrSlug,
        bool includeBio = false,
        CancellationToken cancellationToken = default)
    {
      LastFetchedUserId = idOrSlug;
      return Task.FromResult(CreateUser());
    }

    public Task<UserResponse> UpdateUserAsync(
        string idOrSlug,
        UpdateUserPrivacyBody body,
        CancellationToken cancellationToken = default)
    {
      LastPrivacyUpdateBody = body;
      return Task.FromResult(CreateUser());
    }

    public Task<UserDataRequestResponse?> FetchUserDataRequestAsync(
        string idOrSlug,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<UserDataRequestResponse?>(UserDataRequestResult);

    public Task<UserDataRequestCreationResponse> CreateUserDataRequestAsync(
        string idOrSlug,
        CancellationToken cancellationToken = default)
    {
      LastCreatedUserDataRequestUserId = idOrSlug;
      return Task.FromResult(new UserDataRequestCreationResponse(
          "request-1",
          "ready",
          DateTimeOffset.Parse("2026-07-01T16:00:00-07:00"),
          DateTimeOffset.Parse("2027-07-08T16:00:00-07:00")));
    }

    public Task<DeleteUserResponse> DeleteUserAsync(
        string idOrSlug,
        Func<long?> bindConfirmedSession,
        CancellationToken cancellationToken = default)
    {
      DeleteUserCallCount++;
      LastDeletedUserId = idOrSlug;
      LastDeletionBinding = bindConfirmedSession;
      return DeleteUserOverride?.Invoke() ?? Task.FromResult(new DeleteUserResponse(true));
    }

    public Task<ApiKeyListResponse> FetchApiKeysAsync(CancellationToken cancellationToken = default)
    {
      FetchApiKeysCount++;
      if (FetchApiKeysOverride is { } fetch) return fetch(FetchApiKeysCount);
      return Task.FromResult(new ApiKeyListResponse([RotatedApiKey ?? CreateApiKey()], new PageInfo(null, false, null)));
    }

    public Task<ApiKeyCreationResponse> CreateApiKeyAsync(
        string label,
        string type,
        IReadOnlyList<string> permissions,
        CancellationToken cancellationToken = default)
    {
      LastCreatedApiKeyLabel = label;
      LastCreatedApiKeyType = type;
      LastCreatedApiKeyPermissions = permissions;
      if (CreateApiKeyOverride is { } create) return create();
      return Task.FromResult(new ApiKeyCreationResponse(CreateApiKey(), "raw-key"));
    }

    public Task<ApiKeyCreationResponse> CreateApiKeyAsync(
        string label, string type, IReadOnlyList<string> permissions, int? lifetimeDays,
        CancellationToken cancellationToken = default)
    {
      LastCreatedApiKeyLifetimeDays = lifetimeDays;
      return CreateApiKeyAsync(label, type, permissions, cancellationToken);
    }

    public Task<ApiKeyCreationResponse> RotateApiKeyAsync(string id, CancellationToken cancellationToken = default)
    {
      RotateApiKeyCount++;
      LastRotatedApiKeyId = id;
      if (RotateApiKeyOverride is { } rotate) return rotate(id);
      if (RotateStatus is { } status)
      {
        throw new VouchaApiException(status, null);
      }
      RotatedApiKey = CreateApiKey() with { Id = "replacement" };
      return Task.FromResult(new ApiKeyCreationResponse(RotatedApiKey, "replacement-raw"));
    }

    public Task DeleteApiKeyAsync(string id, CancellationToken cancellationToken = default)
    {
      LastDeletedApiKeyId = id;
      return Task.CompletedTask;
    }

    public Task<ProfileLinkListResponse> FetchProfileLinksAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new ProfileLinkListResponse([], new PageInfo(null, false, null)));

    public Task<ProfileLinkResponse> CreateProfileLinkAsync(
        CreateProfileLinkBody body,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ProfileLinkResponse(CreateProfileLink()));

    public Task<ProfileLinkListResponse> ReorderProfileLinksAsync(
        ReorderProfileLinksBody body,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ProfileLinkListResponse([], new PageInfo(null, false, null)));

    public Task<ProfileLinkResponse> UpdateProfileLinkAsync(
        string id,
        UpdateProfileLinkBody body,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ProfileLinkResponse(CreateProfileLink()));

    public Task DeleteProfileLinkAsync(string id, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<MembershipResponse?> FetchMembershipAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<MembershipResponse?>(new MembershipResponse(CreateMembership()));

    public Task<MembershipPlansResponse> FetchMembershipPlansAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult(
            new MembershipPlansResponse(
                [new MembershipCatalogProduct(
                    "sku-1",
                    "pro",
                    "month",
                    [new MembershipCatalogProvider(
                        "stripe",
                        "test",
                        "voucha-web",
                        "price-1",
                        null,
                        null,
                        null,
                        new Money(1500, "usd"))])]));

    public Task<CheckoutSessionResponse> CreateMembershipCheckoutSessionAsync(
        MembershipCheckoutBody body,
        CancellationToken cancellationToken = default)
    {
      LastCheckoutBody = body;
      return Task.FromResult(new CheckoutSessionResponse(new CheckoutSession("checkout-1", new Uri("https://checkout"))));
    }

    public Task<PortalSessionResponse> CreateMembershipPortalSessionAsync(
        MembershipPortalBody body,
        CancellationToken cancellationToken = default)
    {
      LastPortalBody = body;
      return Task.FromResult(new PortalSessionResponse(new PortalSession(new Uri("https://portal"))));
    }

    public Task CancelMembershipAsync(CancellationToken cancellationToken = default)
    {
      CancelMembershipCount++;
      return Task.CompletedTask;
    }

    public Task<WebPushSubscriptionListResponse> FetchPushSubscriptionsAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new WebPushSubscriptionListResponse([CreatePushSubscription()], new PageInfo(null, false, null)));

    public Task DeletePushSubscriptionAsync(string id, CancellationToken cancellationToken = default)
    {
      LastDeletedPushSubscriptionId = id;
      return Task.CompletedTask;
    }

  }
}
