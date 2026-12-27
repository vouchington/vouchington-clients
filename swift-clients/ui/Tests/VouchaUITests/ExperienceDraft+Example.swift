@testable import VouchaFeatures

extension ExperienceDraft {
    static func example(attempt: String = "apply") -> Self {
        Self(topics: [
            Tag(id: "11111111-1111-4111-8111-111111111111", name: "Test", type: "card", template: .creditCard)
        ], attempt: attempt, result: "approved")
    }
}
