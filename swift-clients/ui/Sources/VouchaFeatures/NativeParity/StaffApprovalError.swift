import VouchaCore

enum StaffApprovalError: Error {
    case mismatchedDetail
}

extension VouchaError {
    var isApprovalConflict: Bool {
        switch self {
        case .api(409, _), .apiMessage(409, _, _): true
        default: false
        }
    }
}
