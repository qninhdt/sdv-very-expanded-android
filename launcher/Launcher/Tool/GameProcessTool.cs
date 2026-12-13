using Android.App;
using Android.Content;

namespace Launcher.Tool;

internal static class GameProcessTool
{
    public static bool IsGameRunning(Context context) => SMAPIActivity.IsAlive;

    public static bool BringGameToFront(Context context)
    {
        if (!SMAPIActivity.IsAlive)
            return false;

        context.StartActivity(new Intent(context, typeof(SMAPIActivity)));
        return true;
    }
}
