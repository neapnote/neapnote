using Android.Content;
using Neapnote.Core.Platform;

namespace Neapnote.App;

/// <summary>
/// The language choice as plain text in private SharedPreferences, read before the database is
/// open. It holds exactly one culture name and nothing else; excluded from backups like every sharedpref file.
/// </summary>
internal sealed class AndroidStartupCultureHint : IStartupCultureHint
{
    private const string FileName = "startup_hint";
    private const string CultureKey = "culture";

    public string? Read() => Preferences().GetString(CultureKey, null);

    public void Write(string? culture)
    {
        var editor = Preferences().Edit()!;
        if (culture is null)
        {
            editor.Remove(CultureKey);
        }
        else
        {
            editor.PutString(CultureKey, culture);
        }

        // Asynchronous on purpose: a lost write only shows the next start in the system language once.
        editor.Apply();
    }

    private static ISharedPreferences Preferences() =>
        Android.App.Application.Context.GetSharedPreferences(FileName, FileCreationMode.Private)!;
}
