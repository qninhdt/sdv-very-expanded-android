using _Microsoft.Android.Resource.Designer;
using Android;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using Google.Android.Material.Dialog;
using Google.Android.Material.ProgressIndicator;
using Google.Android.Material.SwitchMaterial;
using Launcher.Game;
using Launcher.Provisioning;
using System.IO;
using System;
using System.Threading;
using System.Threading.Tasks;
using OperationCanceledException = System.OperationCanceledException;

namespace Launcher.UI;

internal sealed class UpdateDialog
{
    static bool open;
    internal const int NotificationPermissionRequest = 1541;

    readonly Activity activity;
    readonly TextView status;
    readonly TextView notes;
    readonly LinearProgressIndicator progress;
    readonly AndroidX.AppCompat.App.AlertDialog dialog;
    readonly CancellationTokenSource lifetime = new();
    Button action = null!;
    UpdateManifest.Release? release;
    bool busy;

    UpdateDialog(Activity activity)
    {
        this.activity = activity;
        var context = new ContextThemeWrapper(activity, Resource.Style.Theme_SMAPILauncher_UpdateDialog);
        int padding = UI.Dp(context, 24);
        var content = new LinearLayout(context) { Orientation = Orientation.Vertical };
        content.SetPadding(padding, UI.Dp(context, 4), padding, 0);
        content.AddView(new TextView(context) { Text = $"{L10nTool.T("Installed version")} {ApkTool.AppVersion}" });
        int? installedContent = BundleProvisioner.ContentStore.Installed?.Version;
        content.AddView(new TextView(context) { Text = $"{L10nTool.T("Content version")} {installedContent}" });
        if (BundleProvisioner.Runtime.Version > 0)
            content.AddView(new TextView(context) { Text = $"Runtime {BundleProvisioner.Runtime.Version}" });
        status = new TextView(context);
        status.SetPadding(0, UI.Dp(context, 8), 0, UI.Dp(context, 8));
        content.AddView(status);
        notes = new TextView(context);
        content.AddView(notes);

        progress = new LinearProgressIndicator(context) { Max = 100, Visibility = ViewStates.Gone };
        content.AddView(progress, ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);

        var notifications = new SwitchMaterial(context)
        {
            Text = L10nTool.T("Notify me about new updates"),
            Checked = ReleaseUpdater.NotificationsEnabled
        };
        notifications.SetMinHeight(UI.Dp(context, 48));
        notifications.CheckedChange += (_, e) =>
        {
            ReleaseUpdater.NotificationsEnabled = e.IsChecked;
            if (!e.IsChecked)
                return;

            if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
                && activity.CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
                activity.RequestPermissions([Manifest.Permission.PostNotifications], NotificationPermissionRequest);
            _ = CheckInBackground();
        };
        content.AddView(notifications);

        var scroll = new ScrollView(context);
        scroll.AddView(content);
        dialog = new MaterialAlertDialogBuilder(context)
            .SetTitle(L10nTool.T("SVVE updates"))
            .SetView(scroll)
            .SetNegativeButton(L10nTool.T("Close"), (_, _) => { })
            .SetPositiveButton(L10nTool.T("Check for updates"), (_, _) => { })
            .Create();
        dialog.DismissEvent += (_, _) =>
        {
            lifetime.Cancel();
            open = false;
        };
    }

    internal static void Show(Activity activity)
    {
        if (open || activity.IsFinishing || activity.IsDestroyed)
            return;
        var view = new UpdateDialog(activity);
        view.dialog.Show();
        open = true;
        view.action = view.dialog.GetButton((int)Android.Content.DialogButtonType.Positive);
        view.action.Click += async (_, _) => await view.ActAsync();
        _ = view.CheckAsync(refresh: false);
    }

