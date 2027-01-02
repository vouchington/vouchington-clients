import VouchaAPI
import VouchaModels

private let slug = "test-community"
private let suite = "00000000-0000-7000-8000-000000009102"
private let key = "00000000-0000-7000-8000-000000009101"

let personalEvalRequests: [String: Endpoint] = [
    "native.personal-evals.options": .personalEvals(slug),
    "native.personal-evals.older": .personalEvals(slug, before: suite),
    "native.personal-evals.cases": .personalEvalCases(suite),
    "native.personal-evals.save-key": .saveEvalKey(slug, provider: "openai", key: "fixture-only-demo"),
    "native.personal-evals.create-suite": .createEvalSuite(
            slug, rule: "Mentions train travel", text: "The train leaves at nine.",
            matches: true, action: "record_only"
        ),
    "native.personal-evals.run": .runPersonalEval(slug, set: suite, key: key),
    "native.personal-evals.my-keys": .myEvalKeys(),
    "native.personal-evals.remove-key": .removeEvalKey(key)
]

let personalEvalCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.personal-evals.options") {
        try assertFixtureCoversDTO($0, as: PersonalEvalOptions.self)
    },
    RegisteredFixture(id: "native.personal-evals.older") {
        try assertFixtureCoversDTO($0, as: PersonalEvalOptions.self)
    },
    RegisteredFixture(id: "native.personal-evals.cases") {
        try assertFixtureCoversDTO($0, as: Page<PersonalEvalCase>.self)
    },
    RegisteredFixture(id: "native.personal-evals.save-key") {
        try assertFixtureCoversDTO($0, as: PersonalEvalSavedKey.self)
    },
    RegisteredFixture(id: "native.personal-evals.create-suite") {
        try assertFixtureCoversDTO($0, as: PersonalEvalAdmission.self)
    },
    RegisteredFixture(id: "native.personal-evals.run") {
        try assertFixtureCoversDTO($0, as: PersonalEvalAdmission.self)
    },
    RegisteredFixture(id: "native.personal-evals.my-keys") {
        try assertFixtureCoversDTO($0, as: PersonalEvalKeys.self)
    },
    RegisteredFixture(id: "native.personal-evals.remove-key") {
        try assertFixtureCoversDTO($0, as: PersonalEvalRemovedKey.self)
    }
]
