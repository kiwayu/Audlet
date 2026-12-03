using Xunit.Abstractions;
using Xunit.Sdk;

namespace Audlet.Tests.E2E;

// Thrown by a test that finds the desktop cannot run it; a [SkippableFact] test reports it as skipped, with this reason,
// instead of failed. xunit 2 has no way of its own to skip a test once it has started.
public sealed class SkipException(string reason) : Exception(reason);

[XunitTestCaseDiscoverer("Audlet.Tests.E2E.SkippableFactDiscoverer", "Audlet.Tests")]
public sealed class SkippableFactAttribute : FactAttribute;

public sealed class SkippableFactDiscoverer(IMessageSink diagnostics) : IXunitTestCaseDiscoverer
{
    public IEnumerable<IXunitTestCase> Discover(ITestFrameworkDiscoveryOptions options, ITestMethod method, IAttributeInfo fact) =>
        [new SkippableTestCase(diagnostics, options.MethodDisplayOrDefault(), options.MethodDisplayOptionsOrDefault(), method)];
}

public sealed class SkippableTestCase : XunitTestCase
{
    [Obsolete("For the runner, which rebuilds a test case from what it saved of it")]
    public SkippableTestCase() { }

    public SkippableTestCase(IMessageSink diagnostics, TestMethodDisplay display, TestMethodDisplayOptions options, ITestMethod method)
        : base(diagnostics, display, options, method) { }

    public override async Task<RunSummary> RunAsync(IMessageSink diagnostics, IMessageBus bus, object[] args, ExceptionAggregator aggregator, CancellationTokenSource cancel)
    {
        var skips = new SkipBus(bus);
        var summary = await base.RunAsync(diagnostics, skips, args, aggregator, cancel);
        summary.Failed -= skips.Count;
        summary.Skipped += skips.Count;
        return summary;
    }

    // Passes every message on, except a failure by SkipException, which goes on as a skip with its reason.
    private sealed class SkipBus(IMessageBus bus) : IMessageBus
    {
        public int Count;

        public bool QueueMessage(IMessageSinkMessage message)
        {
            if (message is not ITestFailed { ExceptionTypes: [var type, ..] } failed || type != typeof(SkipException).FullName) return bus.QueueMessage(message);
            Count++;
            return bus.QueueMessage(new TestSkipped(failed.Test, failed.Messages[0]));
        }

        public void Dispose() { }
    }
}
