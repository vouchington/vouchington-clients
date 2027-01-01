extension RSSFeedListViewModel {
    func receiveArticles(_ html: [String: String]?, bookmarks: [String: [String: Bool]]?, limit: Int?) {
        guard contentType == .news else { return }
        articleHtml.merge(html ?? [:]) { _, new in new }
        if let limit { batchLimit = limit }
        for (id, values) in bookmarks ?? [:] where values["read"] != nil {
            articleReads[id] = values["read"]
        }
        reader?.receive(limit: limit, bookmarks: bookmarks)
    }

    func startReader() async {
        guard inlineMode, contentType == .news, !Task.isCancelled,
              case let .signedIn(userId?) = viewer, bookmarkEpoch == client.sessionEpoch else { return }
        let session = reader ?? InlineNewsReader(client: client, viewer: userId)
        let generation = bookmarkMutationGeneration
        session.onChange = { [weak self] id, read in
            guard let self, bookmarkMutationGeneration == generation else { return }
            articleReads[id] = read
            bookmarkRevisions["\(id)|read", default: 0] += 1
        }
        reader = session
        session.receive(limit: batchLimit, bookmarks: articleReads.mapValues { ["read": $0] })
        if !session.enabled { await session.enable() }
    }

    func stopReader() {
        reader?.close()
    }
}
