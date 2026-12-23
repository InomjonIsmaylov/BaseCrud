// The filter registry is thread-safe, but BaseCrudEntry.Options is a last-writer-wins static shared by all tests.
[assembly: CollectionBehavior(DisableTestParallelization = true)]