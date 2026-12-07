using Android.App;
using Android.Content;
using System;

namespace Launcher.Tool;

/// <summary>
/// Tracks and resumes the live <see cref="SMAPIActivity"/> task within the shared process.
/// Keeping Launcher and Game in a single process avoids duplicating the ~350MB .NET runtime
/// and keeps the process foreground (oom_score_adj=0) when switching between Game and Launcher.
/// </summary>
internal static class GameProcessTool
{
    const string GameActivitySimpleName = nameof(SMAPIActivity);

    public static bool IsGameRunning(Context context)
    {
        return SMAPIActivity.IsAlive;
    }

    public static bool BringGameToFront(Context context)
    {
        if (!SMAPIActivity.IsAlive)
            return false;

        try
        {
            var am = context.GetSystemService(Context.ActivityService) as ActivityManager;
            var tasks = am?.AppTasks;
            if (tasks is not null)
            {
                foreach (var task in tasks)
                {
                    if (IsGameTask(task))
                    {
                        task.MoveToFront();
                        return true;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GameProcessTool.MoveToFront fallback: " + ex.Message);
        }

        // Fallback: SingleTask SMAPIActivity brings the existing game task straight to front.
        var intent = new Intent(context, typeof(SMAPIActivity));
        intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ReorderToFront);
        context.StartActivity(intent);
        return true;
    }

    static bool IsGameTask(ActivityManager.AppTask task)
    {
        try
        {
            var info = task.TaskInfo;
            if (info is null)
                return false;

            string? className = info.BaseIntent?.Component?.ClassName
                ?? info.BaseActivity?.ClassName
                ?? info.TopActivity?.ClassName;

            return !string.IsNullOrEmpty(className)
                && className.Contains(GameActivitySimpleName, StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }
}
