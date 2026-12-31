using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Tests.Api;

internal static partial class ApiFixtureCoverage
{
  private static Dictionary<string, ApiRequest> WithCommunityAgentEndpoints(this Dictionary<string, ApiRequest> registry)
  {
    registry["web.communities.ai-agents.default"] = VouchaApiEndpoints.CommunityAiAgents("test-community");
    registry["web.communities.agent-prompts.default"] = VouchaApiEndpoints.CommunityAgentPrompts("test-community");
    registry["web.communities.classifier-slot.default"] = VouchaApiEndpoints.CommunityClassifierSlot("test-community");
    registry["web.communities.classifier-slot.claim"] = VouchaApiEndpoints.ClaimCommunityClassifierSlot("test-community");
    registry["web.communities.classifier-slot.release"] = VouchaApiEndpoints.ReleaseCommunityClassifierSlot("test-community");
    registry["web.communities.agent-prompts.history.default"] = VouchaApiEndpoints.CommunityAgentPromptHistory("test-community");
    registry["web.communities.automod-simulate.default"] = VouchaApiEndpoints.SimulateCommunityAutomod("test-community", new CommunityAutomodSimulationRequest("prompt-1"));
    return registry;
  }
}
