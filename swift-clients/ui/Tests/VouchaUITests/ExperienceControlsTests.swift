import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class ExperienceControlsTests: NativeRouteSurfaceViewModelTestCase {
    private func fields(_ model: NativePostComposeViewModel) -> some View {
        NativeExperienceFields(viewModel: model).environment(\.locale, Locale(identifier: "en"))
    }

    private func text(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: .english)
    }

    func testApprovedCardOptInsResetOnChangingSubjectAndDisappearWithoutAccess() throws {
        let model = try NativePostComposeViewModel(
            client: makeClient(),
            initialPostType: .experience,
            currentUserId: "self"
        )
        let subjects = try JSONDecoder.vouchaFixtureDecoder.decode(
            Page<ExperienceSubjectOption>.self, from: ApiFixtureLoader.data("native.my.experience-subjects")
        )
        model.profileState.subjects = subjects.results
        model.profileState.ready = true
        model.experienceTemplateKey = .creditCard
        model.experience = .example()
        let toggles = try fields(model).inspect().findAll(ViewType.Toggle.self)
        XCTAssertEqual(toggles.count, 2)
        for toggle in toggles {
            try toggle.tap()
        }
        XCTAssertTrue(model.experience.saveProfile)
        XCTAssertTrue(model.experience.saveApproval)
        let picker = try NativeExperienceFields(viewModel: model).subjectFields.inspect().find(ViewType.Picker.self)
        let awaiting = try XCTUnwrap(subjects.results.last)
        try picker.select(value: Optional(awaiting.individualId))
        XCTAssertTrue(model.profileState.awaitingAccess)
        XCTAssertFalse(model.experience.saveProfile)
        XCTAssertFalse(model.experience.saveApproval)
        XCTAssertTrue(try fields(model).inspect().findAll(ViewType.Toggle.self).isEmpty)
    }

    func testCurrencyLocksUntilBankAmountsAreCleared() throws {
        let model = NativePostComposeViewModel(client: nil, initialPostType: .experience)
        model.title = "Bank bonus"
        model.experienceTemplateKey = .bankAccount
        model.experience = .example()
        let form = ExperienceFinanceFields(values: Binding(
            get: { model.experience.finances }, set: { model.experience.finances = $0 }
        ), template: .bankAccount)
            .environment(\.locale, Locale(identifier: "en"))
        try form.inspect().find(ViewType.Picker.self).select(value: "jpy")
        XCTAssertEqual(model.experience.finances.currency, "jpy")
        model.experience.finances.bonus = "200"
        XCTAssertTrue(model.canSubmit)
        XCTAssertTrue(try form.inspect().find(ViewType.Picker.self).isDisabled())
        XCTAssertNoThrow(try form.inspect().find(text: text(.sharedExperienceTemplateFormClearAmountToChangeCurrency)))
        model.experience.finances.bonus = "0.5"
        XCTAssertNoThrow(try form.inspect().find(text: text(.sharedExperienceFormFieldInvalid)))
        XCTAssertFalse(model.canSubmit)
        model.experience.finances.bonus = ""
        XCTAssertFalse(try form.inspect().find(ViewType.Picker.self).isDisabled())
        XCTAssertNoThrow(try form.inspect().find(text: text(.sharedExperienceTemplateAccountTypeSavings)))
    }

    func testRemovingThePrimaryTopicReturnsToFreeForm() throws {
        let model = NativePostComposeViewModel(client: nil, initialPostType: .experience)
        model.experienceTemplateKey = .creditCard
        model.experience = .example()
        model.experience.finances.score = "740-799"
        try fields(model).inspect().find(button: text(.sharedExperienceTemplateFormRemoveTopic)).tap()
        XCTAssertTrue(model.experience.topics.isEmpty)
        XCTAssertNil(model.experienceTemplateKey)
        XCTAssertTrue(model.experience.finances.score.isEmpty)
        XCTAssertNoThrow(try fields(model).inspect().find(text: text(.sharedExperienceTemplateFormTopicRequired)))
        XCTAssertThrowsError(try fields(model).inspect().find(ViewType.TextEditor.self))
    }

    func testSelectingASearchResultAndChoosingFreeFormDropsTheCardFields() async throws {
        let model = try NativePostComposeViewModel(client: makeClient(), initialPostType: .experience)
        CannedFeedURLProtocol.handlers["/api/v1/topics"] = (
            ApiFixtureLoader.data("native.topics.search.experience"),
            200
        )
        model.topicSearch.query = "card"
        await model.loadTopics()
        try fields(model).inspect().find(button: "Fixture Rewards Card").tap()
        XCTAssertEqual(model.experienceTemplateKey, .creditCard)
        XCTAssertTrue(model.topicSearch.query.isEmpty)
        model.experience.finances.score = "740-799"
        try fields(model).inspect().find(ViewType.Picker.self).select(value: ExperienceTemplateKey?.none)
        XCTAssertNil(model.experienceTemplateKey)
        XCTAssertTrue(model.experience.finances.score.isEmpty)
        XCTAssertEqual(model.experience.topics.count, 1)
    }
}
