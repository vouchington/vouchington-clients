import Foundation
import VouchaModels

public extension CreatePostJSONValue {
    static func experience(
        _ fields: [String: CreatePostJSONValue], template: ExperienceTemplateKey?
    ) -> CreatePostJSONValue? {
        guard let data = try? JSONEncoder().encode(fields),
              let json = String(data: data, encoding: .utf8),
              ExperienceSubmission.accepts(json, template: template)
        else { return nil }
        return .object(fields)
    }
}
