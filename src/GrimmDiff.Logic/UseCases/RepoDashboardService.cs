using System.Diagnostics;
using GrimmDiff.Logic.Abstracts.Models;
using GrimmDiff.Logic.Abstracts.Policies;
using GrimmDiff.Logic.Abstracts.Ports;

namespace GrimmDiff.Logic.UseCases;

public sealed class RepoDashboardService(IRepoDashboardInventoryPort inventory, IRepoDashboardProviderPort provider,
    IRepoDashboardGroupNamingPort? groupNaming = null)
{
    public async Task<RepoDashboardInventoryModel> PrepareAsync(string path,
        CancellationToken cancellationToken = default)
    {
        var files = await inventory.ReadAsync(path, cancellationToken);
        return RepoDashboardHierarchyBuilder.Prepare(files);
    }

    public async Task<RepoDashboardResultModel> AnalyzeAsync(RepoDashboardInventoryModel prepared, string language,
        CancellationToken cancellationToken = default)
    {
        var elapsed = Stopwatch.StartNew();
        var result = await provider.AnalyzeAsync(prepared, language, cancellationToken);
        var attached = RepoDashboardHierarchyBuilder.Attach(prepared, result);
        var groups = RepoDashboardGroupingPolicy.Build(attached.Modules, attached.Nodes, attached.Edges, language);
        IReadOnlyList<RepoDashboardGroupSuggestionModel> suggestions = [];
        var remaining = TimeSpan.FromMinutes(10) - elapsed.Elapsed;
        if (groupNaming is not null && groups.Count > 0 && remaining > TimeSpan.Zero)
        {
            using var namingBudget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            namingBudget.CancelAfter(remaining);
            try
            {
                suggestions = await groupNaming.SuggestAsync(attached, groups, language, namingBudget.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Naming is optional; the local hierarchy remains usable when the analysis budget expires.
            }
        }
        return attached with
        {
            Groups = RepoDashboardGroupNamingPolicy.Apply(groups, attached.Modules, attached.Nodes, suggestions),
            FilePaths = prepared.FilePaths.Count > 0 ? prepared.FilePaths :
                prepared.Files.Select(file => file.Path).ToArray(),
            EligibleFilePaths = prepared.Files.Select(file => file.Path).ToArray()
        };
    }
}
