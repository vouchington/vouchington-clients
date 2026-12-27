import Foundation
import VouchaModels

enum DraftMoney {
    static func parse(_ text: String, currency: String, locale: Locale) throws -> Money? {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        let formatter = DraftDecimalFormatter.make(locale: locale)
        var parsedValue: AnyObject?
        var parsedRange = NSRange(location: 0, length: trimmed.utf16.count)
        try formatter.getObjectValue(&parsedValue, for: trimmed, range: &parsedRange)
        guard parsedRange == NSRange(location: 0, length: trimmed.utf16.count),
              let decimal = (parsedValue as? NSDecimalNumber)?.decimalValue,
              decimal >= 0
        else { throw MoneyValidationError.invalidAmount }
        guard let exponent = Currency.minorUnitExponent(for: currency) else {
            throw MoneyValidationError.invalidAmount
        }
        let minorUnits = decimal * Self.powerOfTen(exponent)
        let amount = NSDecimalNumber(decimal: minorUnits).int64Value
        guard Decimal(amount) == minorUnits,
              minorUnits <= Decimal(Money.maximumAmount)
        else { throw MoneyValidationError.invalidAmount }
        return try Money(
            amount: amount,
            currency: currency
        )
    }

    static func display(_ value: Money, locale: Locale) -> String {
        let formatter = DraftDecimalFormatter.make(locale: locale)
        guard let exponent = Currency.minorUnitExponent(for: value.currency) else {
            return ""
        }
        let majorUnits = value.majorUnitDecimal(minorUnitExponent: exponent)
        return formatter.string(from: NSDecimalNumber(decimal: majorUnits)) ??
            NSDecimalNumber(decimal: majorUnits).stringValue
    }

    private static func powerOfTen(_ exponent: Int) -> Decimal {
        (0 ..< exponent).reduce(1) { value, _ in value * 10 }
    }
}
