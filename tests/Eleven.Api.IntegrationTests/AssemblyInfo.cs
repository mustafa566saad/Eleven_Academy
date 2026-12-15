using Xunit;

// Disable parallel test execution across test classes because integration tests
// share an isolated test database and perform scoped whole-table reorders.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
