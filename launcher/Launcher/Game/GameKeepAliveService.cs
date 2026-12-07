using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Launcher.UI;
using System;

namespace Launcher.Game;

/// <summary>
/// Lightweight foreground service kept active only while a live <see cref="SMAPIActivity"/>
/// session is open. Lowers the process <c>oom_score_adj</c> from ~700 (cached/previous) to ~200
/// (perceptible) so HyperOS/Android lmkd does not immediately kill the ~2.2GB game when the user
/// briefly switches to Chrome, Messenger, or Recents.
/// </summary>
[Service(
    Name = "abc.smapi.gameloader.GameKeepAliveService",
    Exported = false,
    ForegroundServiceType = ForegroundService.TypeSpecialUse)]
public sealed class GameKeepAliveService : Service
{
    const string ChannelId = "smapi_game_session";
    const int NotificationId = 1001;

    public static void Start(Context context)
    {
        try
        {
            var intent = new Intent(context, typeof(GameKeepAliveService));
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
                context.StartForegroundService(intent);
            else
                context.StartService(intent);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GameKeepAliveService.Start failed (non-fatal): " + ex.Message);
        }
    }

    public static void Stop(Context context)
    {
        try
        {
            var intent = new Intent(context, typeof(GameKeepAliveService));
            context.StopService(intent);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GameKeepAliveService.Stop failed (non-fatal): " + ex.Message);
        }
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            EnsureChannel();

            var tapIntent = new Intent(this, typeof(EntryActivity));
            tapIntent.AddFlags(ActivityFlags.NewTask);
            var pendingFlags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
            var pendingIntent = PendingIntent.GetActivity(this, 0, tapIntent, pendingFlags);

            var builder = Build.VERSION.SdkInt >= BuildVersionCodes.O
                ? new Notification.Builder(this, ChannelId)
                : new Notification.Builder(this);

            var notification = builder
                .SetContentTitle("Stardew Valley")
                .SetContentText("Game session running - tap to resume")
                .SetSmallIcon(Resource.Drawable.smapi_icon)
                .SetOngoing(true)
                .SetContentIntent(pendingIntent)
                .Build();

            if (Build.VERSION.SdkInt >= BuildVersionCodes.UpsideDownCake)
                StartForeground(NotificationId, notification, ForegroundService.TypeSpecialUse);
            else
                StartForeground(NotificationId, notification);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GameKeepAliveService.OnStartCommand error: " + ex.Message);
            StopSelf();
        }

        return StartCommandResult.NotSticky;
    }

    public override void OnTaskRemoved(Intent? rootIntent)
    {
        // Only exit if the user swiped the Game task (SMAPIActivity) away in Recents,
        // NOT if they swiped the Launcher card away while keeping the game running.
        string? cls = rootIntent?.Component?.ClassName;
        if (cls is null || cls.Contains(nameof(SMAPIActivity), StringComparison.Ordinal))
        {
            Console.WriteLine("GameKeepAliveService.OnTaskRemoved(): game task removed from Recents, exiting cleanly");
            try { StopForeground(StopForegroundFlags.Remove); } catch { }
            StopSelf();
            Android.OS.Process.KillProcess(Android.OS.Process.MyPid());
            return;
        }
        base.OnTaskRemoved(rootIntent);
    }

    public override void OnDestroy()
    {
        try
        {
            StopForeground(StopForegroundFlags.Remove);
        }
        catch
        {
        }
        base.OnDestroy();
    }

    void EnsureChannel()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O)
            return;

        var nm = GetSystemService(NotificationService) as NotificationManager;
        if (nm is null || nm.GetNotificationChannel(ChannelId) is not null)
            return;

        var channel = new NotificationChannel(ChannelId, "Active Game Session", NotificationImportance.Low)
        {
            Description = "Keeps the active Stardew Valley session alive while switching apps."
        };
        channel.SetShowBadge(false);
        nm.CreateNotificationChannel(channel);
    }
}
