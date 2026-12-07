namespace Neapnote.Core.Platform;

public enum BackAction
{
    /// <summary>Close the topmost open sheet.</summary>
    CloseSheet,

    /// <summary>Go to the previous page of the app.</summary>
    GoBack,

    /// <summary>No earlier page within the app: go to the start page.</summary>
    GoHome,

    /// <summary>Move the app to the background (only on the start page).</summary>
    LeaveApp,

    /// <summary>Do nothing: the page is busy with something that must not be left (deleting the read values).</summary>
    Stay,
}

/// <summary>What the system back button does (platform-free so that it can be tested).</summary>
public static class BackNavigation
{
    /// <param name="hasOpenSheet">A sheet (modal dialog) is open.</param>
    /// <param name="path">The current path of the app, e.g. <c>/history</c>.</param>
    /// <param name="historyIndex">Position in the app's own navigation history; 0 means nothing earlier within the app.</param>
    /// <param name="busy">
    /// The page marks a running action that must not be left (<c>data-busy</c>), also inside an open sheet.
    /// </param>
    public static BackAction Decide(bool hasOpenSheet, string? path, int historyIndex, bool busy = false)
    {
        if (busy)
        {
            return BackAction.Stay;
        }

        if (hasOpenSheet)
        {
            return BackAction.CloseSheet;
        }

        var normalized = (path ?? "").Split('?', '#')[0].Trim('/').ToLowerInvariant();

        // The start page leaves the app. So does the onboarding: it has no earlier page and no way home.
        if (normalized is "" or "onboarding")
        {
            return BackAction.LeaveApp;
        }

        return historyIndex > 0 ? BackAction.GoBack : BackAction.GoHome;
    }
}
