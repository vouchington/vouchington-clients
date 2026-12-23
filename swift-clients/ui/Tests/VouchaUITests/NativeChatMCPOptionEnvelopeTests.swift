import Foundation
import VouchaAPI
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class NativeChatMCPOptionEnvelopeTests: NativeRouteSurfaceViewModelTestCase {
    private let bioArguments = #"{"option":"bio","arguments":{}}"#
    private let hostnameArguments = #"{"query":"example"}"#
    private let hostnameResult =
        #"{"success":true,"results":[],"page_info":{"has_next_page":false,"start_cursor":"","end_cursor":""}}"#

    func testPublishedMergedAndDirectToolsSendTheirArgumentsAndValidateTheirOwnOutput() async throws {
        let service = BridgeMCPService()
        service.catalog = try NativeChatMCPHTTPFixture.publishedCatalog()
        let session = NativeChatMCPAgentSession(service: service)
        await session.useAccount("member-a")
        try await session.connect()
        let snapshot = try XCTUnwrap(session.connectedSnapshot())
        let bridge = try NativeChatMCPToolBridge(catalog: snapshot.catalog)
        let bioResult = try bioStructuredContent()

        func call(_ name: String, _ arguments: String, returning structured: String) async throws {
            service.toolResult = try JSONDecoder().decode(MemberMCPClient.ToolResult.self, from: Data(
                "{\"content\":[],\"structuredContent\":\(structured),\"isError\":false}".utf8
            ))
            _ = try await bridge.execute(
                name: name, rawArguments: arguments, session: session,
                accountId: snapshot.accountId, revision: snapshot.revision
            )
        }

        try await call("read_my_profile", bioArguments, returning: bioResult)
        XCTAssertEqual(service.lastArguments?.count, 2)
        try await call("read_hostnames", hostnameArguments, returning: hostnameResult)
        XCTAssertEqual(service.lastArguments?.count, 1)
        XCTAssertNil(service.lastArguments?["option"])
        for (name, arguments, wrong) in [
            ("read_my_profile", bioArguments, hostnameResult),
            ("read_hostnames", hostnameArguments, bioResult)
        ] {
            do {
                try await call(name, arguments, returning: wrong)
                XCTFail("\(name) accepted another tool's output")
            } catch NativeChatMCPToolBridge.Failure.invalidOutput {}
        }
    }

    func testPublishedToolsCheckArgumentsAgainstTheChosenOption() throws {
        let bridge = try NativeChatMCPToolBridge(catalog: NativeChatMCPHTTPFixture.publishedCatalog())
        for (name, arguments) in [
            ("read_my_profile", #"{"option":"overview","arguments":{"cards_limit":1}}"#),
            ("read_community", #"{"option":"list_items","arguments":{"community_id":"one","item_type":"topic"}}"#),
            ("read_community", #"{"option":"pinned_posts","arguments":{"community_id":"one"}}"#),
            ("discover_communities", #"{"q":"travel"}"#)
        ] {
            XCTAssertNoThrow(try bridge.validate(name: name, rawArguments: arguments), arguments)
        }
        for (name, arguments) in [
            ("read_my_profile", #"{"option":"unknown","arguments":{}}"#),
            ("read_my_profile", #"{"option":"bio","arguments":{"cards_limit":1}}"#),
            ("read_community", #"{"option":"details","arguments":{"community_id":"one","item_type":"topic"}}"#),
            ("read_hostnames", #"{"option":"list","arguments":{}}"#)
        ] {
            XCTAssertThrowsError(try bridge.validate(name: name, rawArguments: arguments), arguments)
        }
    }

    func testMalformedPublishedEnvelopeFailsTheCatalog() throws {
        for mutation in Mutation.allCases {
            let tool = try mutated(mutation)
            let catalog = try DecodedJSONValue(
                exactJSONData: JSONSerialization.data(withJSONObject: ["tools": [tool]])
            )
            XCTAssertThrowsError(try NativeChatMCPToolBridge(catalog: catalog), "\(mutation)")
        }
    }

    private enum Mutation: CaseIterable {
        case rootOneOf, untitledArguments, unknownTitle, repeatedTitle, uncoveredOption
        case emptyEnum, repeatedEnum, optionalArguments, openEnvelope, untypedArguments
    }

    private func mutated(_ mutation: Mutation) throws -> [String: Any] {
        let manifest = try NativeChatMCPHTTPFixture.load("mcp.json")
        let servers = try XCTUnwrap(manifest["servers"] as? [[String: Any]])
        let server = try XCTUnwrap(servers.first { $0["name"] as? String == "voucha-user-mcp" })
        var tool = try XCTUnwrap(XCTUnwrap(server["tools"] as? [[String: Any]])
            .compactMap { $0["tool"] as? [String: Any] }
            .first { $0["name"] as? String == "read_my_profile" })
        var input = try XCTUnwrap(tool["inputSchema"] as? [String: Any])
        var properties = try XCTUnwrap(input["properties"] as? [String: Any])
        var option = try XCTUnwrap(properties["option"] as? [String: Any])
        var arguments = try XCTUnwrap(properties["arguments"] as? [String: Any])
        var branches = try XCTUnwrap(arguments["anyOf"] as? [[String: Any]])
        let names = try XCTUnwrap(option["enum"] as? [String])
        switch mutation {
        case .untitledArguments: branches[1].removeValue(forKey: "title")
        case .unknownTitle: branches[1]["title"] = "unknown"
        case .repeatedTitle: branches[1]["title"] = "bio"
        case .uncoveredOption: branches[0]["title"] = "bio"
        case .emptyEnum: option["enum"] = [String]()
        case .repeatedEnum: option["enum"] = names + ["bio"]
        case .optionalArguments: input["required"] = ["option"]
        case .openEnvelope: input["additionalProperties"] = true
        case .rootOneOf, .untypedArguments: break
        }
        arguments["anyOf"] = branches
        properties["option"] = option
        properties["arguments"] = mutation == .untypedArguments ? [String: Any]() : arguments
        input["properties"] = properties
        if mutation == .rootOneOf {
            var branch = input
            branch.removeValue(forKey: "$defs")
            input = ["type": "object", "$defs": input["$defs"] ?? [String: Any](), "oneOf": [branch]]
        }
        tool["inputSchema"] = input
        return tool
    }

    private func bioStructuredContent() throws -> String {
        let fixture = try NativeChatMCPHTTPFixture("native.mcp.read-my-profile.bio")
        return try String(decoding: JSONSerialization.data(withJSONObject: fixture.structured), as: UTF8.self)
    }
}
