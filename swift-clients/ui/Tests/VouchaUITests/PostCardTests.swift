import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaDesignSystem
@testable import VouchaModels
import XCTest

@MainActor
final class PostCardTests: XCTestCase {
    func testUserRowShowsIdentityWhenUsernameIsNull() throws {
        for (json, expected) in [
            (#"{"id":"user-1","username":null,"display_account":{"name":"Alice"},"account_type":null}"#, "Alice"),
            (#"{"id":"user-2","username":null,"display_account":null,"account_type":null}"#, "Deleted user")
        ] {
            let decoder = JSONDecoder()
            decoder.keyDecodingStrategy = .convertFromSnakeCase
            let user = try decoder.decode(PublicUser.self, from: Data(json.utf8))
            let row = UserRow(user: user, avatarURL: nil)
                .environment(\.locale, Locale(identifier: "en_US"))

            XCTAssertNoThrow(try row.inspect().find(text: expected))
            XCTAssertEqual(try row.inspect().find(Avatar.self).actualView().username, expected)
        }
    }

    func testProvenanceBadgeShowsOnlyTrustedAppNames() {
        let locale = Locale(identifier: "en_US")
        let channel = ProvenanceBadge.label(
            for: PublicContentProvenance(via: "mcp", app: nil), locale: locale
        )
        let known = ProvenanceBadge.label(for: PublicContentProvenance(
            via: "mcp", app: PublicProvenanceApp(
                kind: "known",
                key: "private-key",
                hostname: nil,
                clientId: nil,
                clientName: nil
            )
        ), locale: locale)
        let verified = ProvenanceBadge.label(for: PublicContentProvenance(
            via: "api", app: PublicProvenanceApp(
                kind: "verified", key: nil, hostname: nil, clientId: "client-1", clientName: "Example App"
            )
        ), locale: locale)
        let hostname = ProvenanceBadge.label(for: PublicContentProvenance(
            via: "api", app: PublicProvenanceApp(
                kind: "hostname",
                key: nil,
                hostname: "example.test",
                clientId: nil,
                clientName: nil
            )
        ), locale: locale)

        XCTAssertEqual(known, channel)
        XCTAssertFalse(known.contains("private-key"))
        XCTAssertFalse(verified.contains("client-1"))
        XCTAssertTrue(verified.contains("Example App"))
        XCTAssertTrue(hostname.contains("example.test"))
    }

    func testStaffFactsRenderOnlyForStaffAndClientOnlyOnDetail() throws {
        let facts = StaffContentProvenance(
            createdVia: "mcp",
            oauthClient: StaffProvenanceOAuthClient(
                clientId: "internal-client-42", clientName: "Fixture Agent",
                metadataUrl: nil, verified: true
            )
        )
        let publicBadge = ProvenanceBadge(provenance: nil, staffProvenance: facts)
        XCTAssertTrue(try publicBadge.inspect().findAll(ViewType.Text.self).isEmpty)

        let card = ProvenanceBadge(provenance: nil, staffProvenance: facts, isStaffViewer: true)
        let cardLabels = try card.inspect().findAll(ViewType.Text.self).map { try $0.string() }
        XCTAssertTrue(cardLabels.contains { $0.contains("mcp") })
        XCTAssertFalse(cardLabels.contains { $0.contains("internal-client-42") })

        let detail = ProvenanceBadge(
            provenance: nil, staffProvenance: facts, isStaffViewer: true, showClient: true
        )
        let detailLabels = try detail.inspect().findAll(ViewType.Text.self).map { try $0.string() }
        XCTAssertTrue(detailLabels.contains { $0.contains("Fixture Agent") })
        XCTAssertTrue(detailLabels.contains { $0.contains("internal-client-42") })
    }

    func testHandlerlessPostCardVoteControlsDisableCasting() throws {
        let sut = PostCard(post: makePost())

        XCTAssertFalse(try sut.inspect().find(VoteControls.self).actualView().canCreateVote)
    }

    func testPostCardCallbackSupportsCastingAndRetractingHydratedBallot() throws {
        var choices: [ElectionVoteChoice?] = []
        let sut = PostCard(
            post: makePost(),
            myVote: .like,
            onVote: { choices.append($0) }
        )

        let inspection = try sut.inspect()
        XCTAssertTrue(try inspection.find(VoteControls.self).actualView().canCreateVote)
        try inspection.find(button: "Vouch").tap()
        try inspection.find(button: "Neutral").tap()
        XCTAssertThrowsError(try inspection.find(button: "Clear"))

        XCTAssertEqual(choices, [.vouch, .neutral])
    }

    func testPostCardSignedOutTapInvokesCallback() throws {
        var tapped = false
        let sut = PostCard(
            post: makePost(),
            myVote: nil,
            onSignedOutTap: { tapped = true }
        )

        let buttons = try sut.inspect().findAll(ViewType.Button.self)
        try buttons[0].tap()
        XCTAssertTrue(tapped)
        XCTAssertThrowsError(try sut.inspect().find(text: "2.25"))
    }

    func testPostCardRendersRelationButtonsWhenActionsPresent() throws {
        var saveTapped = false
        var hideTapped = false
        let sut = PostCard(
            post: makePost(),
            myVote: nil,
            onToggleSaved: { saveTapped = true },
            onToggleHidden: { hideTapped = true }
        )

        try sut.inspect().find(button: "Save").tap()
        try sut.inspect().find(button: "Hide").tap()

        XCTAssertTrue(saveTapped)
        XCTAssertTrue(hideTapped)
    }

    func testPostCardRendersNativeMarkdownBodyInCompactAndExpandedModes() throws {
        let post = makePost(title: nil, markdown: "**Body**", html: "<p><strong>Body</strong></p>")
        let compact = PostCard(post: post, variant: .compact)
        let expanded = PostCard(post: post, variant: .expanded)

        XCTAssertEqual(try compact.inspect().find(text: "Body\n\n").string(), "Body\n\n")
        XCTAssertEqual(try expanded.inspect().find(text: "Body\n\n").string(), "Body\n\n")
    }

    func testWhitespaceTitleUsesTrimmedMarkdownAsTheAuthoredCompactFallback() throws {
        let post = makePost(title: " \n\t ", markdown: "  Fallback  ", html: nil)
        let compact = PostCard(post: post, variant: .compact)

        XCTAssertEqual(try compact.inspect().find(text: "Fallback").string(), "Fallback")
        XCTAssertThrowsError(try compact.inspect().find(text: " \n\t "))
    }

    func testUserRowRendersMarkdownBioNatively() throws {
        let user = try makePublicUser(markdown: "_Native bio_")
        let sut = UserRow(user: user, avatarURL: nil)

        XCTAssertEqual(try sut.inspect().find(text: "_Native bio_").string(), "_Native bio_")
    }

    func testPostCardSuppressesAccountTypeForAnonymousAndDeletedAuthors() throws {
        let author = try makePublicUser(markdown: nil, accountType: "official")
        let visible = PostCard(post: makePost(title: "Title", markdown: nil, html: nil, author: author))
        let anonymous = PostCard(post: makePost(
            title: "Title",
            markdown: nil,
            html: nil,
            author: author,
            isAnonymous: true
        ))
        let deleted = PostCard(post: makePost(
            title: "Title",
            markdown: nil,
            html: nil,
            author: author,
            deletedAt: Date(timeIntervalSince1970: 1)
        ))

        XCTAssertEqual(try visible.inspect().find(AccountTypeBadge.self).actualView().accountType, .official)
        XCTAssertNil(try anonymous.inspect().find(AccountTypeBadge.self).actualView().accountType)
        XCTAssertNil(try deleted.inspect().find(AccountTypeBadge.self).actualView().accountType)
    }

    private func makePost() -> Post {
        makePost(title: "Discussion", markdown: "Body", html: nil)
    }

    private func makePost(
        title: String?, markdown: String?, html: String?, author: PublicUser? = nil,
        isAnonymous: Bool = false, deletedAt: Date? = nil
    ) -> Post {
        Post(
            id: "post-1",
            slug: "post-1",
            postType: .discussion,
            title: title,
            markdown: markdown,
            html: html,
            parentId: nil,
            rootId: nil,
            createdById: "user-1",
            createdAt: Date(timeIntervalSince1970: 0),
            broadcast: nil,
            privacy: .public,
            isAnonymous: isAnonymous,
            communityId: nil,
            clearanceStatus: nil,
            election: PostElection(votesScoreNet: 2.25, votesCountUp: 3, votesCountDown: 1),
            createdBy: author,
            deletedAt: deletedAt
        )
    }

    private func makePublicUser(markdown: String?, accountType: String? = nil) throws -> PublicUser {
        let markdownValue = markdown.map { "\"\($0)\"" } ?? "null"
        let accountTypeValue = accountType.map { "\"\($0)\"" } ?? "null"
        let data = Data(
            """
            {
              "id": "user-1",
              "username": "alice",
              "name": "Alice",
              "roles": ["user"],
              "account_type": \(accountTypeValue),
              "markdown": \(markdownValue)
            }
            """.utf8
        )
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        return try decoder.decode(PublicUser.self, from: data)
    }
}
