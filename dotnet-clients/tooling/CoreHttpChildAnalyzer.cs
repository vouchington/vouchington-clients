using System;
using System.Collections.Immutable;
using Codartis.NsDepCop.ParserAdapter.Roslyn;
using Codartis.NsDepCop.RoslynAnalyzer;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

// NsDepCop checks Disallowed before any Allowed rule. Use its dependency walker and
// diagnostic for the one restriction that needs exceptions to a wildcard denial.
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CoreHttpChildAnalyzer : DiagnosticAnalyzer
{
  private static readonly SyntaxNodeAnalyzer Walker = new();

  public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
    [DiagnosticDefinitions.IllegalDependency];

  public override void Initialize(AnalysisContext context)
  {
    context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
    context.EnableConcurrentExecution();
    context.RegisterSyntaxNodeAction(CheckDependency,
      SyntaxKind.IdentifierName, SyntaxKind.GenericName, SyntaxKind.DefaultLiteralExpression);
  }

  private static void CheckDependency(SyntaxNodeAnalysisContext context)
  {
    foreach (var dependency in Walker.GetTypeDependencies(context.Node, context.SemanticModel))
    {
      var from = dependency.FromNamespaceName;
      var to = dependency.ToNamespaceName;
      if (!to.StartsWith("System.Net.Http.", StringComparison.Ordinal) || from == to ||
          IsTransport(from, "Voucha.Client.Core.Api") || IsTransport(from, "Voucha.Client.Core.Agent"))
        continue;

      context.ReportDiagnostic(Diagnostic.Create(DiagnosticDefinitions.IllegalDependency,
        context.Node.GetLocation(), from, to, dependency.FromTypeName, dependency.ToTypeName, ""));
    }
  }

  private static bool IsTransport(string source, string root) =>
    source == root || source.StartsWith(root + ".", StringComparison.Ordinal);
}
