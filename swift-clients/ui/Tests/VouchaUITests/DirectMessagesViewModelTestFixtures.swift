import Foundation

enum DirectMessagesTestJSON {
    static func decode<T: Decodable>(_ json: String) throws -> T {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        return try decoder.decode(T.self, from: Data(json.utf8))
    }

    static func array(_ values: [String]) -> String {
        "[" + values.map { "\"\($0)\"" }.joined(separator: ",") + "]"
    }

    static func string(_ value: String?) -> String {
        guard let value else { return "null" }
        return "\"\(value)\""
    }

    static func date(_ value: String) -> Date {
        ISO8601DateFormatter().date(from: value)!
    }

    static var participantAdded: Data {
        let member = """
        {"id":"participant-user-2","conversation_id":"conversation-1","user_id":"user-2","role":"member",
         "created_at":"2026-01-01T00:00:00Z","removed_at":null,"username":"bob","profile_image_id":null}
        """
        return Data("""
        {"participant":\(member),"participants":[
          {"id":"participant-owner","conversation_id":"conversation-1","user_id":"user-1","role":"owner",
           "created_at":"2026-01-01T00:00:00Z","removed_at":null,"username":"alice","profile_image_id":null},
          \(member)]}
        """.utf8)
    }

    static func ownerParticipantsPage(conversationId: String, ownerUserId: String) -> Data {
        Data(
            """
            {
              "results": [
                {
                  "id": "participant-owner",
                  "conversation_id": "\(conversationId)",
                  "user_id": "\(ownerUserId)",
                  "role": "owner",
                  "created_at": "2026-01-01T00:00:00Z",
                  "removed_at": null,
                  "username": "alice",
                  "profile_image_id": null
                }
              ],
              "page_info": {
                "has_next_page": false,
                "end_cursor": null,
                "start_cursor": null
              }
            }
            """.utf8
        )
    }
}

extension DirectMessagesViewModelTests {
    func directMessageJSON(conversationId: String, id: String, bodyText: String) -> String {
        """
        {
          "id": "\(id)",
          "conversation_id": "\(conversationId)",
          "body_text": "\(bodyText)",
          "created_by_id": "user-1",
          "sender_username": "alice",
          "created_at": "2026-01-01T00:00:00Z",
          "updated_at": "2026-01-01T00:00:00Z",
          "deleted_at": null
        }
        """
    }

    func directMessageResponseData(conversationId: String, id: String, bodyText: String) -> Data {
        Data(
            """
            {
              "message": \(directMessageJSON(conversationId: conversationId, id: id, bodyText: bodyText))
            }
            """.utf8
        )
    }

    func conversationJSON(id: String) -> String {
        """
        {
          "id": "\(id)",
          "channel_type": null,
          "title": "Support follow-up",
          "created_at": "2026-01-01T00:00:00Z",
          "created_by_id": "user-1",
          "updated_at": "2026-01-02T00:00:00Z",
          "participant_usernames": ["alice", "bob"],
          "participant_add_policy": "all_members"
        }
        """
    }

    func policyResponseData() -> Data {
        Data(
            """
            {
              "participant_add_policy": "all_members"
            }
            """.utf8
        )
    }

}
