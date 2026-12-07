// CultureService writes CultureInfo.DefaultThreadCurrent(UI)Culture, which is process-wide: with test classes running
// in parallel, a test on German settings changes the dates a test on English settings renders.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
