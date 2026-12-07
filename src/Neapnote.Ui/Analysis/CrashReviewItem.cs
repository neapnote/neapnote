using Neapnote.Core.Analysis;

namespace Neapnote.Ui.Analysis;

/// <summary>A crash day in the list of the crash review: its review and the crashes of that day as rows.</summary>
/// <param name="Labels">The crashes that began that day, as the history lists them ("Oct 26 23:30 – Oct 27 02:15 · moderate").</param>
/// <param name="Running">One of them is still running.</param>
public sealed record CrashReviewItem(CrashReview Review, IReadOnlyList<string> Labels, bool Running);
