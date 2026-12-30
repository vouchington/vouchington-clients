@testable import VouchaAPI

extension EndpointManifestCoverage {
    static let engineeringEndpoints: [ManifestRegisteredEndpoint] = [
        ManifestRegisteredEndpoint(id: "native.calibration.report") {
            Endpoint.calibration(.topic, .report)
        },
        ManifestRegisteredEndpoint(id: "native.calibration.sample") {
            Endpoint.calibration(.topic, .sample)
        },
        ManifestRegisteredEndpoint(id: "native.calibration.label") {
            Endpoint.calibration(.topic, .label("00000000-0000-7000-8000-000000000941", .same))
        },
        ManifestRegisteredEndpoint(id: "native.calibration.apply") {
            Endpoint.calibration(.topic, .apply(0.1251))
        },
        ManifestRegisteredEndpoint(id: "engineering.admin.classifiers.list") {
            Endpoint.staffClassifiers()
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.queues.domains.default") {
            Endpoint.mqQueueDomains(name: "background")
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.queues.domains.pause.default") {
            Endpoint.mqPauseDomain(queue: "background", domain: "openai-moderation", reason: "Maintenance")
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.queues.domains.resume.default") {
            Endpoint.mqResumeDomain(queue: "background", domain: "openai-moderation")
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.queues.domains.retry-failed.default") {
            Endpoint.mqRetryFailedDomain(queue: "background", domain: "openai-moderation")
        },
        ManifestRegisteredEndpoint(id: "native.admin-ai-costs.default") {
            ApiFixtureEndpointCoverageTests.registry["native.admin-ai-costs.default"]!
        },
        ManifestRegisteredEndpoint(id: "native.admin-ai-costs.page-2") {
            ApiFixtureEndpointCoverageTests.registry["native.admin-ai-costs.page-2"]!
        },
        ManifestRegisteredEndpoint(id: "native.admin-ai-costs.empty") {
            ApiFixtureEndpointCoverageTests.registry["native.admin-ai-costs.empty"]!
        },
        ManifestRegisteredEndpoint(id: "web.admin.article-syncs.trigger.default") {
            Endpoint.articleSyncTrigger
        },
        ManifestRegisteredEndpoint(id: "web.admin.article-syncs.status.active") {
            Endpoint.articleSyncStatus(jobId: "job-1")
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.stats.default") {
            Endpoint.mqStats
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.queues.default") {
            Endpoint.mqQueues
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.queues.pause.default") {
            Endpoint.mqPauseQueue(name: "psql")
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.queues.resume.default") {
            Endpoint.mqResumeQueue(name: "psql")
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.scheduled-jobs.default") {
            Endpoint.mqScheduledJobs
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.scheduled-jobs.trigger.default") {
            Endpoint.mqRunScheduledJob(id: "imports-recover-stalled")
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.backfills.default") {
            Endpoint.mqBackfills
        },
        ManifestRegisteredEndpoint(id: "web.admin.mq.backfills.trigger.default") {
            Endpoint.mqRunBackfill(id: "openai-moderation-posts")
        },
        ManifestRegisteredEndpoint(id: "web.admin.psql.migrations.default") {
            Endpoint.psqlMigrations
        },
        ManifestRegisteredEndpoint(id: "web.admin.psql.partitions.default") {
            Endpoint.psqlPartitions
        },
        ManifestRegisteredEndpoint(id: "web.admin.psql.jobs.default") {
            Endpoint.psqlJobs(type: .runConfigDriven)
        },
        ManifestRegisteredEndpoint(id: "web.admin.valkey.bloom-filters.rebuild.default") {
            Endpoint.valkeyRebuildBloomFilter(filter: .entityCache)
        },
        ManifestRegisteredEndpoint(id: "web.admin.valkey.cache-groups.default") {
            Endpoint.valkeyCacheGroups
        },
        ManifestRegisteredEndpoint(id: "web.admin.valkey.caches.clear.default") {
            Endpoint.valkeyClearCache(group: "posts")
        },
        ManifestRegisteredEndpoint(id: "web.admin.valkey.flush.default") {
            Endpoint.valkeyFlush(concern: .blooms)
        },
        ManifestRegisteredEndpoint(id: "native.feature-flags.default") {
            Endpoint.featureFlags
        },
        ManifestRegisteredEndpoint(id: "native.captcha-config.default") {
            Endpoint.captchaConfig
        },
        ManifestRegisteredEndpoint(id: "native.hacker-news-config.default") {
            Endpoint.hackerNewsConfig
        },
        ManifestRegisteredEndpoint(id: "native.dynamic-config.namespaces.developer") {
            Endpoint.dynamicConfigNamespaces
        },
        ManifestRegisteredEndpoint(id: "native.dynamic-config.namespace.typed") {
            Endpoint.dynamicConfigNamespace("recaptcha-config")
        },
        ManifestRegisteredEndpoint(id: "native.dynamic-config.namespace.string") {
            Endpoint.dynamicConfigNamespace("app-attestation-config")
        },
        ManifestRegisteredEndpoint(id: "native.dynamic-config.namespace.integer") {
            Endpoint.dynamicConfigNamespace("post-content-limits-config")
        },
        ManifestRegisteredEndpoint(id: "native.dynamic-config.update.changed") {
            Endpoint.updateDynamicConfigNamespace(
                "feature-flags", field: "fediverse", value: .boolean(true), expected: .boolean(false)
            )
        },
        ManifestRegisteredEndpoint(id: "native.dynamic-config.update.no-op") {
            Endpoint.updateDynamicConfigNamespace(
                "feature-flags", field: "fediverse", value: .boolean(false), expected: .boolean(false)
            )
        },
        ManifestRegisteredEndpoint(id: "native.dynamic-config.update.conflict") {
            Endpoint.updateDynamicConfigNamespace(
                "feature-flags", field: "fediverse", value: .boolean(false), expected: .boolean(true)
            )
        },
        ManifestRegisteredEndpoint(id: "native.dynamic-config.update.conflict-related-settings") {
            Endpoint.updateDynamicConfigNamespace(
                "vote-weight-config", field: "threshold_30_days_ms",
                value: .number(1_296_000_000), expected: .number(2_592_000_000)
            )
        },
        ManifestRegisteredEndpoint(id: "native.dynamic-config.update.saved-not-applied") {
            Endpoint.updateDynamicConfigNamespace(
                "feature-flags", field: "fediverse", value: .boolean(true), expected: .boolean(false)
            )
        },
        ManifestRegisteredEndpoint(id: "native.dynamic-config.history.default") {
            Endpoint.dynamicConfigHistory("feature-flags")
        }
    ]
}
