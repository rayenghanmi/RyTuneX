using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Win32;
using RyTuneX.Helpers;
using RyTuneX.Services;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RyTuneX.Views;

public sealed partial class NetworkPage : Page
{
    private const string RegistryBaseKey = @"SOFTWARE\RyTuneX\Optimizations";

    public string[] DNSOptions { get; } =
    [
        "Automatic".GetLocalized(),
        "Cloudflare",
        "OpenDNS",
        "Quad9",
        "Google",
        "AlternateDNS",
        "Adguard",
        "CleanBrowsing",
        "CleanBrowsing " + "AdultFilter".GetLocalized(),
        "Comodo Secure DNS",
        "Verisign Public DNS"
    ];

    private string selectedInterfaceName = string.Empty;
    private string? _pendingScrollTarget;

    public NetworkPage()
    {
        InitializeComponent();
        LogHelper.Log("Initializing NetworkPage");
        this.NavigationCacheMode = NavigationCacheMode.Disabled;
        Loaded += NetworkPage_Loaded;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string optionTag && !string.IsNullOrEmpty(optionTag))
            _pendingScrollTarget = optionTag;
    }

    private async void NetworkPage_Loaded(object sender, RoutedEventArgs e)
    {
        await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        await Task.Yield();
        try
        {
            await PopulateNetworkInterfacesAsync();
            DisplayNetworkInfo();
            await InitializeToggleSwitchesAsync();
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"NetworkPage init error: {ex.Message}");
        }

        if (!string.IsNullOrEmpty(_pendingScrollTarget))
        {
            await ScrollToElementHelper.ScrollToElementAsync(this, _pendingScrollTarget);
            _pendingScrollTarget = null;
        }
    }

    private async Task PopulateNetworkInterfacesAsync()
    {
        try
        {
            _ = LogHelper.Log("Populating Network Interfaces");

            var networkInterfaces = await Task.Run(() =>
                NetworkInterface.GetAllNetworkInterfaces().Where(
                    a => a.OperationalStatus == OperationalStatus.Up &&
                    (a.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || a.NetworkInterfaceType == NetworkInterfaceType.Ethernet) &&
                    a.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                .Select(n => n.Name).ToList()
            );

            cmbNetworkInterfaces.ItemsSource = networkInterfaces;
            if (networkInterfaces.Count > 0)
            {
                cmbNetworkInterfaces.SelectedIndex = 0;
                selectedInterfaceName = networkInterfaces[0];
            }
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error populating network interfaces: {ex.Message}\nStack Trace: {ex.StackTrace}");
        }
    }

    private void DisplayNetworkInfo()
    {
        try
        {
            _ = LogHelper.Log("Displaying Network Info");

            var selectedInterface = selectedInterfaceName;
            var nic = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Name == selectedInterface);

            if (nic != null)
            {
                var dnsAddresses = nic.GetIPProperties().DnsAddresses;
                var ipv4Addresses = dnsAddresses.Where(d => d.AddressFamily == AddressFamily.InterNetwork).ToList();
                var ipv6Addresses = dnsAddresses.Where(d => d.AddressFamily == AddressFamily.InterNetworkV6).ToList();

                if (ipv4Addresses.Count > 0)
                {
                    txtIPv4DNSPrimary.Text = ipv4Addresses[0].ToString();
                    txtIPv4DNSSecondary.Text = ipv4Addresses.Count > 1 ? ipv4Addresses[1].ToString() : "NotSet".GetLocalized();
                }
                else
                {
                    txtIPv4DNSPrimary.Text = "NoIPv4".GetLocalized();
                    txtIPv4DNSSecondary.Text = "NoIPv4".GetLocalized();
                }

                if (ipv6Addresses.Count > 0)
                {
                    txtIPv6DNSPrimary.Text = ipv6Addresses[0].ToString();
                    txtIPv6DNSSecondary.Text = ipv6Addresses.Count > 1 ? ipv6Addresses[1].ToString() : "NotSet".GetLocalized();
                }
                else
                {
                    txtIPv6DNSPrimary.Text = "NoIPv6".GetLocalized();
                    txtIPv6DNSSecondary.Text = "NoIPv6".GetLocalized();
                }

                cmbDNSOptions.SelectedIndex = DetectCurrentDNSIndex(nic);
            }
            else
            {
                txtIPv4DNSPrimary.Text = "NoNic".GetLocalized();
                txtIPv4DNSSecondary.Text = "NoNic".GetLocalized();
                txtIPv6DNSPrimary.Text = "NoNic".GetLocalized();
                txtIPv6DNSSecondary.Text = "NoNic".GetLocalized();
                cmbDNSOptions.SelectedIndex = 0;
            }
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error displaying network info: {ex.Message}\nStack Trace: {ex.StackTrace}");
        }
    }

    private async void ApplyDNS_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(selectedInterfaceName))
        {
            App.ShowNotification("NoInterfaceTitle".GetLocalized(), "NoInterfaceMessage".GetLocalized(), Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning, 4000);
            return;
        }

        var applyButton = sender as Button;
        if (applyButton != null) applyButton.IsEnabled = false;

        try
        {
            var selectedIndex = cmbDNSOptions.SelectedIndex;
            _ = LogHelper.Log($"Applying DNS index {selectedIndex} on interface: {selectedInterfaceName}");
            if (selectedIndex <= 0)
            {
                await ResetDefaultDNS(selectedInterfaceName);
            }
            else
            {
                var (dnsv4, dnsv6) = GetDNSAddressesByIndex(selectedIndex);
                await SetDNS(selectedInterfaceName, dnsv4, dnsv6);
            }
            DisplayNetworkInfo();
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error applying DNS settings: {ex.Message}\nStack Trace: {ex.StackTrace}");
        }
        finally
        {
            if (applyButton != null) applyButton.IsEnabled = true;
        }
    }

    private static int DetectCurrentDNSIndex(NetworkInterface nic)
    {
        try
        {
            var configuredIps = new List<IPAddress>();
            bool registryQueried = false;
            string? ns4 = null;
            string? ns6 = null;

            var adapterId = nic.Id.StartsWith("{") ? nic.Id : $"{{{nic.Id}}}";

            try
            {
                using var k4 = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{adapterId}");
                if (k4 != null)
                {
                    registryQueried = true;
                    ns4 = k4.GetValue("NameServer") as string;
                }
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"Error reading IPv4 NameServer registry: {ex.Message}");
            }

            try
            {
                using var k6 = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\{adapterId}");
                if (k6 != null)
                {
                    registryQueried = true;
                    ns6 = k6.GetValue("NameServer") as string;
                }
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"Error reading IPv6 NameServer registry: {ex.Message}");
            }

            // If registry was successfully queried and both NameServer values are empty,
            // then the interface is explicitly set to Automatic (DHCP).
            if (registryQueried && string.IsNullOrWhiteSpace(ns4) && string.IsNullOrWhiteSpace(ns6))
            {
                return 0; // Automatic
            }

            // Extract IPs from static NameServer registry values if present
            if (!string.IsNullOrWhiteSpace(ns4))
            {
                var parts = ns4.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var part in parts)
                {
                    if (IPAddress.TryParse(part.Trim(), out var ip))
                    {
                        configuredIps.Add(ip);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(ns6))
            {
                var parts = ns6.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var part in parts)
                {
                    if (IPAddress.TryParse(part.Trim(), out var ip))
                    {
                        configuredIps.Add(ip);
                    }
                }
            }

            // If registry could not be queried or yielded no IPs, fall back to active DnsAddresses
            if (configuredIps.Count == 0)
            {
                try
                {
                    configuredIps.AddRange(nic.GetIPProperties().DnsAddresses);
                }
                catch (Exception ex)
                {
                    _ = LogHelper.LogError($"Error getting DnsAddresses from nic: {ex.Message}");
                }
            }

            if (configuredIps.Count == 0)
            {
                return 0; // Automatic
            }

            int bestIndex = 0;
            int bestScore = 0;

            for (int i = 1; i <= 10; i++)
            {
                var (dnsv4, dnsv6) = GetDNSAddressesByIndex(i);
                int score = 0;

                if (dnsv4.Length > 0 && IPAddress.TryParse(dnsv4[0], out var v4Primary) &&
                    configuredIps.Any(ip => ip.Equals(v4Primary)))
                {
                    score += 10;
                }

                if (dnsv4.Length > 1 && IPAddress.TryParse(dnsv4[1], out var v4Secondary) &&
                    configuredIps.Any(ip => ip.Equals(v4Secondary)))
                {
                    score += 5;
                }

                if (dnsv6.Length > 0 && IPAddress.TryParse(dnsv6[0], out var v6Primary) &&
                    configuredIps.Any(ip => ip.Equals(v6Primary)))
                {
                    score += 10;
                }

                if (dnsv6.Length > 1 && IPAddress.TryParse(dnsv6[1], out var v6Secondary) &&
                    configuredIps.Any(ip => ip.Equals(v6Secondary)))
                {
                    score += 5;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error detecting current DNS index: {ex.Message}");
            return 0;
        }
    }

    private static (string[] dnsv4, string[] dnsv6) GetDNSAddressesByIndex(int index)
    {
        return index switch
        {
            1 /* Cloudflare */          => (new[] { "1.1.1.1", "1.0.0.1" }, new[] { "2606:4700:4700::1111", "2606:4700:4700::1001" }),
            2 /* OpenDNS */             => (new[] { "208.67.222.222", "208.67.220.220" }, new[] { "2620:0:ccc::2", "2620:0:ccd::2" }),
            3 /* Quad9 */               => (new[] { "9.9.9.9", "149.112.112.112" }, new[] { "2620:fe::fe", "2620:fe::9" }),
            4 /* Google */              => (new[] { "8.8.8.8", "8.8.4.4" }, new[] { "2001:4860:4860::8888", "2001:4860:4860::8844" }),
            5 /* AlternateDNS */        => (new[] { "76.76.19.19", "76.223.122.150" }, new[] { "2602:fcbc::ad", "2602:fcbc:2::ad" }),
            6 /* Adguard */             => (new[] { "94.140.14.14", "94.140.15.15" }, new[] { "2a10:50c0::ad1:ff", "2a10:50c0::ad2:ff" }),
            7 /* CleanBrowsing */       => (new[] { "185.228.168.168", "185.228.168.169" }, new[] { "2a0d:2a00:1::", "2a0d:2a00:2::" }),
            8 /* CleanBrowsing adult */ => (new[] { "185.228.168.10", "185.228.168.11" }, new[] { "2a0d:2a00:1::1", "2a0d:2a00:2::1" }),
            9 /* Comodo */              => (new[] { "8.26.56.26", "8.20.247.20" }, new[] { "2a00:d8a0:1:200::c056", "2a00:d8a0:1:200::c060" }),
            10 /* Verisign */           => (new[] { "64.6.64.6", "64.6.65.6" }, new[] { "2620:113::130", "2620:113::131" }),
            _ /* 0=Automatic or unknown */ => (Array.Empty<string>(), Array.Empty<string>())
        };
    }

    private async Task SetDNS(string nic, string[] dnsv4, string[] dnsv6)
    {
        try
        {
            _ = LogHelper.Log($"Setting DNS for {nic}");
            var commands = new List<string>();

            if (dnsv4.Length > 0 && !string.IsNullOrEmpty(dnsv4[0]))
                commands.Add($"netsh interface ipv4 set dnsservers \"{nic}\" static {dnsv4[0]} primary");
            if (dnsv4.Length > 1 && !string.IsNullOrEmpty(dnsv4[1]))
                commands.Add($"netsh interface ipv4 add dnsservers \"{nic}\" {dnsv4[1]} index=2");
            if (dnsv6.Length > 0 && !string.IsNullOrEmpty(dnsv6[0]))
                commands.Add($"netsh interface ipv6 set dnsservers \"{nic}\" static {dnsv6[0]} primary");
            if (dnsv6.Length > 1 && !string.IsNullOrEmpty(dnsv6[1]))
                commands.Add($"netsh interface ipv6 add dnsservers \"{nic}\" {dnsv6[1]} index=2");

            foreach (var cmd in commands)
                await OptimizationOptions.StartInCmd(cmd);
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error setting DNS for {nic}: {ex.Message}\nStack Trace: {ex.StackTrace}");
        }
    }

    private async void ResetDefaultDNS_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(selectedInterfaceName))
        {
            App.ShowNotification("NoInterfaceTitle".GetLocalized(), "NoInterfaceMessage".GetLocalized(), Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning, 4000);
            return;
        }

        var resetButton = sender as Button;
        if (resetButton != null) resetButton.IsEnabled = false;

        try
        {
            cmbDNSOptions.SelectedIndex = 0;
            await ResetDefaultDNS(selectedInterfaceName);
            DisplayNetworkInfo();
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error resetting DNS to default: {ex.Message}\nStack Trace: {ex.StackTrace}");
        }
        finally
        {
            if (resetButton != null) resetButton.IsEnabled = true;
        }
    }

    private async Task ResetDefaultDNS(string nic)
    {
        try
        {
            _ = LogHelper.Log($"Resetting DNS to default for {nic}");
            await OptimizationOptions.StartInCmd($"netsh interface ipv4 set dnsservers \"{nic}\" dhcp");
            await OptimizationOptions.StartInCmd($"netsh interface ipv6 set dnsservers \"{nic}\" dhcp");
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error resetting DNS to default for {nic}: {ex.Message}\nStack Trace: {ex.StackTrace}");
        }
    }

    private async void cmbNetworkInterfaces_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        try
        {
            selectedInterfaceName = cmbNetworkInterfaces.SelectedItem?.ToString() ?? "";
            _ = LogHelper.Log($"Network interface changed to: {selectedInterfaceName}");
            DisplayNetworkInfo();
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error changing network interface selection: {ex.Message}\nStack Trace: {ex.StackTrace}");
        }
    }

    private async void FlushDNS_Click(object sender, RoutedEventArgs e)
    {
        FlushDNSButton.IsEnabled = false;
        FlushDNSProgressRing.Visibility = Visibility.Visible;
        try
        {
            _ = LogHelper.Log("Flushing DNS cache");
            await Task.Run(async () => await OptimizationOptions.StartInCmd("ipconfig /flushdns"));
            _ = LogHelper.Log("DNS cache flushed successfully");
            App.ShowNotification("Network_SuccessTitle".GetLocalized(), "Network_FlushDNSSuccess".GetLocalized(), Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success, 4000);
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error flushing DNS: {ex.Message}");
            App.ShowNotification("Network_SuccessTitle".GetLocalized(), ex.Message, Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error, 5000);
        }
        finally
        {
            FlushDNSProgressRing.Visibility = Visibility.Collapsed;
            FlushDNSButton.IsEnabled = true;
        }
    }

    private async void ReleaseRenewIP_Click(object sender, RoutedEventArgs e)
    {
        ReleaseRenewButton.IsEnabled = false;
        ReleaseRenewProgressRing.Visibility = Visibility.Visible;
        try
        {
            _ = LogHelper.Log("Releasing and renewing IP address");
            await Task.Run(async () =>
            {
                await OptimizationOptions.StartInCmd("ipconfig /release");
                await OptimizationOptions.StartInCmd("ipconfig /renew");
            });
            _ = LogHelper.Log("IP released and renewed successfully");
            App.ShowNotification("Network_SuccessTitle".GetLocalized(), "Network_ReleaseRenewSuccess".GetLocalized(), Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success, 4000);
            DisplayNetworkInfo();
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error releasing/renewing IP: {ex.Message}");
            App.ShowNotification("Network_SuccessTitle".GetLocalized(), ex.Message, Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error, 5000);
        }
        finally
        {
            ReleaseRenewProgressRing.Visibility = Visibility.Collapsed;
            ReleaseRenewButton.IsEnabled = true;
        }
    }

    private async void ResetTCPIP_Click(object sender, RoutedEventArgs e)
    {
        ResetTCPIPButton.IsEnabled = false;
        ResetTCPIPProgressRing.Visibility = Visibility.Visible;
        try
        {
            _ = LogHelper.Log("Resetting TCP/IP stack and Winsock");
            await Task.Run(async () =>
            {
                await OptimizationOptions.StartInCmd("netsh int ip reset");
                await OptimizationOptions.StartInCmd("netsh winsock reset");
            });
            _ = LogHelper.Log("TCP/IP and Winsock reset completed");
            App.ShowNotification("Network_ResetTCPIPWarningTitle".GetLocalized(), "Network_ResetTCPIPWarningMessage".GetLocalized(), Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning, 6000);
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error resetting TCP/IP: {ex.Message}");
            App.ShowNotification("Network_ResetTCPIPWarningTitle".GetLocalized(), ex.Message, Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error, 5000);
        }
        finally
        {
            ResetTCPIPProgressRing.Visibility = Visibility.Collapsed;
            ResetTCPIPButton.IsEnabled = true;
        }
    }

    private async void OpenNetworkSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:network"));
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error opening network settings: {ex.Message}");
        }
    }

    private void OpenAdapterSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ncpa.cpl") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error opening adapter settings: {ex.Message}");
        }
    }

    private async Task InitializeToggleSwitchesAsync()
    {
        _ = LogHelper.Log("Initializing Network toggle switches");
        try
        {
            var toggleSwitches = IntelligentCardEnhancer.GetAllToggleSwitches(this);
            var tags = toggleSwitches
                .Select(t => (t.Tag as string) ?? t.Name)
                .Where(t => !string.IsNullOrEmpty(t))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var states = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var missingTags = new List<string>();

            foreach (var tagName in tags)
            {
                if (IntelligentOptimizationEngine.TryGetCachedState(tagName, out bool cached))
                {
                    states[tagName] = cached;
                }
                else
                {
                    missingTags.Add(tagName);
                }
            }

            if (missingTags.Count > 0)
            {
                var detected = await Task.Run(() =>
                {
                    var dict = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                    var regView = Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess
                        ? RegistryView.Registry64
                        : RegistryView.Default;
                    using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, regView);
                    using var key = baseKey.CreateSubKey(RegistryBaseKey);

                    foreach (var tagName in missingTags)
                    {
                        var liveState = SystemStateDetector.DetectState(tagName);
                        bool targetState;
                        if (liveState.HasValue)
                        {
                            targetState = liveState.Value;
                            try { key?.SetValue(tagName, targetState ? 1 : 0, RegistryValueKind.DWord); } catch { }
                        }
                        else
                        {
                            targetState = key != null && key.GetValue(tagName) is int state && state == 1;
                        }

                        IntelligentOptimizationEngine.SetCachedState(tagName, targetState);
                        dict[tagName] = targetState;
                    }

                    return dict;
                });

                foreach (var kvp in detected)
                {
                    states[kvp.Key] = kvp.Value;
                }
            }

            foreach (var toggleSwitch in toggleSwitches)
            {
                var tagName = (toggleSwitch.Tag as string) ?? toggleSwitch.Name;
                if (states.TryGetValue(tagName, out bool targetState))
                {
                    IntelligentCardEnhancer.SetToggleIsOnSilently(toggleSwitch, targetState);
                }

                toggleSwitch.Toggled -= ToggleSwitch_Toggled;
                toggleSwitch.Toggled += ToggleSwitch_Toggled;
            }
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error initializing toggle switches: {ex.Message}\nStack Trace: {ex.StackTrace}");
        }
    }

    private async void ToggleSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        try
        {
            var toggleSwitch = (ToggleSwitch)sender;
            if (IntelligentCardEnhancer.IsSuppressed(toggleSwitch))
            {
                return;
            }

            var tagName = (toggleSwitch.Tag as string) ?? toggleSwitch.Name;
            _ = LogHelper.Log($"ToggleSwitch Tag: {tagName}, IsOn: {toggleSwitch.IsOn}");
            IntelligentOptimizationEngine.SetCachedState(tagName, toggleSwitch.IsOn);
            await OptimizationOptions.XamlSwitchesAsync(toggleSwitch);
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError(ex.Message);
        }
    }
}
