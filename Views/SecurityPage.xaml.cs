using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Win32;
using RyTuneX.Helpers;
using System.Diagnostics;

namespace RyTuneX.Views;

public sealed partial class SecurityPage : Page
{
    private DispatcherTimer? _refreshTimer;
    private CancellationTokenSource? _cancellationTokenSource;
    private bool _isCheckInProgress;
    private string? _pendingScrollTarget;

    public SecurityPage()
    {
        InitializeComponent();
        LogHelper.Log("Initializing SecurityPage");
        NavigationCacheMode = NavigationCacheMode.Disabled;

        // Clean up on unload
        Unloaded += (s, e) =>
        {
            _refreshTimer?.Stop();
            _cancellationTokenSource?.Cancel();
            _cancellationTokenSource?.Dispose();
            _cancellationTokenSource = null;
        };

        Loaded += SecurityPage_Loaded;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (e.Parameter is string optionTag && !string.IsNullOrEmpty(optionTag))
        {
            _pendingScrollTarget = optionTag;
        }
    }

    private async void SecurityPage_Loaded(object sender, RoutedEventArgs e)
    {
        _cancellationTokenSource ??= new CancellationTokenSource();
        _ = CheckSecurityStatusAsync(_cancellationTokenSource.Token);

        _refreshTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _refreshTimer.Tick -= RefreshTimer_Tick;
        _refreshTimer.Tick += RefreshTimer_Tick;
        _refreshTimer.Start();

        if (!string.IsNullOrEmpty(_pendingScrollTarget))
        {
            await ScrollToElementHelper.ScrollToElementAsync(this, _pendingScrollTarget);
            _pendingScrollTarget = null;
        }
    }

    private async void RefreshTimer_Tick(object? sender, object e)
    {
        if (_cancellationTokenSource != null && !_cancellationTokenSource.IsCancellationRequested)
        {
            await CheckSecurityStatusAsync(_cancellationTokenSource.Token);
        }
    }

