using Microsoft.Win32;

namespace RyTuneX.Helpers;

// Detects the actual system state for each toggle switch
internal static class SystemStateDetector
{
    private static readonly RegistryView RegView =
        Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess
            ? RegistryView.Registry64
            : RegistryView.Default;

    // Returns true if the optimization is active, false if not, null if unknown.
    public static bool? DetectState(string tag)
    {
        return tag switch
        {
            // Optimize System Page

            "RecommendedSectionStartMenu" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "HideRecommendedSection", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\PolicyManager\current\device\Start", "HideRecommendedSection", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\PolicyManager\current\device\Education", "IsEducationEnvironment", 1)),

            "LegacyBootMenu" => null, // fall back to stored state

            "OptimizeNTFS" => DwordEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsMftZoneReservation", 2),

            "PrioritizeForegroundApplications" => DwordEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 42),

            "WPBT" => DwordEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\Session Manager", "DisableWpbtExecution", 1),

            "ServiceHostSplitting" => DwordEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control",
                "SvcHostSplitThresholdInKB",
                (int)Math.Min(
                    (ulong)Math.Ceiling(
                        MemoryHelper.GetTotalPhysicalMemory() / (1024d * 1024d * 1024d)
                    ) * 1024UL * 1024UL,
                    int.MaxValue)),

            "MenuShowDelay" => StringEquals(RegistryHive.CurrentUser,
                @"Control Panel\Desktop", "MenuShowDelay", "0"),

            "MouseHoverTime" => StringEquals(RegistryHive.CurrentUser,
                @"Control Panel\Mouse", "MouseHoverTime", "0"),

            "KeyboardLatency" => All(
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Keyboard", "KeyboardDelay", "0"),
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Keyboard", "KeyboardSpeed", "31")),

            "MouseAcceleration" => All(
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Mouse", "MouseSpeed", "0"),
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Mouse", "MouseThreshold1", "0"),
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Mouse", "MouseThreshold2", "0")),

            "BackgroundApps" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0)),

            "AutoComplete" => Not(StringEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoComplete", "AutoSuggest", "yes")),

            "CrashDump" => DwordEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\CrashControl", "CrashDumpEnabled", 3),

            "RemoteAssistance" => DwordEquals(RegistryHive.LocalMachine,
                @"System\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", 0),

            "WindowShake" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "DisallowShaking", 1),

            "CopyMoveContextMenu" => All(
                ValueExists(RegistryHive.LocalMachine,
                    @"SOFTWARE\Classes\AllFilesystemObjects\shellex\ContextMenuHandlers\Copy To"),
                ValueExists(RegistryHive.LocalMachine,
                    @"SOFTWARE\Classes\AllFilesystemObjects\shellex\ContextMenuHandlers\Move To")),

            "TaskTimeouts" => All(
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Desktop", "AutoEndTasks", "1"),
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Desktop", "HungAppTimeout", "1000"),
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Desktop", "WaitToKillAppTimeout", "2000"),
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Desktop", "LowLevelHooksTimeout", "1000")),

            "LowDiskSpaceChecks" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoLowDiskSpaceChecks", 1),

            "LinkResolve" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "LinkResolveIgnoreLinkInfo", 1),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoResolveSearch", 1),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoResolveTrack", 1),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoInternetOpenWith", 1)),

            "ServiceTimeouts" => StringEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control", "WaitToKillServiceTimeout", "2000"),

            "RemoteRegistry" => ServiceDisabled("RemoteRegistry"),

            "FileExtensionsAndHiddenFiles" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 1)),

            "SystemProfile" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness", 10),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NoLazyMode", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "AlwaysOn", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority", 8)),

            "TelemetryServices" => All(
                ServiceDisabled("DiagTrack"),
                ServiceDisabled("dmwappushservice"),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", 0)),

            "HomeGroup" => All(
                ServiceDisabled("HomeGroupListener"),
                ServiceDisabled("HomeGroupProvider")),

            "PrintService" => ServiceDisabled("Spooler"),

            "SysMain" => All(
                ServiceDisabled("SysMain"),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "EnableSuperfetch", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "EnablePrefetcher", 0)),

            "CompatibilityAssistant" => All(
                ServiceDisabled("PcaSvc"),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableUAR", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable", 0)),

            "SystemRestore" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore", "DisableSR", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore", "DisableConfig", 1)),

            "WindowsTransparency" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0),

            "WindowsDarkMode" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0)),

            "VerboseLogon" => DwordEquals(RegistryHive.LocalMachine,
                @"Software\Microsoft\Windows\CurrentVersion\Policies\System", "VerboseStatus", 1),

            "ClassicContextMenu" => KeyExists(RegistryHive.CurrentUser,
                @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"),

            "Search" => ServiceDisabled("WSearch"),

            "Biometrics" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Biometrics", "Enabled", 0),

            "SMBv1" => DwordEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "SMB1", 0),

            "SMBv2" => DwordEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "SMB2", 0),

            "ErrorReporting" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "AutoApproveOSDumps", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "DontShowUI", 1),
                ServiceDisabled("WerSvc")),

            "Cortana" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0)),

            "GamingMode" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2)),

            "FullscreenOptimizations" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"System\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"System\GameConfigStore", "GameDVR_FSEBehavior", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"System\GameConfigStore", "GameDVR_HonorUserFSEBehaviorMode", 0)),

            "UsbPowerSaving" => null,

            "PowerThrottling" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\USB\AutomaticSurpriseRemoval", "AttemptRecoveryFromUsbPowerDrain", 0)),

            "GpuDriverTweaks" => AnyDisplayAdapterTweaksApplied(),

            "StoreUpdates" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "PreInstalledAppsEnabled", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "OemPreInstalledAppsEnabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1)),

            "OneDrive" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 1),

            "NewsAndInterests" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", 0)),

            "Hibernation" => DwordEquals(RegistryHive.LocalMachine,
                @"System\CurrentControlSet\Control\Power", "PlatformAoAcOverride", 0),

            "EndTask" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings", "TaskbarEndTask", 1),

            "MediaPlayerSharing" => ServiceDisabled("WMPNetworkSvc"),

            // Privacy Page

            "SpotlightFeatures" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "DisableWindowsSpotlightFeatures", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "ConfigureWindowsSpotlight", 2),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableThirdPartySuggestions", 1)),

            "TailoredExperiences" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData", 1)),

            "CloudOptimizedContent" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableCloudOptimizedContent", 1),

            "FeedbackNotifications" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications", 1),

            "AdvertisingID" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", 1)),

            "BluetoothAdvertising" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\PolicyManager\current\device\Bluetooth", "AllowAdvertising", 0),

            "AutomaticRestartSignOn" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "DisableAutomaticRestartSignOn", 1),

            "HandwritingDataSharing" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\TabletPc", "PreventHandwritingDataSharing", 1),

            "TextInputDataCollection" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\TextInput", "AllowLinguisticDataCollection", 0),

            "InputPersonalization" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\InputPersonalization", "AllowInputPersonalization", 0),

            "SafeSearchMode" => DwordEquals(RegistryHive.CurrentUser,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\SearchSettings", "SafeSearchMode", 0),

            "ActivityUploads" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0),

            "ClipboardSync" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\System", "AllowCrossDeviceClipboard", 0),

            "MessageSync" => DwordEquals(RegistryHive.LocalMachine,
                @"Software\Policies\Microsoft\Windows\Messaging", "AllowMessageSync", 0),

            "SettingSync" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"Software\Policies\Microsoft\Windows\SettingSync", "DisableCredentialsSettingSync", 2),
                DwordEquals(RegistryHive.LocalMachine,
                    @"Software\Policies\Microsoft\Windows\SettingSync", "DisableCredentialsSettingSyncUserOverride", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"Software\Policies\Microsoft\Windows\SettingSync", "DisableApplicationSettingSync", 2)),

            "VoiceActivation" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsActivateWithVoice", 2),

            "FindMyDevice" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\FindMyDevice", "AllowFindMyDevice", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\FindMyDevice", "LocationSyncEnabled", 0)),

            "ActivityFeed" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", 0),

            "Cdp" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableCdp", 0),

            "DiagnosticsToast" => DwordEquals(RegistryHive.CurrentUser,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Diagnostics\DiagTrack", "ShowedToastAtLevel", 1),

            "OnlineSpeechPrivacy" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", 0),

            "LocationAccess" or "LocationFeatures" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableLocation", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableWindowsLocationProvider", 1)),

            // Features Page

            "GameBar" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"System\GameConfigStore", "GameDVR_Enabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0)),

            "QuickAccessHistory" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowFrequent", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo", 1)),

            "StartMenuAds" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "ContentDeliveryAllowed", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0)),

            "MyPeople" => DwordEquals(RegistryHive.CurrentUser,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced\People", "PeopleBand", 0),

            "Drivers" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\Device Metadata", "PreventDeviceMetadataFromNetwork", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig", 0)),

            "WindowsInk" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\WindowsInkWorkspace", "AllowWindowsInkWorkspace", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\WindowsInkWorkspace", "AllowSuggestedAppsInWindowsInkWorkspace", 0)),

            "SpellingAndTypingFeatures" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"SOFTWARE\Microsoft\TabletTip\1.7", "EnableAutocorrection", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"SOFTWARE\Microsoft\TabletTip\1.7", "EnableSpellchecking", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"SOFTWARE\Microsoft\TabletTip\1.7", "EnableTextPrediction", 0)),

            "FaxService" => ServiceDisabled("Fax"),

            "InsiderService" => All(
                ServiceDisabled("wisvc"),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\PreviewBuilds", "AllowBuildPreview", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\PreviewBuilds", "EnableConfigFlighting", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\PreviewBuilds", "EnableExperimentation", 0)),

            "SmartScreen" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Edge", "SmartScreenEnabled", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Policies\Attachments", "SaveZoneInformation", 1)),

            "CloudClipboard" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\System", "AllowClipboardHistory", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\System", "AllowCrossDeviceClipboard", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Clipboard", "EnableClipboardHistory", 0)),

            "StickyKeys" => All(
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Accessibility\StickyKeys", "Flags", "506"),
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Accessibility\Keyboard Response", "Flags", "122"),
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Accessibility\ToggleKeys", "Flags", "58")),

            "CastToDevice" => ValueExists(RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked",
                "{7AD84985-87B4-4a16-BE58-8B72A5B390F7}"),

            "VBS" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\CredentialGuard", "Enabled", 0)),

            "TaskbarToLeft" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl", 0),

            "SnapAssist" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "EnableSnapAssistFlyout", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "EnableSnapBar", 0),
                StringEquals(RegistryHive.CurrentUser,
                    @"Control Panel\Desktop", "DockMoving", "0")),

            "Widgets" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0)),

            "Chat" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarMn", 0),

            "FilesCompactMode" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "UseCompactMode", 1),

            "Stickers" => Not(DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\PolicyManager\current\device\Stickers", "EnableStickers", 1)),

            "EdgeDiscoverBar" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled", 0),
                DwordEquals(RegistryHive.CurrentUser,
                    @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Edge", "WebWidgetAllowed", 0)),

            "EdgeTelemetry" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Edge", "MetricsReportingEnabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Edge", "PersonalizationReportingEnabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Edge", "UserFeedbackAllowed", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0),
                ServiceDisabled("edgeupdate")),

            "CoPilotAI" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", 0)),

            "WindowsRecall" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "AllowRecallEnablement", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "TurnOffSavingSnapshots", 1)),

            "VisualStudioTelemetry" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\VisualStudio\Telemetry", "TurnOffSwitch", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\VisualStudio\Feedback", "DisableFeedbackDialog", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\VisualStudio\SQM", "OptIn", 0),
                ServiceDisabled("VSStandardCollectorService150")),

            "NvidiaTelemetry" => ServiceDisabled("NvTelemetryContainer"),

            "ChromeTelemetry" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Google\Chrome", "MetricsReportingEnabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Google\Chrome", "ChromeCleanupReportingEnabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Google\Chrome", "ChromeCleanupEnabled", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Google\Chrome", "UserFeedbackAllowed", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Google\Chrome", "DeviceMetricsReportingEnabled", 0)),

            "FirefoxTelemetry" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Mozilla\Firefox", "DisableTelemetry", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Mozilla\Firefox", "DisableDefaultBrowserAgent", 1)),

            "WindowsAI" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAgentConnectors", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "AllowRecallEnablement", 0)),

            // Timer Resolution
            "GlobalTimerResolution" => DwordEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests", 1),

            "HPET" => null, // bcdedit state, fall back to stored

            "DynamicTick" => null, // bcdedit state, fall back to stored

            // Memory Optimization
            "Prefetch" => DwordEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "EnablePrefetcher", 0),

            "LargeSystemCache" => DwordEquals(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "LargeSystemCache", 1),

            "NDU" => ServiceDisabled("Ndu"),

            "PageFileEncryption" => null, // fsutil state, fall back to stored

            // Notification Controls
            "LockScreenNotifications" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Policies\Microsoft\Windows\CurrentVersion\PushNotifications", "NoToastApplicationNotificationOnLockScreen", 1),

            "ToastNotifications" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Policies\Microsoft\Windows\CurrentVersion\PushNotifications", "NoToastApplicationNotification", 1),

            "NotificationCenter" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Policies\Microsoft\Windows\Explorer", "DisableNotificationCenter", 1),

            "SuggestedActions" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\SmartActionPlatform\SmartClipboard", "Disabled", 1),

            // Privacy Hardening
            "WiFiSense" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\WcmSvc\wifinetworkmanager\config", "AutoConnectAllowedOEM", 0),

            "WebSearchResults" => All(
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1),
                DwordEquals(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0)),

            "AppLaunchTracking" => DwordEquals(RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs", 0),

            "TimelineHistory" => All(
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", 0),
                DwordEquals(RegistryHive.LocalMachine,
                    @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0)),

            // Context Menu
            "TakeOwnership" => null, // shell handler, fall back to stored

            "OpenCmdHere" => null, // shell handler, fall back to stored

            "CopyFilePath" => null, // shell handler, fall back to stored

            "NetworkThrottling" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile",
                "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF)),

            "Nagle" => AnySubKeyDwordEquals(
                @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces",
                "TcpAckFrequency", 1),

            "RSS" => NetshBoolEquals("int tcp show global", "Receive-Side Scaling State", "enabled"),

            "ECN" => NetshBoolEquals("int tcp show global", "ECN Capability", "enabled"),

            "Congestion" => AnyNetshStringEquals("ctcp",
                ("int tcp show supplemental", "Congestion Control Provider"),
                ("int tcp show global", "Congestion Control Provider"),
                ("int tcp show global", "Add-On Congestion Control Provider")),

            "IPv6" => DwordAtLeast(RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters",
                "DisabledComponents", 0xFF),

            "P2PDelivery" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0),

            "Hotspot20" => DwordEquals(RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\WlanSvc\AnqpCache", "OsuRegistrationStatus", 0),

            "NetBIOS" => AnySubKeyDwordEquals(
                @"SYSTEM\CurrentControlSet\Services\NetBT\Parameters\Interfaces",
                "NetbiosOptions", 2),

            _ => null
        };
    }

    // Bulk-detect states for all known tags.
    public static Dictionary<string, bool> DetectAll(IEnumerable<string> tags)
    {
        var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in tags)
        {
            try
            {
                var state = DetectState(tag);
                if (state.HasValue)
                {
                    result[tag] = state.Value;
                }
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"SystemStateDetector.DetectState({tag}) failed: {ex.Message}");
            }
        }
        return result;
    }

    // Detects system state for all known toggles and writes results to the RyTuneX registry key
    public static void SyncToRegistry()
    {
        try
        {
            var detected = DetectAll(AllTags);
            if (detected.Count == 0)
            {
                return;
            }

            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegView);
            using var key = baseKey.CreateSubKey(@"SOFTWARE\RyTuneX\Optimizations");
            if (key == null)
            {
                return;
            }

            foreach (var (tag, isOn) in detected)
            {
                key.SetValue(tag, isOn ? 1 : 0, RegistryValueKind.DWord);
            }
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"SystemStateDetector.SyncToRegistry failed: {ex.Message}");
        }
    }

    private static readonly string[] AllTags =
    [
        // Optimize System Page
        "RecommendedSectionStartMenu", "LegacyBootMenu", "OptimizeNTFS",
        "PrioritizeForegroundApplications", "WPBT", "ServiceHostSplitting",
        "MenuShowDelay", "MouseHoverTime", "KeyboardLatency", "MouseAcceleration",
        "BackgroundApps", "AutoComplete",
        "CrashDump", "RemoteAssistance", "WindowShake", "CopyMoveContextMenu",
        "TaskTimeouts", "LowDiskSpaceChecks", "LinkResolve", "ServiceTimeouts",
        "RemoteRegistry", "FileExtensionsAndHiddenFiles", "SystemProfile",
        "TelemetryServices", "HomeGroup", "PrintService", "SysMain",
        "CompatibilityAssistant", "SystemRestore", "WindowsTransparency",
        "WindowsDarkMode", "VerboseLogon", "ClassicContextMenu", "Search",
        "Biometrics", "SMBv1", "SMBv2", "ErrorReporting", "Cortana",
        "GamingMode", "FullscreenOptimizations", "UsbPowerSaving", "PowerThrottling",
        "GpuDriverTweaks", "StoreUpdates", "OneDrive",
        "NewsAndInterests", "Hibernation", "EndTask", "MediaPlayerSharing",

        // Privacy Page
        "SpotlightFeatures", "TailoredExperiences", "CloudOptimizedContent",
        "FeedbackNotifications", "AdvertisingID", "BluetoothAdvertising",
        "AutomaticRestartSignOn", "HandwritingDataSharing", "TextInputDataCollection",
        "InputPersonalization", "SafeSearchMode", "ActivityUploads", "ClipboardSync",
        "MessageSync", "SettingSync", "VoiceActivation", "FindMyDevice",
        "ActivityFeed", "Cdp", "DiagnosticsToast", "OnlineSpeechPrivacy",
        "LocationAccess", "LocationFeatures",

        // Features Page
        "GameBar", "QuickAccessHistory", "StartMenuAds", "MyPeople",
        "Drivers", "WindowsInk", "SpellingAndTypingFeatures", "FaxService",
        "InsiderService", "SmartScreen", "CloudClipboard", "StickyKeys",
        "CastToDevice", "VBS", "TaskbarToLeft", "SnapAssist", "Widgets",
        "Chat", "FilesCompactMode", "Stickers", "EdgeDiscoverBar",
        "EdgeTelemetry", "CoPilotAI", "WindowsRecall", "VisualStudioTelemetry",
        "NvidiaTelemetry", "ChromeTelemetry", "FirefoxTelemetry", "WindowsAI",

        // Network Page
        "NetworkThrottling", "Nagle", "RSS", "ECN", "Congestion",
        "IPv6", "P2PDelivery", "Hotspot20", "NetBIOS"
    ];

    // Registry helpers
    private static bool? DwordEquals(RegistryHive hive, string keyPath, string valueName, int expected)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegView);
            using var key = baseKey.OpenSubKey(keyPath, writable: false);
            if (key == null) return null;

            var val = key.GetValue(valueName);
            if (val is int intVal) return intVal == expected;
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static bool? StringEquals(RegistryHive hive, string keyPath, string valueName, string expected)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegView);
            using var key = baseKey.OpenSubKey(keyPath, writable: false);
            if (key == null) return null;

            var val = key.GetValue(valueName);
            if (val is string strVal) return strVal.Equals(expected, StringComparison.OrdinalIgnoreCase);
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static bool? KeyExists(RegistryHive hive, string keyPath)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegView);
            using var key = baseKey.OpenSubKey(keyPath, writable: false);
            return key != null;
        }
        catch
        {
            return null;
        }
    }

    private static bool? ValueExists(RegistryHive hive, string keyPath, string? valueName = null)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegView);
            using var key = baseKey.OpenSubKey(keyPath, writable: false);
            if (key == null) return false;
            if (valueName == null) return true;
            return key.GetValue(valueName) != null;
        }
        catch
        {
            return null;
        }
    }

    private static bool? AnyDisplayAdapterTweaksApplied()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegView);
            using var classKey = baseKey.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}",
                writable: false);

            if (classKey == null) return null;

            var sawAdapterKey = false;
            foreach (var subKeyName in classKey.GetSubKeyNames())
            {
                if (subKeyName.Length != 4 || !subKeyName.All(char.IsDigit))
                {
                    continue;
                }

                sawAdapterKey = true;
                using var adapterKey = classKey.OpenSubKey(subKeyName, writable: false);
                if (adapterKey == null) continue;

                var amdTweaksApplied =
                    DwordValueEquals(adapterKey, "EnableULPS", 0) &&
                    DwordValueEquals(adapterKey, "DisablePowerGating", 1);
                var nvidiaTweaksApplied =
                    DwordValueEquals(adapterKey, "DisableDynamicPstate", 1) &&
                    DwordValueEquals(adapterKey, "DisableASyncPstates", 1);
                var intelTweaksApplied =
                    DwordValueEquals(adapterKey, "Display1_DisableAsyncFlips", 1) &&
                    DwordValueEquals(adapterKey, "AdaptiveVsyncEnable", 0);

                if (amdTweaksApplied || nvidiaTweaksApplied || intelTweaksApplied)
                {
                    return true;
                }
            }

            return sawAdapterKey ? false : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool DwordValueEquals(RegistryKey key, string valueName, int expected)
    {
        return key.GetValue(valueName) is int value && value == expected;
    }

    private static bool? DwordAtLeast(RegistryHive hive, string keyPath, string valueName, int minimum)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegView);
            using var key = baseKey.OpenSubKey(keyPath, writable: false);
            if (key == null) return null;

            var val = key.GetValue(valueName);
            if (val is int intVal) return (uint)intVal >= (uint)minimum;
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static bool? AnySubKeyDwordEquals(string keyPath, string valueName, int expected)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegView);
            using var parentKey = baseKey.OpenSubKey(keyPath, writable: false);
            if (parentKey == null) return null;

            foreach (var subKeyName in parentKey.GetSubKeyNames())
            {
                using var subKey = parentKey.OpenSubKey(subKeyName, writable: false);
                if (subKey == null) continue;
                if (subKey.GetValue(valueName) is int value && value == expected) return true;
            }
            return false;
        }
        catch
        {
            return null;
        }
    }

    private static string RunNetsh(string arguments)
    {
        try
        {
            using var process = new System.Diagnostics.Process
            {
                StartInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "netsh.exe",
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                }
            };

            if (!process.Start())
            {
                throw new InvalidOperationException("Failed to start netsh.");
            }

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(30_000))
            {
                try { process.Kill(entireProcessTree: true); }
                catch (Exception ex) { _ = LogHelper.LogWarning($"Could not terminate timed-out netsh process: {ex.Message}"); }

                if (!process.WaitForExit(5_000))
                {
                    _ = LogHelper.LogWarning($"Timed-out netsh process did not exit after termination was requested.");
                    return string.Empty;
                }

                _ = LogHelper.LogWarning($"Timed out running netsh {arguments}.");
                return string.Empty;
            }

            var output = outputTask.GetAwaiter().GetResult();
            var error = errorTask.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
            {
                _ = LogHelper.LogWarning($"netsh {arguments} exited with code {process.ExitCode}: {error.Trim()}");
                return string.Empty;
            }

            return output.Trim();
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"Error running netsh {arguments}: {ex.Message}");
            return string.Empty;
        }
    }

    private static bool? NetshBoolEquals(string arguments, string label, string expectedValue)
    {
        var output = RunNetsh(arguments);
        if (string.IsNullOrEmpty(output)) return null;

        foreach (var line in output.Split('\n'))
        {
            if (line.Contains(label, StringComparison.OrdinalIgnoreCase))
            {
                var parts = line.Split(':');
                if (parts.Length >= 2)
                    return parts[1].Trim().StartsWith(expectedValue, StringComparison.OrdinalIgnoreCase);
            }
        }
        return null;
    }

    private static bool? AnyNetshStringEquals(string expectedValue, params (string Arguments, string Label)[] checks)
    {
        bool? result = null;
        foreach (var (arguments, label) in checks)
        {
            var match = NetshBoolEquals(arguments, label, expectedValue);
            if (match == true) return true;
            if (match == false) result = false;
        }
        return result;
    }

    private static bool? ServiceDisabled(string serviceName)
    {
        return DwordEquals(RegistryHive.LocalMachine,
            $@"SYSTEM\CurrentControlSet\Services\{serviceName}", "Start", 4);
    }

    private static bool? Not(bool? value) => value.HasValue ? !value.Value : null;

    // Returns true only when all non-null checks are true.
    private static bool? All(params bool?[] checks)
    {
        var seenTrue = false;
        foreach (var c in checks)
        {
            if (c == false) return false;
            if (c == true) seenTrue = true;
        }
        return seenTrue ? true : null;
    }
}
