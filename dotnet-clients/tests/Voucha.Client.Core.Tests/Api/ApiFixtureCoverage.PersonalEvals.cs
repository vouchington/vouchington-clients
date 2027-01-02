using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Tests.Api;

internal static partial class ApiFixtureCoverage
{
  public static Dictionary<string, ApiRequest> WithPersonalEvalEndpoints(this Dictionary<string, ApiRequest> registry)
  {
    const string slug = "test-community";
    const string suite = "00000000-0000-7000-8000-000000009102";
    const string key = "00000000-0000-7000-8000-000000009101";
    registry["native.personal-evals.options"] = VouchaApiEndpoints.PersonalEvals(slug);
    registry["native.personal-evals.older"] = VouchaApiEndpoints.PersonalEvals(slug, suite);
    registry["native.personal-evals.cases"] = VouchaApiEndpoints.PersonalEvalCases(suite);
    registry["native.personal-evals.save-key"] = VouchaApiEndpoints.SaveEvalKey(slug, "openai", "fixture-only-demo");
    registry["native.personal-evals.create-suite"] = VouchaApiEndpoints.CreateEvalSuite(
        slug, "Mentions train travel", "The train leaves at nine.", true, "record_only");
    registry["native.personal-evals.run"] = VouchaApiEndpoints.RunPersonalEval(slug, suite, key);
    registry["native.personal-evals.my-keys"] = VouchaApiEndpoints.MyEvalKeys();
    registry["native.personal-evals.remove-key"] = VouchaApiEndpoints.RemoveEvalKey(key);
    return registry;
  }
}
