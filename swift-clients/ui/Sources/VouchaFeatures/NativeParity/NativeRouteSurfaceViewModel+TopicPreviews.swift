import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension NativeRouteSurfaceViewModel {
    func topicPreviewRows(client: APIClient, id: String) async -> [NativeRouteDestinationRow] {
        guard let sections: [String: EntityRelationsResponse] = try? await client.send(.topicRelationPreviews(id))
        else { return [] }
        return nativeTopicTagTabs.flatMap { tab -> [NativeRouteDestinationRow] in
            guard let section = sections[tab.predicate] else { return [] }
            return section.results.compactMap { reference in
                guard let relation = section.entityRelations[reference.id],
                      relation.id == reference.id, relation.subjectId == id, relation.deletedAt == nil,
                      let objectId = relation.objectId, !objectId.isEmpty,
                      relation.objectData.id == nil || relation.objectData.id == objectId,
                      let title = relation.objectData.displayTitle else { return nil }
                let data = relation.objectData
                return NativeRouteDestinationRow(
                    id: "\(tab.predicate)/\(reference.id)",
                    icon: "link",
                    title: .userContent(title),
                    detail: .app(tab.label),
                    declaredLanguage: data.declaredLanguage,
                    detectedLanguage: data.linguaRsDetectedLanguage,
                    externalURL: tab.objectType == "url" ? previewURL(data.url) : nil,
                    targetPath: previewPath(relation, type: tab.objectType)
                )
            }
        }
    }

    private func previewPath(_ relation: EntityRelation, type: String) -> String? {
        let data = relation.objectData
        guard let id = data.id ?? relation.objectId else { return nil }
        if type == "topic" {
            return NativeEntityDetailPath.topic(id: id, slug: data.slug, topicType: data.topicType)
        }
        guard type == "post", let postType = data.postType.flatMap(PostType.init(rawValue:)) else { return nil }
        return NativeBookmarkRow.postPath(type: postType, id: id, slug: data.slug)
    }

    private func previewURL(_ value: String?) -> URL? {
        guard let value, let url = URL(string: value), url.host?.isEmpty == false, url.user == nil, url.password == nil,
              url.scheme == "https" || url.scheme == "http" else { return nil }
        return url
    }
}
