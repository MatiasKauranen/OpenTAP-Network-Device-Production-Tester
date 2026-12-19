using Xunit;

// OpenTAP component settings are process-wide; each test owns a separate settings root.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
