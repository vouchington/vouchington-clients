import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaModels

extension NativePostComposeViewModel {
    func attestedCreateEndpoint(_ endpoint: Endpoint) async -> Endpoint? {
        guard let appAttestationService, appAttestationService.isSupported else { return nil }
        let actionTag: AppAttestActionTag = communityIdOrSlug == nil ? .postsCreate : .communitiesCreatePost
        guard let headers = try? await appAttestationService.assertionHeaders(actionTag: actionTag) else {
            return nil
        }
        return endpoint.withHeaders(headers)
    }

    func submit(
        client: APIClient,
        attested: Endpoint?,
        turnstile: Endpoint?,
        canonicalIntent: String,
        profileUpdate: ExperienceProfileWrite?
    ) async {
        guard let composeEpoch, let endpoint = attested ?? turnstile else {
            recordDraft()
            state = .required(.turnstile)
            return
        }
        do {
            let response: PostEnvelope? = try await emailVerificationGate.perform(rollbackOnFailure: {
                recordDraft()
                turnstileToken = nil
            }, {
                do {
                    return try await client.send(endpoint, expectedSessionEpoch: composeEpoch)
                } catch let error as VouchaError
                    where attested != nil && error.isRecoverableByTurnstileFallback {
                    if error.isAttestationKeyRejected {
                        appAttestationService?.forgetCachedKey()
                    }
                    if let turnstile { return try await client.send(turnstile, expectedSessionEpoch: composeEpoch) }
                    recordDraft()
                    state = .required(.turnstile)
                    return nil
                }
            })
            guard let response else { return }
            await contributionIdentity.complete(surface: "post", canonicalIntent: canonicalIntent)
            publishedPostId = response.post.id
            profileFailures = await profileUpdate?
                .save(client: client, epoch: composeEpoch, postId: response.post.id) ?? []
            if contributionCanonicalIntent == canonicalIntent {
                resetFormAfterPublish()
            } else {
                turnstileToken = nil
            }
            state = .loaded
        } catch let error as ContributionAdmissionFailure {
            state = .error(.api(statusCode: error.statusCode, preconditionCode: error.code))
        } catch let error as StructuredDataFieldFailure {
            experienceFieldError = experienceFormChangedSincePublish
                ? .sharedExperienceFormSubmitInvalid
                : experienceFieldMessage(for: error)
            state = .error(.api(statusCode: 422, preconditionCode: error.code))
        } catch let error as VouchaError {
            state = .error(error)
        } catch {
            state = .error(.api(statusCode: 0, preconditionCode: nil))
            logger.error("Publish failed: \(error.localizedDescription)")
        }
    }
}
