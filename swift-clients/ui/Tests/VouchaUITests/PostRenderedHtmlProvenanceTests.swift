import Foundation
@testable import VouchaFeatures
@testable import VouchaModels
import XCTest

@MainActor
final class PostRenderedHtmlProvenanceTests: XCTestCase {
    func testRenderingAndHydrationRetainTrustedProvenance() {
        let provenance = PublicContentProvenance(
            via: "api",
            app: PublicProvenanceApp(
                kind: "hostname",
                key: nil,
                hostname: "example.test",
                clientId: nil,
                clientName: nil
            )
        )
        let post = makePost(provenance: provenance)

        let rendered = post.withRenderedHtml("<p>Example</p>")
        XCTAssertEqual(rendered.html, "<p>Example</p>")
        XCTAssertEqual(rendered.provenance, provenance)

        let hydrated = post.hydrated(
            renderedHtml: "<p>Hydrated</p>",
            metrics: nil,
            election: nil,
            voteChoice: nil
        )
        XCTAssertEqual(hydrated.html, "<p>Hydrated</p>")
        XCTAssertEqual(hydrated.provenance, provenance)
    }

    func testCommentMutationReconstructionRetainsProvenance() {
        let provenance = PublicContentProvenance(
            via: "mcp",
            app: PublicProvenanceApp(
                kind: "verified",
                key: nil,
                hostname: nil,
                clientId: nil,
                clientName: "Example client"
            )
        )
        let viewModel = NativeCommentThreadViewModel(client: nil, rootPostId: "post-1")
        let existing = makePost(provenance: provenance)
        let mutationWithoutProvenance = makePost(provenance: nil)

        let merged = viewModel.mergedMutationPost(mutationWithoutProvenance, preserving: existing)
        XCTAssertEqual(merged.provenance, provenance)

        let anonymousApp = PublicContentProvenance(via: "api", app: nil)
        let updated = viewModel.mergedMutationPost(makePost(provenance: anonymousApp), preserving: existing)
        XCTAssertEqual(updated.provenance, anonymousApp)

        let newReply = viewModel.newReplyMutationPost(existing)
        XCTAssertEqual(newReply.provenance, provenance)
    }

    func testCommentMutationWithoutStaffFactsRetainsCreationFacts() {
        let facts = StaffContentProvenance(
            createdVia: "mcp",
            oauthClient: StaffProvenanceOAuthClient(
                clientId: "internal-client-42", clientName: "Fixture Agent",
                metadataUrl: nil, verified: true
            )
        )
        let viewModel = NativeCommentThreadViewModel(client: nil, rootPostId: "post-1")
        let existing = makePost(provenance: nil, staffProvenance: facts)

        let merged = viewModel.mergedMutationPost(makePost(provenance: nil), preserving: existing)
        XCTAssertEqual(merged.staffProvenance, facts)

        let replacement = StaffContentProvenance(createdVia: "api", oauthClient: nil)
        let updated = viewModel.mergedMutationPost(
            makePost(provenance: nil, staffProvenance: replacement), preserving: existing
        )
        XCTAssertEqual(updated.staffProvenance, replacement)
    }

    func testProofStatusSurvivesRenderingAndPartialMutations() {
        let model = NativeCommentThreadViewModel(client: nil, rootPostId: "post-1")
        let verified = makePost(provenance: nil, proofVerified: true)
        let unverified = makePost(provenance: nil, proofVerified: false)
        let partial = makePost(provenance: nil)
        XCTAssertEqual(verified.withRenderedHtml("<p>Rendered</p>").proofVerified, true)
        XCTAssertEqual(model.newReplyMutationPost(unverified).proofVerified, false)
        XCTAssertEqual(model.mergedMutationPost(partial, preserving: verified).proofVerified, true)
        XCTAssertEqual(model.mergedMutationPost(unverified, preserving: verified).proofVerified, false)
    }

    private func makePost(
        provenance: PublicContentProvenance?, staffProvenance: StaffContentProvenance? = nil,
        proofVerified: Bool? = nil
    ) -> Post {
        Post(
            id: "post-1",
            slug: nil,
            postType: .discussion,
            title: "Example",
            markdown: "Example",
            html: nil,
            parentId: nil,
            rootId: nil,
            createdById: "user-1",
            createdAt: Date(timeIntervalSince1970: 0),
            provenance: provenance,
            staffProvenance: staffProvenance,
            broadcast: nil,
            privacy: .public,
            proofVerified: proofVerified,
            isAnonymous: false,
            communityId: nil,
            clearanceStatus: nil
        )
    }
}
