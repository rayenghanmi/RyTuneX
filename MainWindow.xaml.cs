using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RyTuneX.Helpers;
using Windows.UI.ViewManagement;

namespace RyTuneX;

public sealed partial class MainWindow : WindowEx
{
    private readonly DispatcherQueue dispatcherQueue;
    private readonly UISettings settings;
    private static int _exitRequested = 0;

    public MainWindow()
    {
        InitializeComponent();
        LogHelper.Log("Initializing MainWindow");
        try
        {
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets/WindowIcon.ico"));
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogWarning($"Failed to set window icon: {ex.Message}");
        }

        Content = null;
        Title = "RyTuneX";

        dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        settings = new UISettings();
        settings.ColorValuesChanged += Settings_ColorValuesChanged;

        try
        {
            SetBackdrop();
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogWarning($"Failed to set window backdrop: {ex.Message}");
        }

        this.AppWindow.Closing += MainWindow_Closing;
        this.AppWindow.Changed += (s, args) =>
        {
            if (args.DidPresenterChange || args.DidSizeChange)
            {
                if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter op &&
                    op.State == Microsoft.UI.Windowing.OverlappedPresenterState.Minimized)
                {
                    MemoryHelper.TrimWorkingSet(force: true);
                }
            }
        };
        this.Activated += (s, args) =>
        {
            if (args.WindowActivationState == WindowActivationState.Deactivated)
            {
                MemoryHelper.TrimWorkingSet();
            }
        };
    }

    private async void MainWindow_Closing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs e)
    {
        try
        {
            // If an exit was already requested programmatically, allow the close to proceed.
            var exitRequested = Interlocked.CompareExchange(ref _exitRequested, 0, 0) == 1;
            if (!exitRequested && (OptimizationOptions.HasPendingToggleOperations || OperationCancellationManager.Count > 0 || OperationCancellationManager.HasExplicitOperations))
            {
                // Prevent immediate close
                e.Cancel = true;

                var dialog = new ContentDialog
                {
                    RequestedTheme = (this.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
                    Title = "MainWindow_OperationsInProgress_Title".GetLocalized(),
                    Content = "MainWindow_OperationsInProgress_Content".GetLocalized(),
                    PrimaryButtonText = "MainWindow_OperationsInProgress_Wait".GetLocalized(),
                    CloseButtonText = "MainWindow_OperationsInProgress_Cancel".GetLocalized(),
                    SecondaryButtonText = "MainWindow_OperationsInProgress_Exit".GetLocalized(),
                    PrimaryButtonStyle = (Style)Application.Current.Resources["AccentButtonStyle"],
                    Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"]
                };

                // Determine a valid XamlRoot
                var xr = (this.Content as FrameworkElement)?.XamlRoot ?? App.MainWindow.Content?.XamlRoot;
                if (xr != null)
                    dialog.XamlRoot = xr;

                ContentDialogResult result;
                if (dispatcherQueue.HasThreadAccess)
                {
                    result = await dialog.ShowAsync();
                }
                else
                {
                    var tcs = new TaskCompletionSource<ContentDialogResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                    if (!dispatcherQueue.TryEnqueue(async () =>
                    {
                        try
                        {
                            var r = await dialog.ShowAsync();
                            tcs.TrySetResult(r);
                        }
                        catch (Exception ex)
                        {
                            tcs.TrySetException(ex);
                        }
                    }))
                    {
                        _ = LogHelper.LogWarning("Close dialog dispatcher enqueue failed.");
                        return;
                    }

                    result = await tcs.Task.ConfigureAwait(false);
                }

                _ = LogHelper.Log($"Close dialog result: {result}");
                if (result == ContentDialogResult.Primary)
                {
                    // Run a background waiter that will close the dialog and exit when done
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            var done = await OperationCancellationManager.WaitForPendingOperationsAsync(null);
                            if (done)
                            {
                                // Mark exit requested and close on UI thread
                                Interlocked.Exchange(ref _exitRequested, 1);
                                if (!dispatcherQueue.TryEnqueue(() =>
                                {
                                    try { dialog.Hide(); } catch (Exception ex) { _ = LogHelper.LogWarning($"Error hiding dialog on exit: {ex.Message}"); }
                                    try { App.MainWindow.Close(); } catch (Exception ex) { _ = LogHelper.LogWarning($"Error closing window on exit: {ex.Message}"); }
                                }))
                                {
                                    _ = LogHelper.LogWarning("Deferred close dispatcher enqueue failed.");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            _ = LogHelper.LogException(ex, "Deferred close failed");
                        }
                    });
                }
                else if (result == ContentDialogResult.Secondary)
                {
                    // Cancel registered operations then force exit
                    OperationCancellationManager.CancelAll();
                    // Mark exit requested immediately
                    Interlocked.Exchange(ref _exitRequested, 1);
                    if (!dispatcherQueue.TryEnqueue(() =>
                    {
                        try { dialog.Hide(); } catch (Exception ex) { _ = LogHelper.LogWarning($"Error hiding dialog on force exit: {ex.Message}"); }
                        try { App.MainWindow.Close(); } catch (Exception ex) { _ = LogHelper.LogWarning($"Error closing window on force exit: {ex.Message}"); }
                    }))
                    {
                        _ = LogHelper.LogWarning("Force-close dispatcher enqueue failed.");
                    }
                }
                else
                {
                    // Do nothing and keep app open
                }
            }
            else if (Interlocked.CompareExchange(ref _exitRequested, 0, 0) == 1)
            {
                // Exit was requested programmatically, allow close to proceed
            }
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogException(ex, "MainWindow_Closing");
        }
    }

    private void SetBackdrop()
    {
        if (MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop();
        }
        else
        {
            SystemBackdrop = new DesktopAcrylicBackdrop();
        }
    }

    // this handles updating the caption button colors correctly when windows system theme is changed
    // while the app is open
    private void Settings_ColorValuesChanged(UISettings sender, object args)
    {
        // This calls comes off-thread, hence we will need to dispatch it to current app's thread
        if (!dispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                TitleBarHelper.ApplySystemThemeToCaptionButtons();
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogWarning($"Failed to apply caption button colors: {ex.Message}");
            }
        }))
        {
            _ = LogHelper.LogWarning("Caption button dispatcher enqueue failed.");
        }
    }
}
