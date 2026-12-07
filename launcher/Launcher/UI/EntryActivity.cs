using Android.App;
using Android.Content;
using Android.OS;
using Launcher.Tool;

namespace Launcher.UI;

/// <summary>
/// Lightweight launcher entry trampoline.
/// Tapping the home screen icon immediately resumes the running <c>:game</c> task if alive;
/// otherwise opens <see cref="LauncherActivity"/> in its own Recents task.
/// Switching to the Launcher card in Recents bypasses this activity completely.
/// </summary>
[Activity(
    Label = "@string/app_name",
    Icon = "@drawable/smapi_icon",
    MainLauncher = true,
    Exported = true,
    Theme = "@android:style/Theme.Translucent.NoTitleBar",
    NoHistory = true,
    ExcludeFromRecents = true,
    TaskAffinity = "")]
public sealed class EntryActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        try
        {
            if (GameProcessTool.IsGameRunning(this))
            {
                GameProcessTool.BringGameToFront(this);
            }
            else
            {
                var intent = new Intent(this, typeof(LauncherActivity));
                intent.AddFlags(ActivityFlags.NewTask);
                if (Intent?.Extras is not null)
                    intent.PutExtras(Intent.Extras);
                StartActivity(intent);
            }
        }
        finally
        {
            Finish();
            OverridePendingTransition(0, 0);
        }
    }
}