    private async Task CheckSecurityStatusAsync(CancellationToken cancellationToken = default)
    {
        // Prevent multiple simultaneous checks
        if (_isCheckInProgress)
            return;

        using var operation = OperationCancellationManager.BeginOperation(cancellationToken);
        cancellationToken = operation.Token;
        _isCheckInProgress = true;
        SetRefreshButtonLoading(true);
        _ = LogHelper.Log("Starting security status check");

        try
        {
            // Run all checks in parallel on background thread
            var checksTask = Task.Run(async () =>
            {
                var antivirusTask = GetAntivirusInfoAsync(cancellationToken);
                var firewallTask = IsFirewallEnabledAsync(cancellationToken);
                var windowsUpdateTask = IsWindowsUpdateEnabledAsync(cancellationToken);
                var smartScreenTask = IsSmartScreenEnabledAsync(cancellationToken);
                var realTimeTask = IsRealTimeProtectionEnabledAsync(cancellationToken);
                var uacTask = IsUACEnabledAsync(cancellationToken);
                var tamperTask = IsTamperProtectionEnabledAsync(cancellationToken);
                var controlledFolderTask = IsControlledFolderAccessEnabledAsync(cancellationToken);
                var bitLockerTask = IsBitLockerEnabledAsync(cancellationToken);
                var defenderServiceTask = IsDefenderServiceEnabledAsync(cancellationToken);

                await Task.WhenAll(antivirusTask, firewallTask, windowsUpdateTask, smartScreenTask,
                    realTimeTask, uacTask, tamperTask, controlledFolderTask, bitLockerTask,
                    defenderServiceTask).ConfigureAwait(false);

                return (antivirusInfo: await antivirusTask.ConfigureAwait(false),
                    firewallProtection: await firewallTask.ConfigureAwait(false),
                    windowsUpdate: await windowsUpdateTask.ConfigureAwait(false),
                    smartscreen: await smartScreenTask.ConfigureAwait(false),
                    realTimeProtection: await realTimeTask.ConfigureAwait(false),
                    uac: await uacTask.ConfigureAwait(false),
                    tamperProtection: await tamperTask.ConfigureAwait(false),
                    controlledFolderAccess: await controlledFolderTask.ConfigureAwait(false),
                    bitLockerEnabled: await bitLockerTask.ConfigureAwait(false),
                    defenderServiceEnabled: await defenderServiceTask.ConfigureAwait(false));
            }, cancellationToken);

            var results = await checksTask.ConfigureAwait(true);

            // Update UI on UI thread
            DispatcherQueue.TryEnqueue(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                UpdateStatusCard(VirusThreatProtectionStatus, VirusThreatProtectionLink, results.antivirusInfo.IsEnabled);
                UpdateStatusCard(FirewallStatus, FirewallLink, results.firewallProtection);
                UpdateStatusCard(WindowsUpdateStatus, WindowsUpdateLink, results.windowsUpdate);
                UpdateStatusCard(SmartScreenStatus, SmartScreenLink, results.smartscreen);
                UpdateStatusCard(RealTimeProtectionStatus, RealTimeProtectionLink, results.realTimeProtection);
                UpdateStatusCard(UACStatus, UACLink, results.uac);
                UpdateStatusCard(TamperProtectionStatus, TamperProtectionLink, results.tamperProtection);
                UpdateStatusCard(ControlledFolderAccessStatus, ControlledFolderAccessLink, results.controlledFolderAccess);
                UpdateStatusCard(BitLockerStatus, BitLockerLink, results.bitLockerEnabled);
                UpdateStatusCard(DefenderServiceStatus, DefenderServiceLink, results.defenderServiceEnabled);

                AntivirusProductName.Text = results.antivirusInfo.ProductName ?? "None".GetLocalized();

                // Show signature update date if available
                if (results.antivirusInfo.SignatureUpdated.HasValue)
                {
                    SignatureUpdateText.Text = $"{"SecurityPage_LastUpdated".GetLocalized()}: {results.antivirusInfo.SignatureUpdated.Value:g}";
                    SignatureUpdateText.Visibility = Visibility.Visible;
                }
                else
                {
                    SignatureUpdateText.Visibility = Visibility.Collapsed;
                }

                UpdateSecurityImage(results.antivirusInfo.IsEnabled, results.firewallProtection, results.windowsUpdate,
                    results.smartscreen, results.uac, results.realTimeProtection, results.tamperProtection, results.defenderServiceEnabled);

                LastRefreshedText.Text = $"{"SecurityPage_LastRefreshed".GetLocalized()}: {DateTime.Now:T}";
            });
        }
        catch (OperationCanceledException)
        {
            // Expected when cancellation is requested
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error checking security status: {ex.Message}");
        }
        finally
        {
            _isCheckInProgress = false;
            SetRefreshButtonLoading(false);
        }
    }

    private void SetRefreshButtonLoading(bool isLoading)
    {
        RefreshButton.IsEnabled = !isLoading;
        RefreshProgressRing.IsActive = isLoading;
        RefreshProgressRing.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
        RefreshIcon.Visibility = isLoading ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateStatusCard(TextBlock statusText, HyperlinkButton link, bool? isEnabled)
    {
        statusText.Text = isEnabled.HasValue
            ? (isEnabled.Value ? "Enabled".GetLocalized() : "Disabled".GetLocalized())
            : "RepairPage_RowStatus_Unknown".GetLocalized();
        link.Visibility = isEnabled == false ? Visibility.Visible : Visibility.Collapsed;
    }

    [Flags]
    enum ProductState
    {
        Off = 0x0000,
        On = 0x1000,
        Snoozed = 0x2000,
        Expired = 0x3000
    }

    private class AntivirusInfo
    {
        public string? ProductName
        {
            get; set;
        }
        public bool? IsEnabled
        {
            get; set;
        }
        public DateTime? SignatureUpdated
        {
            get; set;
        }
    }

    private async Task<AntivirusInfo> GetAntivirusInfoAsync(CancellationToken cancellationToken = default)
    {
        var result = new AntivirusInfo { ProductName = "Windows Defender", IsEnabled = null };

        try
        {
            // Get antivirus info using PowerShell
            var command = @"
                $av = Get-CimInstance -Namespace 'root\SecurityCenter2' -ClassName 'AntiVirusProduct' -ErrorAction SilentlyContinue | Select-Object -First 1
                if ($av) {
                    $name = $av.displayName
                    $state = $av.productState
                } else {
                    $name = 'Windows Defender'
                    $state = '0'
                }
                $signatureDate = try { (Get-MpComputerStatus -ErrorAction Stop).AntivirusSignatureLastUpdated } catch { $null }
                Write-Output $name
                Write-Output $state
                if ($signatureDate) { Write-Output $signatureDate.ToString('o') }
            ";

            var output = await OptimizationOptions.RunPowerShell(command, cancellationToken).ConfigureAwait(false);
            var lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

            if (lines.Length >= 2)
            {
                result.ProductName = lines[0];
                if (int.TryParse(lines[1], out var state))
                {
                    var productState = (ProductState)(state & 0xF000);
                    result.IsEnabled = productState == ProductState.On;
                }
            }

            if (lines.Length >= 3 && DateTime.TryParse(lines[2], out var sigDate))
            {
                result.SignatureUpdated = sigDate;
            }
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error getting antivirus info: {ex.Message}");
        }

        return result;
    }

    private async Task<bool?> IsFirewallEnabledAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var command = @"(Get-NetFirewallProfile -ErrorAction SilentlyContinue | Where-Object { $_.Enabled -eq 'True' }).Count -gt 0";
            var output = await OptimizationOptions.RunPowerShell(command, cancellationToken).ConfigureAwait(false);
            return output.Equals("True", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error checking firewall: {ex.Message}");
        }
        return null;
    }

    private async Task<bool?> IsWindowsUpdateEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run<bool?>(() =>
        {
            try
            {
                // Check multiple registry keys for Windows Update status
                using var key1 = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU");
                if (key1?.GetValue("NoAutoUpdate") is int noAutoUpdate && noAutoUpdate == 1)
                    return false;

                using var key2 = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate");
                if (key2?.GetValue("DisableWindowsUpdateAccess") is int disabled && disabled == 1)
                    return false;

                // Check service status
                using var key3 = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\wuauserv");
                if (key3?.GetValue("Start") is int start && start == 4)
                    return false;

                return true;
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"Error checking Windows Update: {ex.Message}");
            }
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool?> IsSmartScreenEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run<bool?>(() =>
        {
            try
            {
                // Check if SmartScreen is explicitly disabled in policies
                using var policyKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\System");
                if (policyKey?.GetValue("EnableSmartScreen") is int policyValue && policyValue == 0)
                {
                    return false;
                }

                // Check the main SmartScreen setting
                using var explorerKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer");
                var smartScreenValue = explorerKey?.GetValue("SmartScreenEnabled") as string;

                // If explicitly set to "Off", it's disabled
                if (smartScreenValue == "Off")
                    return false;

                // Check user-level setting
                using var userExplorerKey = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer");
                var userSmartScreenValue = userExplorerKey?.GetValue("SmartScreenEnabled") as string;

                if (userSmartScreenValue == "Off")
                    return false;

                // If not explicitly disabled, consider it enabled
                return true;
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"Error checking SmartScreen: {ex.Message}");
            }
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool?> IsRealTimeProtectionEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run<bool?>(() =>
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows Defender\Real-Time Protection");
                var value = key?.GetValue("DisableRealtimeMonitoring");

                // If the value doesn't exist or is 0, real-time protection is enabled
                if (value == null)
                    return true;

                return (int)value == 0;
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"Error checking Real-Time Protection: {ex.Message}");
            }
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool?> IsUACEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run<bool?>(() =>
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
                var value = key?.GetValue("EnableLUA");
                return value is int enabled && enabled == 1;
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"Error checking UAC: {ex.Message}");
            }
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool?> IsTamperProtectionEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run<bool?>(() =>
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows Defender\Features");
                var value = key?.GetValue("TamperProtection");

                if (value == null)
                {
                    return true; // Default to enabled if not found
                }

                return (int)value == 5; // 5 means enabled
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"Error checking Tamper Protection: {ex.Message}");
            }
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool?> IsControlledFolderAccessEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run<bool?>(async () =>
        {
            try
            {
                try
                {
                    var output = await OptimizationOptions.RunPowerShell("(Get-MpPreference).EnableControlledFolderAccess", cancellationToken).ConfigureAwait(false);
                    _ = LogHelper.Log($"Controlled Folder Access PowerShell output: '{output}'");
                    if (int.TryParse(output.Trim(), out var status))
                        return status != 0;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception psEx)
                {
                    _ = LogHelper.LogError($"PowerShell check for Controlled Folder Access failed: {psEx.Message}");
                }

                // Fallback to registry check
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access");
                if (key != null)
                {
                    var value = key.GetValue("EnableControlledFolderAccess");

                    if (value != null)
                    {
                        var status = (int)value;
                        _ = LogHelper.Log($"Controlled Folder Access Registry status: {status}");
                        // 0 = Disabled, 1 = Enabled, 2 = Audit mode (consider as enabled)
                        return status != 0;
                    }
                }

                _ = LogHelper.Log("Controlled Folder Access: No value found, assuming disabled");
                return false;
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"Error checking Controlled Folder Access: {ex.Message}");
            }
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool?> IsBitLockerEnabledAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            // Use PowerShell to check BitLocker status
            var command = @"(Get-BitLockerVolume -ErrorAction SilentlyContinue | Where-Object { $_.ProtectionStatus -eq 'On' }).Count -gt 0";
            var output = await OptimizationOptions.RunPowerShell(command, cancellationToken).ConfigureAwait(false);
            return output.Equals("True", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error checking BitLocker: {ex.Message}");
        }
        return null;
    }

    private async Task<bool?> IsDefenderServiceEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run<bool?>(() =>
        {
            try
            {
                // Check service startup type (not just running state)
                using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\WinDefend");
                if (key?.GetValue("Start") is int startType)
                {
                    // 2 = Automatic, 3 = Manual, 4 = Disabled
                    return startType != 4;
                }
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"Error checking Defender Service: {ex.Message}");
            }
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    private void UpdateSecurityImage(params bool?[] featureStates)
    {
        var hasUnknownState = featureStates.Any(status => status is null);
        var disabledCount = featureStates.Count(status => status == false);

        var imageUri = hasUnknownState || disabledCount is > 0 and <= 2
            ? "ms-appx:///Assets/warning.png"
            : disabledCount == 0
                ? "ms-appx:///Assets/secure.png"
                : "ms-appx:///Assets/unsecure.png";

        SecurityStatusImage.Source = new BitmapImage(new Uri(imageUri));

        // Hide loading ring and show the image
        SecurityStatusLoadingRing.IsActive = false;
        SecurityStatusLoadingRing.Visibility = Visibility.Collapsed;
        SecurityStatusImage.Visibility = Visibility.Visible;
        LastRefreshedText.Visibility = Visibility.Visible;
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        _ = LogHelper.Log("Manually refreshing security status");
        await CheckSecurityStatusAsync(_cancellationTokenSource?.Token ?? default);
    }

    private void OpenWindowsSecurity_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "windowsdefender://",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error opening Windows Security: {ex.Message}");
        }
    }

    private static async Task RunDefenderCommandAsync(string arguments, CancellationToken cancellationToken)
    {
        using var operation = OperationCancellationManager.BeginOperation(cancellationToken);
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            }
        };

        if (!process.Start())
        {
            throw new InvalidOperationException("Failed to start PowerShell.");
        }

        try
        {
            await process.WaitForExitAsync(operation.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (Exception ex) { _ = LogHelper.LogWarning($"Could not terminate Defender command: {ex.Message}"); }
            }
            throw;
        }
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"PowerShell exited with code {process.ExitCode}.");
        }
    }

    private async void RunQuickScan_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _ = LogHelper.Log("Starting Windows Defender quick scan");
            QuickScanButton.IsEnabled = false;
            QuickScanProgressRing.Visibility = Visibility.Visible;
            QuickScanIcon.Visibility = Visibility.Collapsed;

            await RunDefenderCommandAsync("-NoProfile -ExecutionPolicy Bypass -Command \"Start-MpScan -ScanType QuickScan\"", _cancellationTokenSource?.Token ?? default);

            App.ShowNotification("SecurityPage_QuickScanTitle".GetLocalized(), "SecurityPage_QuickScanCompleted".GetLocalized(), Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success, 5000);

            await Task.Delay(1000);
            await CheckSecurityStatusAsync(_cancellationTokenSource?.Token ?? default);
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error running quick scan: {ex.Message}");
            App.ShowNotification("SecurityPage_QuickScanTitle".GetLocalized(), "SecurityPage_QuickScanFailed".GetLocalized(), Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error, 5000);
        }
        finally
        {
            QuickScanButton.IsEnabled = true;
            QuickScanProgressRing.Visibility = Visibility.Collapsed;
            QuickScanIcon.Visibility = Visibility.Visible;
        }
    }

    private async void UpdateDefenderSignatures_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _ = LogHelper.Log("Updating Windows Defender signatures");
            UpdateDefinitionsButton.IsEnabled = false;
            UpdateDefinitionsProgressRing.Visibility = Visibility.Visible;
            UpdateDefinitionsIcon.Visibility = Visibility.Collapsed;

            await RunDefenderCommandAsync("-NoProfile -ExecutionPolicy Bypass -Command \"Update-MpSignature\"", _cancellationTokenSource?.Token ?? default);

            App.ShowNotification("SecurityPage_UpdateDefinitionsTitle".GetLocalized(), "SecurityPage_DefinitionsUpdated".GetLocalized(), Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success, 5000);

            await Task.Delay(2000);
            await CheckSecurityStatusAsync(_cancellationTokenSource?.Token ?? default);
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error updating signatures: {ex.Message}");
            App.ShowNotification("SecurityPage_UpdateDefinitionsTitle".GetLocalized(), "SecurityPage_DefinitionsUpdateFailed".GetLocalized(), Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error, 5000);
        }
        finally
        {
            UpdateDefinitionsButton.IsEnabled = true;
            UpdateDefinitionsProgressRing.Visibility = Visibility.Collapsed;
            UpdateDefinitionsIcon.Visibility = Visibility.Visible;
        }
    }

    // Hyperlink click handlers for each security feature
    private void VirusThreatProtectionLink_Click(object sender, RoutedEventArgs e)
    {
        OpenWindowsSecurityPage("windowsdefender://threatsettings/");
    }

    private void FirewallLink_Click(object sender, RoutedEventArgs e)
    {
        OpenWindowsSecurityPage("windowsdefender://network/");
    }

    private void WindowsUpdateLink_Click(object sender, RoutedEventArgs e)
    {
        OpenWindowsSecurityPage("ms-settings:windowsupdate");
    }

    private void SmartScreenLink_Click(object sender, RoutedEventArgs e)
    {
        // Open Reputation-based protection settings where SmartScreen toggles are
        OpenWindowsSecurityPage("windowsdefender://smartscreenpua/");
    }

    private void RealTimeProtectionLink_Click(object sender, RoutedEventArgs e)
    {
        OpenWindowsSecurityPage("windowsdefender://threatsettings/");
    }

    private void UACLink_Click(object sender, RoutedEventArgs e)
    {
        OpenWindowsSecurityPage("ms-settings:useraccounts");
    }

    private void TamperProtectionLink_Click(object sender, RoutedEventArgs e)
    {
        OpenWindowsSecurityPage("windowsdefender://threatsettings/");
    }

    private void ControlledFolderAccessLink_Click(object sender, RoutedEventArgs e)
    {
        OpenWindowsSecurityPage("windowsdefender://ransomwareprotection/");
    }

    private void BitLockerLink_Click(object sender, RoutedEventArgs e)
    {
        // Try device encryption settings first, then fall back to control panel
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "ms-settings:deviceencryption",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogWarning($"Failed to open device encryption settings, trying control panel: {ex.Message}");
            // Fallback to control panel BitLocker
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "control.exe",
                    Arguments = "/name Microsoft.BitLockerDriveEncryption",
                    UseShellExecute = true
                });
            }
            catch (Exception fallbackEx)
            {
                _ = LogHelper.LogError($"Error opening BitLocker settings: {fallbackEx.Message}");
            }
        }
    }

    private void DefenderServiceLink_Click(object sender, RoutedEventArgs e)
    {
        OpenWindowsSecurityPage("windowsdefender://threatsettings/");
    }

    private void OpenWindowsSecurityPage(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = uri,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error opening Windows Security page '{uri}': {ex.Message}");
            // Fallback to main Windows Security
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "windowsdefender://",
                    UseShellExecute = true
                });
            }
            catch (Exception fallbackEx)
            {
                _ = LogHelper.LogError($"Error opening fallback Windows Security: {fallbackEx.Message}");
            }
        }
    }
}
