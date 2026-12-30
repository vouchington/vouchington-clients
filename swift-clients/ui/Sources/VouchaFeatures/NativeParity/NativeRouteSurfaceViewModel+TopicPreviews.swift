import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension NativeRouteSurfaceViewModel {
    private var previewTopicId: String? {
        if destination == .sourceDetail { return sourcePreviewTopicId }
        return detailRelationEntityType == "topic" ? detailRelationEntityId : nil
    }

    func appendTopicPreviews(client: APIClient) async {
        guard let id = previewTopicId, validSegment(id), !Task.isCancelled else { return }
        let revision = topicPreviewRevision
        let previews = await topicPreviewRows(client: client, id: id)
        guard !Task.isCancelled, revision == topicPreviewRevision,
              previewTopicId == id, case .loaded = state else { return }
        rows.append(contentsOf: previews)
    }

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
        guard let id = data.id ?? relation.objectId, validSegment(id) else { return nil }
        let slug = data.slug.flatMap { validSegment($0) ? $0 : nil }
        if type == "topic" {
            if let topicType = data.topicType, !topicType.isEmpty, !validSegment(topicType) { return nil }
            let path = NativeEntityDetailPath.topic(id: id, slug: slug, topicType: data.topicType)
            guard let route = NativeRouteCatalog.matchingRoute(for: path),
                  route.entry.destinationIdentifier == .topicDetail || route.entry
                  .destinationIdentifier == .sourceDetail || route.entry.destinationIdentifier == .topicRecommendations
            else { return nil }
            return path
        }
        guard type == "post", let postType = data.postType.flatMap(PostType.init(rawValue:)) else { return nil }
        return NativeBookmarkRow.postPath(type: postType, id: id, slug: slug)
    }

    private func validSegment(_ value: String) -> Bool {
        !value.isEmpty && value.allSatisfy {
            $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-" || $0 == "_")
        }
    }

    private func previewURL(_ value: String?) -> URL? {
        guard let value, let url = URL(string: value), url.host?.isEmpty == false, url.user == nil, url.password == nil,
              url.scheme == "https" || url.scheme == "http" else { return nil }
        return url
    }
}
