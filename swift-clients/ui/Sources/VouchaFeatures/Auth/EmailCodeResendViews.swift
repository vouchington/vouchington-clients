import SwiftUI
import VouchaLocalization

/// Title for a send or resend control: the countdown while one is running, `idle` otherwise.
func emailCodeSendMessage(secondsRemaining: Int, idle: UiMessageKey) -> UiMessage {
    guard secondsRemaining > 0 else { return UiMessage(idle) }
    return UiMessage(
        .extractedEmailCodeResendResendIn,
        numberParameters: ["seconds": Double(secondsRemaining)]
    )
}

extension View {
    /// Calls `tick` each second while a countdown runs. The task ends with the view, and the
    /// remaining time comes from a deadline, so a late or missed tick cannot drift it.
    func emailCodeResendTicker(isCounting: Bool, tick: @escaping @MainActor () -> Void) -> some View {
        task(id: isCounting) {
            while isCounting, !Task.isCancelled {
                try? await Task.sleep(for: .seconds(1))
                tick()
            }
        }
    }
}
