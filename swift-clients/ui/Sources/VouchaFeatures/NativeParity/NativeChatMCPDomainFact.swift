import SwiftUI
import VouchaLocalization
import VouchaModels

struct NativeChatDomainFact: Equatable {
    let hostname: String
    let upvotes: Int
    let downvotes: Int
    let weightedScore: Decimal
}

extension NativeChatMCPFact {
    static func makeDomain(_ content: DecodedJSONValue) -> Self? {
        guard let result = decodeContent(DomainResult.self, content), result.success,
              result.hostnameId.utf8.count == 36, UUID(uuidString: result.hostnameId) != nil,
              (1 ... 253).contains(result.hostname.utf8.count),
              result.hostname.split(separator: ".", omittingEmptySubsequences: false).allSatisfy(validLabel),
              result.domainTrust.votesCountUp >= 0, result.domainTrust.votesCountDown >= 0,
              result.domainTrust.votesScoreNet.isFinite else { return nil }
        return .domain(.init(
            hostname: result.hostname,
            upvotes: Int(result.domainTrust.votesCountUp),
            downvotes: Int(result.domainTrust.votesCountDown),
            weightedScore: result.domainTrust.votesScoreNet
        ))
    }

    private static func validLabel(_ label: Substring) -> Bool {
        (1 ... 63).contains(label.utf8.count) && label.first != "-" && label.last != "-" &&
            label.utf8.allSatisfy {
                (65 ... 90).contains($0) || (97 ... 122).contains($0) || (48 ... 57).contains($0) || $0 == 45
            }
    }
}

private struct DomainResult: Decodable {
    struct Trust: Decodable {
        let votesCountUp: Int32
        let votesCountDown: Int32
        let votesScoreNet: Decimal
    }

    let success: Bool
    let hostname: String
    let hostnameId: String
    let domainTrust: Trust
}

struct NativeChatDomainFactView: View {
    let domain: NativeChatDomainFact
    let locale: Locale

    var body: some View {
        Text(UiMessages.string(.nativeMcpFactsDomainTitle, locale: locale))
        Text(UiMessages.string(.nativeMcpFactsDomainHostname, locale: locale))
        Text(verbatim: UiMessages.string(.userContent(domain.hostname), locale: locale))
        Text(UiMessages.string(.nativeMcpFactsDomainUpvotes, locale: locale))
        Text(UiMessages.number(domain.upvotes, locale: locale))
        Text(UiMessages.string(.nativeMcpFactsDomainDownvotes, locale: locale))
        Text(UiMessages.number(domain.downvotes, locale: locale))
        Text(UiMessages.string(.nativeMcpFactsDomainWeightedScore, locale: locale))
        Text(UiMessages.decimalNumber(domain.weightedScore, locale: locale))
    }
}