    internal static async Task CheckInBackground()
    {
        if (!ReleaseUpdater.NotificationsEnabled)
            return;

        try
        {
            await ReleaseUpdater.CheckAsync(refresh: false, CancellationToken.None);
            ReleaseUpdater.NotifyIfAvailable();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"SVVE update check: {ex.Message}");
        }
    }

    async Task ActAsync()
    {
        if (busy)
            return;
        if (BundleProvisioner.HasPending)
        {
            dialog.Dismiss();
            activity.FinishAndRemoveTask();
            return;
        }

        if (release is null)
        {
            await CheckAsync(refresh: true);
            return;
        }

        try
        {
            if (!ReleaseUpdater.IsDownloaded(release))
            {
                SetBusy("Downloading update…", indeterminate: false);
                var downloadProgress = new Progress<long>(bytes =>
                {
                    if (lifetime.IsCancellationRequested)
                        return;
                    int percent = (int)(100d * bytes / release.Asset.Size);
                    progress.SetProgressCompat(percent, false);
                    status.Text = $"{L10nTool.T("Downloading update…")} {SizeText(bytes)} / {SizeText(release.Asset.Size)}";
                });
                await ReleaseUpdater.DownloadAsync(release, downloadProgress,
                    () => activity.RunOnUiThread(() =>
                    {
                        if (!lifetime.IsCancellationRequested)
                            SetBusy("Verifying update…", indeterminate: true);
                    }), lifetime.Token);
            }
            if (lifetime.IsCancellationRequested)
                return;

            if (release.IsApk)
            {
                bool started = ReleaseUpdater.Install(activity, release);
                status.Text = L10nTool.T(started
                    ? "APK ready. Follow Android’s prompts to install it."
                    : "Allow APK installation from SVVE, then tap Install update again.");
            }
            else
                ShowPending();
        }
        catch (Exception error) when (!lifetime.IsCancellationRequested && release.FullApk is not null
            && error is IOException or InvalidDataException)
        {
            release = release with { Asset = release.FullApk, FullApk = null };
            status.Text = $"{L10nTool.T("Patch failed. Download full APK?")} {SizeText(release.Asset.Size)}";
        }
        catch (FileNotFoundException) when (!lifetime.IsCancellationRequested)
        {
            await CheckAsync(refresh: true);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            ShowError(ex);
        }
        finally
        {
            SetIdle();
        }
    }

    void ShowPending()
    {
        status.Text = L10nTool.T("Update is ready. Close and reopen SVVE to apply the update.");
    }

    static string SizeText(long bytes) => bytes < 1024 * 1024
        ? $"{bytes / 1024d:0.0} KiB"
        : $"{bytes / (1024d * 1024):0.0} MiB";

    async Task CheckAsync(bool refresh)
    {
        if (BundleProvisioner.HasPending)
        {
            ShowPending();
            SetIdle();
            return;
        }

        SetBusy("Checking GitHub…", indeterminate: true);
        try
        {
            bool published = await ReleaseUpdater.CheckAsync(refresh, lifetime.Token);
            if (lifetime.IsCancellationRequested)
                return;

            ReleaseUpdater.NotifyIfAvailable();
            release = ReleaseUpdater.Available;
            notes.Text = release is null ? null : ReleaseUpdater.ReleaseNotes;
            status.Text = release is not null
                ? $"{L10nTool.T(release.RuntimeVersion.HasValue ? "Runtime" : release.IsApk ? "Available version" : "New content version")} {release.Version} · {SizeText(release.Asset.Size)}"
                : L10nTool.T(published ? "SVVE is up to date." : "No SVVE release has been published yet.");
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            release = null;
            ShowError(ex);
        }
        finally
        {
            SetIdle();
        }
    }

    void SetBusy(string message, bool indeterminate)
    {
        busy = true;
        status.Text = L10nTool.T(message);
        action.Enabled = false;
        progress.Visibility = ViewStates.Gone;
        progress.Indeterminate = indeterminate;
        if (!indeterminate)
            progress.SetProgressCompat(0, false);
        progress.Visibility = ViewStates.Visible;
    }

    void SetIdle()
    {
        busy = false;
        if (lifetime.IsCancellationRequested)
            return;

        progress.Visibility = ViewStates.Gone;
        action.Enabled = true;
        action.Text = L10nTool.T(BundleProvisioner.HasPending ? "Close game"
            : release is null ? "Check for updates"
            : ReleaseUpdater.IsDownloaded(release) ? "Install update" : "Download update");
    }

    void ShowError(Exception error)
    {
        Console.WriteLine(error);
        if (!lifetime.IsCancellationRequested)
            status.Text = error is System.IO.InvalidDataException
                ? L10nTool.T(error.Message)
                : L10nTool.T("Couldn’t complete the update. Check your connection and storage, then try again.");
    }
}
