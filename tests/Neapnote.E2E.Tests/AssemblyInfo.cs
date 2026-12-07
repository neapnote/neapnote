// One DevHost and one Chromium at a time: the collections have their own DevHost each, and the sandbox has little memory.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
