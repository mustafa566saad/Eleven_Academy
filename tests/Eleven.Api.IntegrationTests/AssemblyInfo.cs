using Xunit;

// Disable parallel test execution across test classes because integration tests
// share the local development database and perform scoped whole-table reorders.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

