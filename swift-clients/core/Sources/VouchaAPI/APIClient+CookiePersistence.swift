import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif

extension APIClient {
    static func cookieSessionConfiguration(
        _ provided: URLSessionConfiguration?, cookieStorage: HTTPCookieStorage
    ) -> URLSessionConfiguration {
        if let provided {
            guard let copy = provided.copy() as? URLSessionConfiguration else {
                preconditionFailure("API session configuration must support copying")
            }
            // Preserve the caller-selected canonical jar while copying transport settings.
            copy.httpCookieStorage = provided.httpCookieStorage
            copy.httpShouldSetCookies = false
            return copy
        }
        let configuration = URLSessionConfiguration.default
        configuration.httpCookieStorage = cookieStorage
        configuration.httpShouldSetCookies = false
        configuration.httpCookieAcceptPolicy = .always
        return configuration
    }
}
