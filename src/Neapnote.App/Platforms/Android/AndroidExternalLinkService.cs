using Android.Content;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Platform;
using AUri = Android.Net.Uri;

namespace Neapnote.App;

/// <summary>
/// Hands a project address to the browser (<c>ACTION_VIEW</c>, browsable) or the mail app (<c>ACTION_SENDTO</c>),
/// started from the current activity. Only addresses of <see cref="ExternalLinkGuard"/> go out; the app's WebView
/// itself still navigates nowhere. Nothing is resolved beforehand, so no package visibility is needed: when no app
/// takes the intent, the start fails and the caller copies the address instead.
/// </summary>
internal sealed partial class AndroidExternalLinkService(ILogger<AndroidExternalLinkService> logger) : IExternalLinkService
{
    public bool IsAvailable => true;

    public Task<bool> OpenAsync(Uri address, CancellationToken cancellationToken = default)
    {
        if (!ExternalLinkGuard.IsAllowed(address))
        {
            LinkRefused(logger);
            return Task.FromResult(false);
        }

        var mail = ExternalLinkGuard.IsMail(address);
        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (Platform.CurrentActivity is not { IsFinishing: false } activity)
            {
                LinkNotOpened(logger, mail ? "mail" : "web", "NoActivity");
                return false;
            }

            var intent = new Intent(mail ? Intent.ActionSendto : Intent.ActionView, AUri.Parse(address.OriginalString));
            if (!mail)
            {
                intent.AddCategory(Intent.CategoryBrowsable);
            }

            try
            {
                activity.StartActivity(intent);
                LinkOpened(logger, mail ? "mail" : "web");
                return true;
            }
            catch (Exception ex) when (ex is ActivityNotFoundException or Java.Lang.SecurityException)
            {
                LinkNotOpened(logger, mail ? "mail" : "web", ex.GetType().Name);
                return false;
            }
        });
    }

    [LoggerMessage(EventId = 4301, Level = LogLevel.Debug, Message = "Project address handed to another app ({Kind}).")]
    private static partial void LinkOpened(ILogger logger, string kind);

    [LoggerMessage(EventId = 4302, Level = LogLevel.Warning, Message = "Project address not opened ({Kind}): {ErrorType}.")]
    private static partial void LinkNotOpened(ILogger logger, string kind, string errorType);

    [LoggerMessage(EventId = 4303, Level = LogLevel.Warning, Message = "Address outside the allowed list refused.")]
    private static partial void LinkRefused(ILogger logger);
}
