import Foundation
import VouchaAPI
import VouchaModels

extension NativeChatMCPFact {
    static func makeReference(_ content: DecodedJSONValue, countries: Bool) -> Self? {
        guard let data = try? content.exactJSONData(),
              let page = try? JSONDecoder().decode(ReferencePage.self, from: data),
              page.success, !page.results.isEmpty else { return nil }
        var codes: [String] = []
        for row in page.results {
            let code = row.code
            guard code.utf8.count == (countries ? 2 : 3),
                  code.utf8.allSatisfy({ (countries ? 65 ... 90 : 97 ... 122).contains($0) })
            else { return nil }
            codes.append(code.uppercased())
        }
        return countries ? .countries(codes) : .currencies(codes)
    }
}

private struct ReferencePage: Decodable {
    struct Row: Decodable {
        let code: String
    }

    let success: Bool
    let results: [Row]
}
