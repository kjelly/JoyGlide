// Some tests mutate Program._config (static), so run tests sequentially to
// avoid cross-test races on that shared state.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
