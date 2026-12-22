using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Chat;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed partial class VouchaApiEndpointParityTests
{
  [Theory]
  [MemberData(nameof(ChatSupportEndpointCases))]
  public void ChatSupportEndpointsMirrorSwiftRoutes(
      string name,
      ApiRequest request,
      HttpMethod method,
      string path,
      IReadOnlyDictionary<string, string> query,
      bool hasBody)
  {
    AssertEndpoint(name, request, method, path, query, hasBody);
    if (name == "createClientGeneratedChat")
    {
      var body = JsonSerializer.SerializeToElement(request.Body);
      Assert.Equal("windows_foundry", body.GetProperty("model_provider").GetString());
      Assert.Equal("windows-system-language-model", body.GetProperty("model_name").GetString());
    }
  }

  public static IEnumerable<object[]> ChatSupportEndpointCases()
  {
    yield return Case("myChatConversations", VouchaApiEndpoints.MyChatConversations("cursor-8", 19), HttpMethod.Get, "/api/v1/my/conversations", Query(("limit", "19"), ("after", "cursor-8")));
    yield return Case("createChatConversation", VouchaApiEndpoints.CreateChatConversation(new CreateChatConversationBody("Title")), HttpMethod.Post, "/api/v1/conversations", Query(), hasBody: true);
    yield return Case("myChatConversationMessages", VouchaApiEndpoints.MyChatConversationMessages("conversation-1"), HttpMethod.Get, "/api/v1/my/conversations/conversation-1/messages", Query());
    yield return Case("updateChatConversationTitle", VouchaApiEndpoints.UpdateChatConversationTitle("conversation-1", new UpdateChatConversationTitleBody("Updated")), HttpMethod.Patch, "/api/v1/my/conversations/conversation-1", Query(), hasBody: true);
    yield return Case("deleteChatConversation", VouchaApiEndpoints.DeleteChatConversation("conversation-1"), HttpMethod.Delete, "/api/v1/my/conversations/conversation-1", Query());
    yield return Case(
      "createClientGeneratedChat",
      VouchaApiEndpoints.CreateClientGeneratedChat(
        "conversation-1",
        new CreateClientGeneratedChatBody(
            "Hello", "Hi", "windows_foundry",
            "0198ffff-0001-7000-8000-000000000001",
            "0198ffff-0001-7000-8000-000000000002",
            LocalChatProviderIds.WindowsSystemLanguageModel)),
      HttpMethod.Post,
      "/api/v1/conversations/conversation-1/client-generated-chat",
      Query(),
      hasBody: true);
  }
}
