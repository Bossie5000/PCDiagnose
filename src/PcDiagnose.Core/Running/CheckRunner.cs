using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;

namespace PcDiagnose.Core.Running;

public sealed class CheckRunner(IEnumerable<ICheck> checks, TimeSpan perCheckTimeout, TimeProvider? clock = null)
{
    const int MaxParallel = 4;
    readonly IReadOnlyList<ICheck> _checks = checks.ToList();
    readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<ScanResult> RunAsync(ScanContext ctx, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var started = _clock.GetUtcNow();
        var sw = Stopwatch.StartNew();
        var results = new CheckResult[_checks.Count];
        var done = 0;
        using var gate = new SemaphoreSlim(MaxParallel);

        async Task Run(int i)
        {
            var check = _checks[i];
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try { results[i] = Rules.Rules.Apply(await RunOneAsync(check, ctx, ct).ConfigureAwait(false), _clock.GetUtcNow()); }
            finally { gate.Release(); }
            progress?.Report(new ScanProgress(check.Id, Interlocked.Increment(ref done), _checks.Count));
        }

        var indexes = Enumerable.Range(0, _checks.Count).ToList();
        // Phase 1: live samplers together, nothing else running. Phase 2: everything else.
        await Task.WhenAll(indexes.Where(i => _checks[i] is ISamplingCheck).Select(Run)).ConfigureAwait(false);
        await Task.WhenAll(indexes.Where(i => _checks[i] is not ISamplingCheck).Select(Run)).ConfigureAwait(false);

        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";
        return new ScanResult(ScanResult.SchemaId, ScanId.New(started), started, sw.Elapsed, version, results);
    }

    async Task<CheckResult> RunOneAsync(ICheck check, ScanContext ctx, CancellationToken outer)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        cts.CancelAfter(perCheckTimeout);
        try
        {
            // WaitAsync stops waiting even if the check ignores cancellation (e.g. a blocking WMI call).
            var data = await Task.Run(() => check.CollectAsync(ctx, cts.Token), cts.Token).WaitAsync(cts.Token).ConfigureAwait(false);
            return new CheckResult(check.Id, Severity.Ok, "", "", data, null);
        }
        catch (OperationCanceledException) when (!outer.IsCancellationRequested)
        {
            return Unavailable(check.Id, $"Timed out after {perCheckTimeout.TotalSeconds:0.#} s");
        }
        catch (UnauthorizedAccessException)
        {
            return Unavailable(check.Id, "Access denied");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Unavailable(check.Id, ex.Message);
        }
    }

    static CheckResult Unavailable(string id, string reason) => new(id, Severity.Unavailable, id, "", new JsonObject(), reason);
}
