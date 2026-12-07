using System;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;

namespace StardewModdingAPI.Mobile;

internal static class AndroidMainThread
{
    private static readonly Func<bool> IsOnGameThread = typeof(Game).Assembly
        .GetType("Microsoft.Xna.Framework.Threading", throwOnError: true)!
        .GetMethod("IsOnUIThread", BindingFlags.Public | BindingFlags.Static)!
        .CreateDelegate<Func<bool>>();

    internal static bool IsOnMainThread => IsOnGameThread();
    internal static bool IsOnBackgroundThread => IsOnMainThread is false;

    public static void InvokeOnMainThread(Action callback, string? taskName = null)
    {
        var task = new Task(() => { callback(); });
        AndroidSModHooks.AddTaskRunOnMainThread(task, taskName);
        task.Wait();
    }
}
