using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public enum PostDeletionOutcome
{
  Deleted,
  RemovedFromCommunity,
}

public sealed record PostDeletionResponse([property: JsonRequired] PostDeletionOutcome Outcome);
