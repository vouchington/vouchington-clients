import XCTest

/// Types into a launch-smoke text field, then reads the value back.
/// `XCUIElement.typeText` can drop or repeat a whole sequence. A mismatch clears
/// the field and types again, up to `maximumAttempts`, then fails with the observed value.
///
/// Retries share one deadline. On a starved runner every key event can wait the full 60 seconds
/// for the app to idle ("App animations complete notification not received"), so an unbounded
/// clear loop of up to `maximumClearStrokes` keys ran the iPad sign-in leg into its 9-minute step
/// cap with no assertion (merge-queue run 44117058993). The deadline makes that a test failure
/// that names the value read back.
enum LaunchSmokeFieldTyping {
    static let maximumAttempts = 3
    /// Time for every retry after the first typed attempt, checked between key events.
    static let retryBudget: TimeInterval = LaunchSmokeTiming.interaction * 2
    private static let maximumClearStrokes = 64
    /// How long a typed value may take to appear before it counts as a mismatch.
    private static let settleTimeout: TimeInterval = 5

    static func type(
        _ text: String,
        into field: XCUIElement,
        file: StaticString = #filePath,
        line: UInt = #line
    ) {
        var deadline: Date?
        var readBack: [String] = []
        let expired = { deadline.map { Date() >= $0 } ?? false }
        for attempt in 1 ... maximumAttempts {
            if expired() { break }
            guard focus(field) else { continue }
            if expired() { break }
            clear(field, until: deadline)
            if expired() { break }
            field.typeText(text)
            if settles(field, on: text) {
                return
            }
            let value = rawValue(in: field)
            readBack.append(value)
            XCTContext.runActivity(named: "Typing attempt \(attempt) read back \"\(value)\"") { _ in }
            // The text can land just as the wait above runs out. Clearing it would risk a good value.
            if value == text {
                return
            }
            deadline = deadline ?? Date().addingTimeInterval(retryBudget)
        }
        // Keys typed before the budget ran out can still land after the last read.
        if rawValue(in: field) == text {
            return
        }
        XCTFail(
            "Typed \(rawValue(in: field)), expected \(text); attempts read back \(readBack)",
            file: file,
            line: line
        )
    }

    private static func focus(_ field: XCUIElement) -> Bool {
        #if os(macOS)
            // A centered coordinate click needs no `isHittable` snapshot, which can stall.
            field.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5)).click()
            return true
        #else
            let keyboardFocused = NSPredicate(format: "hasKeyboardFocus == true")
            field.tap()
            if hasKeyboardFocus(field, matching: keyboardFocused) {
                return true
            }
            field.tap()
            return hasKeyboardFocus(field, matching: keyboardFocused)
        #endif
    }

    /// `typeText` can return before a slow simulator shows every character, so one read straight
    /// after it saw only "A" of a correct code (run 51039356928) and started a needless retry.
    private static func settles(_ field: XCUIElement, on text: String) -> Bool {
        let matches = NSPredicate(format: "value == %@", text)
        return XCTWaiter().wait(
            for: [XCTNSPredicateExpectation(predicate: matches, object: field)],
            timeout: settleTimeout
        ) == .completed
    }

    private static func hasKeyboardFocus(_ field: XCUIElement, matching predicate: NSPredicate) -> Bool {
        XCTWaiter().wait(
            for: [XCTNSPredicateExpectation(predicate: predicate, object: field)],
            timeout: 2
        ) == .completed
    }

    /// Select all, then move to the end. A center tap can leave the caret in the
    /// middle of a doubled value, so Delete would keep the trailing copy.
    private static func clear(_ field: XCUIElement, until deadline: Date?) {
        let expired = { deadline.map { Date() >= $0 } ?? false }
        guard !enteredText(in: field).isEmpty, !expired() else { return }
        field.typeKey("a", modifierFlags: .command)
        guard !expired() else { return }
        field.typeKey(XCUIKeyboardKey.delete.rawValue, modifierFlags: [])
        guard !expired() else { return }
        field.typeKey(XCUIKeyboardKey.end.rawValue, modifierFlags: [])
        var current = enteredText(in: field)
        var stalled = 0
        var strokes = 0
        while strokes < maximumClearStrokes, !current.isEmpty, !expired() {
            field.typeText(XCUIKeyboardKey.delete.rawValue)
            strokes += 1
            let next = enteredText(in: field)
            if next.count >= current.count {
                stalled += 1
                if stalled == maximumAttempts {
                    return
                }
            } else {
                stalled = 0
            }
            current = next
        }
    }

    /// Empty SwiftUI fields report their prompt as `value`. That prompt is not entered text.
    private static func enteredText(in field: XCUIElement) -> String {
        guard let value = field.value as? String else { return "" }
        if value.isEmpty || value == field.placeholderValue {
            return ""
        }
        return value
    }

    private static func rawValue(in field: XCUIElement) -> String {
        field.value as? String ?? ""
    }
}
