import Foundation
import VouchaModels

public enum CalibrationAction: Sendable {
    case report, sample
    case label(String, CalibrationLabel)
    case apply(Double)
}

public extension Endpoint {
    static func calibration(_ field: CalibrationField, _ action: CalibrationAction) -> Endpoint {
        let path = "/api/v1/embedding-calibration"
        let value = field.rawValue
        switch action {
        case .report:
            return Endpoint(.GET, path: path, queryItems: [URLQueryItem(name: "field", value: value)])
        case .sample:
            return Endpoint(.POST, path: path + "/samples", body: ["field": value])
        case let .label(id, label):
            return Endpoint(.POST, path: path + "/labels", body: ["field": value, "id": id, "label": label.rawValue])
        case let .apply(threshold):
            struct Apply: Encodable {
                let field: String
                let threshold: Double
            }
            return Endpoint(.POST, path: path + "/applied-thresholds", body: Apply(field: value, threshold: threshold))
        }
    }
}
