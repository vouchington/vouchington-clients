import Foundation
import VouchaAPI
import VouchaModels

struct PaymentCardDraft: Equatable {
    var openedOn: LocalDate?
    var closedOn: LocalDate?
    var receivedSignUpBonusOn: LocalDate?
    var creditLimitText: String
    var creditLimitCurrency: String
    var isAuthorizedUser: Bool
    var authorizedUserOfId: String?
    var note: String
    private let creditLimitLocale: Locale

    init(card: PaymentCard, locale: Locale = .current) {
        openedOn = card.openedOn
        closedOn = card.closedOn
        receivedSignUpBonusOn = card.receivedSignUpBonusOn
        creditLimitText = card.creditLimit.map { Self.formatCreditLimit($0, locale: locale) } ?? ""
        isAuthorizedUser = card.isAuthorizedUser
        authorizedUserOfId = card.authorizedUserOfId
        note = card.note ?? ""
        creditLimitLocale = locale
        creditLimitCurrency = card.creditLimit?.currency ?? "usd"
    }

    func updateBody(comparedWith card: PaymentCard) throws -> UpdatePaymentCardBody? {
        let creditLimit = try parsedCreditLimit()
        let normalizedParent = isAuthorizedUser ? authorizedUserOfId : nil
        let body = UpdatePaymentCardBody(
            openedOn: patch(openedOn, comparedWith: card.openedOn),
            closedOn: patch(closedOn, comparedWith: card.closedOn),
            receivedSignUpBonusOn: patch(receivedSignUpBonusOn, comparedWith: card.receivedSignUpBonusOn),
            creditLimit: patch(creditLimit, comparedWith: card.creditLimit),
            isAuthorizedUser: isAuthorizedUser == card.isAuthorizedUser ? nil : isAuthorizedUser,
            authorizedUserOfId: patch(normalizedParent, comparedWith: card.authorizedUserOfId),
            note: patch(note.isEmpty ? nil : note, comparedWith: card.note)
        )
        return body.hasChanges ? body : nil
    }

    mutating func synchronizeAuthorizedUserParent(
        from previousParentId: String?, to currentParentId: String?
    ) {
        guard authorizedUserOfId == previousParentId else { return }
        authorizedUserOfId = currentParentId
    }

    private func parsedCreditLimit() throws -> Money? {
        do {
            return try DraftMoney.parse(creditLimitText, currency: creditLimitCurrency, locale: creditLimitLocale)
        } catch {
            throw PaymentCardDraftError.invalidCreditLimit
        }
    }

    static func formatCreditLimit(_ value: Money, locale: Locale) -> String {
        DraftMoney.display(value, locale: locale)
    }

    private func patch<T: Encodable & Equatable & Sendable>(
        _ value: T?, comparedWith original: T?
    ) -> NullableValue<T>? {
        guard value != original else { return nil }
        return value.map(NullableValue.value) ?? .null
    }
}

enum PaymentCardDraftError: Error {
    case invalidCreditLimit
}

private extension UpdatePaymentCardBody {
    var hasChanges: Bool {
        openedOn != nil || closedOn != nil || receivedSignUpBonusOn != nil || creditLimit != nil ||
            isAuthorizedUser != nil || authorizedUserOfId != nil || note != nil
    }
}
