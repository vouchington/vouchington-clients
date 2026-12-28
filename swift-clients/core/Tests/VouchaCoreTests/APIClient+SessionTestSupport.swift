@testable import VouchaAPI

extension APIClient {
    func clearSessionCookiesChecked() throws {
        try cookieCoordinator.clear(persist: checkedClearPersistence)
    }
}
