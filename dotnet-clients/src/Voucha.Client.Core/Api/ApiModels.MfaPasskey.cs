namespace Voucha.Client.Core.Api;

public sealed record MfaPasskeyOptionsResponse(ReAuthPasskeyOptions Options);

public sealed record MfaPasskeyVerifiedResponse(
    NativeSessionToken Dt, NativeSessionToken St, NativeSessionIdentity Session, User User)
{
  internal string RequireMemberId()
  {
    if (User?.Id is not { Length: > 0 } id || Session?.Uid != id || St?.Payload?.Uid != id ||
        string.IsNullOrWhiteSpace(Session.Did) || string.IsNullOrWhiteSpace(Session.Sid) ||
        St.Payload.Sid != Session.Sid || St.Payload.Did != Session.Did || Dt?.Payload?.Did != Session.Did ||
        string.IsNullOrWhiteSpace(Dt.Token) || string.IsNullOrWhiteSpace(St.Token))
      throw new InvalidDataException();
    return id;
  }
}
