using Microsoft.Win32;
using RyTuneX.Core.Serialization;
using RyTuneX.Helpers;
using System.ServiceProcess;
using System.Text.Json;

namespace RyTuneX.Services;

public static class ItemRollbackService
{
    private const string BackupRegistryBaseKey = @"SOFTWARE\RyTuneX\ItemBackups";
    private const string ServiceStateValueName = "ServiceStateSnapshot";
    private static readonly TimeSpan ServiceStatusTimeout = TimeSpan.FromSeconds(15);

    public sealed record ServiceStateSnapshot(int? StartValue, ServiceControllerStatus? Status);

    private static RegistryKey GetBaseKey(bool writable = false)
    {
        var baseHive = RegistryHive.LocalMachine;
        var view = Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess
            ? RegistryView.Registry64
            : RegistryView.Default;

        using var rootKey = RegistryKey.OpenBaseKey(baseHive, view);
        var subKey = writable
            ? rootKey.CreateSubKey(BackupRegistryBaseKey)
            : rootKey.OpenSubKey(BackupRegistryBaseKey, writable);

        return subKey ?? (writable ? rootKey.CreateSubKey(BackupRegistryBaseKey) : null!);
    }

    private static HashSet<string>? _cachedRollbackTags;
    private static readonly object RollbackLock = new();

    public static void InvalidateRollbackCache()
    {
        lock (RollbackLock)
        {
            _cachedRollbackTags = null;
        }
    }

    // Saves a pre-apply snapshot of an item's state before applying an optimization
    // Only saves if a snapshot does not already exist (to preserve true initial state)
    public static bool RequiresServiceSnapshot(string tag) => GetServiceNames(tag).Length > 0;

    public static bool SavePreApplyBackup(string tag, bool currentState, string technicalDetails)
    {
        if (string.IsNullOrWhiteSpace(tag)) return false;

        try
        {
            using var baseKey = GetBaseKey(writable: true);
            if (baseKey == null) return false;

            // Preserve the initial state, but upgrade older service backups that lack a service snapshot.
            using var existing = baseKey.OpenSubKey(tag, writable: true);
            if (existing != null)
            {
                if (RequiresServiceSnapshot(tag) && existing.GetValue(ServiceStateValueName) is not string)
                {
                    existing.SetValue(ServiceStateValueName, SerializeServiceStates(tag), RegistryValueKind.String);
                }

                return !RequiresServiceSnapshot(tag) || existing.GetValue(ServiceStateValueName) is string;
            }

            using var itemKey = baseKey.CreateSubKey(tag);
            if (itemKey != null)
            {
                var serviceStates = RequiresServiceSnapshot(tag)
                    ? SerializeServiceStates(tag)
                    : null;
                itemKey.SetValue("PreApplyState", currentState ? 1 : 0, RegistryValueKind.DWord);
                itemKey.SetValue("BackupTimestamp", DateTime.UtcNow.ToString("o"), RegistryValueKind.String);
                itemKey.SetValue("TechnicalDetails", technicalDetails ?? string.Empty, RegistryValueKind.String);
                if (serviceStates != null)
                {
                    itemKey.SetValue(ServiceStateValueName, serviceStates, RegistryValueKind.String);
                }
                InvalidateRollbackCache();
                _ = LogHelper.Log($"[ItemRollbackService] Created rollback point for '{tag}' (PreApplyState={currentState})");
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"[ItemRollbackService] Failed to save rollback backup for {tag}: {ex.Message}");
            return false;
        }
    }

    private static string[] GetServiceNames(string tag) => tag switch
    {
        "TelemetryServices" => OptimizeSystemHelper.TelemetryServiceNames,
        "CompatibilityAssistant" => [OptimizeSystemHelper.CompatibilityAssistantServiceName],
        _ => []
    };

    private static Dictionary<string, ServiceStateSnapshot> CaptureServiceStates(string tag)
    {
        var snapshots = new Dictionary<string, ServiceStateSnapshot>(StringComparer.OrdinalIgnoreCase);
        var registryView = Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess
            ? RegistryView.Registry64
            : RegistryView.Default;

        using var machineKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, registryView);
        foreach (var serviceName in GetServiceNames(tag))
        {
            using var serviceKey = machineKey.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}");
            int? startValue = serviceKey?.GetValue("Start") is int value ? value : null;
            ServiceControllerStatus? status = null;

            if (serviceKey != null)
            {
                try
                {
                    using var controller = new ServiceController(serviceName);
                    status = controller.Status;
                }
                catch (InvalidOperationException)
                {
                    // A service registry entry can remain after the service itself is removed.
                }
            }

            snapshots[serviceName] = new ServiceStateSnapshot(startValue, status);
        }

        return snapshots;
    }

    private static string SerializeServiceStates(string tag) =>
        JsonSerializer.Serialize(
            CaptureServiceStates(tag),
            typeof(Dictionary<string, ServiceStateSnapshot>),
            RyTuneXJsonContext.Default);

    public static async Task RestoreServiceStatesAsync(string tag)
    {
        var serviceNames = GetServiceNames(tag);
        if (serviceNames.Length == 0)
        {
            return;
        }

        string? serializedSnapshot;
        using (var backupKey = GetBaseKey(writable: false)?.OpenSubKey(tag))
        {
            serializedSnapshot = backupKey?.GetValue(ServiceStateValueName) as string;
        }

        if (serializedSnapshot == null)
        {
            _ = LogHelper.LogWarning($"[ItemRollbackService] No original service snapshot exists for '{tag}'. The standard inverse action was used.");
            return;
        }

        var snapshots = JsonSerializer.Deserialize(
            serializedSnapshot,
            typeof(Dictionary<string, ServiceStateSnapshot>),
            RyTuneXJsonContext.Default) as Dictionary<string, ServiceStateSnapshot>
            ?? throw new InvalidDataException($"The service rollback snapshot for '{tag}' is invalid.");
        var registryView = Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess
            ? RegistryView.Registry64
            : RegistryView.Default;

        using (var machineKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, registryView))
        {
            foreach (var serviceName in serviceNames)
            {
                if (!snapshots.TryGetValue(serviceName, out var snapshot))
                {
                    throw new InvalidDataException($"The service rollback snapshot for '{tag}' is missing '{serviceName}'.");
                }

                using var serviceKey = machineKey.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}", writable: true);
                if (serviceKey == null)
                {
                    continue;
                }

                if (snapshot.StartValue is int startValue)
                {
                    serviceKey.SetValue("Start", startValue, RegistryValueKind.DWord);
                }
                else
                {
                    serviceKey.DeleteValue("Start", throwOnMissingValue: false);
                }
            }
        }

        await Task.Run(() =>
        {
            foreach (var serviceName in serviceNames)
            {
                var snapshot = snapshots[serviceName];
                if (snapshot.Status is not (ServiceControllerStatus.Running or ServiceControllerStatus.Stopped))
                {
                    continue;
                }

                using var controller = new ServiceController(serviceName);
                controller.Refresh();
                if (snapshot.Status == ServiceControllerStatus.Running && controller.Status != ServiceControllerStatus.Running)
                {
                    controller.Start();
                    controller.WaitForStatus(ServiceControllerStatus.Running, ServiceStatusTimeout);
                }
                else if (snapshot.Status == ServiceControllerStatus.Stopped && controller.Status != ServiceControllerStatus.Stopped)
                {
                    if (!controller.CanStop)
                    {
                        throw new InvalidOperationException($"Service '{serviceName}' cannot be stopped to restore its original state.");
                    }

                    controller.Stop();
                    controller.WaitForStatus(ServiceControllerStatus.Stopped, ServiceStatusTimeout);
                }
            }
        }).ConfigureAwait(false);
    }

    // Checks if a per-item rollback point exists for the given tag
    public static (bool HasBackup, bool PreApplyState, DateTime? BackupDate, string? TechnicalDetails) GetBackupInfo(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return (false, false, null, null);

        var rollbackTags = GetAvailableRollbackTags();
        if (!rollbackTags.Contains(tag))
        {
            return (false, false, null, null);
        }

        try
        {
            using var baseKey = GetBaseKey(writable: false);
            if (baseKey == null) return (false, false, null, null);

            using var itemKey = baseKey?.OpenSubKey(tag);
            if (itemKey != null)
            {
                var stateVal = itemKey.GetValue("PreApplyState");
                var timeVal = itemKey.GetValue("BackupTimestamp") as string;
                var detailsVal = itemKey.GetValue("TechnicalDetails") as string;

                if (stateVal is int stateInt)
                {
                    DateTime? dt = null;
                    if (DateTime.TryParse(timeVal, out var parsedDt))
                    {
                        dt = parsedDt.ToLocalTime();
                    }
                    return (true, stateInt == 1, dt, detailsVal);
                }
            }
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"[ItemRollbackService] Error checking backup info for {tag}: {ex.Message}");
        }

        return (false, false, null, null);
    }

    // Returns all item tags that currently have an active rollback point saved
    public static HashSet<string> GetAvailableRollbackTags()
    {
        lock (RollbackLock)
        {
            if (_cachedRollbackTags != null)
            {
                return _cachedRollbackTags;
            }

            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var baseKey = GetBaseKey(writable: false);
                if (baseKey != null)
                {
                    foreach (var subKeyName in baseKey.GetSubKeyNames())
                    {
                        result.Add(subKeyName);
                    }
                }
            }
            catch (Exception ex)
            {
                _ = LogHelper.LogError($"[ItemRollbackService] Error listing rollback tags: {ex.Message}");
            }
            _cachedRollbackTags = result;
            return result;
        }
    }

    // Performs per-item rollback for a single item back to its saved pre-apply state
    public static async Task<bool> RollbackItemAsync(string tag)
    {
        var (hasBackup, preApplyState, backupDate, details) = GetBackupInfo(tag);
        if (!hasBackup)
        {
            _ = LogHelper.LogWarning($"[ItemRollbackService] No rollback point found for item '{tag}'.");
            return false;
        }

        _ = LogHelper.Log($"[ItemRollbackService] Executing per-item rollback for '{tag}' -> Restoring PreApplyState={preApplyState}");

        try
        {
            // Execute the toggle action directly without creating UI elements
            // Save the target state to the RyTuneX registry
            try
            {
                var regView = Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess
                    ? RegistryView.Registry64
                    : RegistryView.Default;
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, regView);
                using var key = baseKey.CreateSubKey(@"SOFTWARE\RyTuneX\Optimizations");
                key?.SetValue(tag, preApplyState ? 1 : 0, RegistryValueKind.DWord);
            }
            catch (Exception regEx)
            {
                _ = LogHelper.LogError($"[ItemRollbackService] Failed to save registry state for {tag}: {regEx.Message}");
            }

            // Call the optimization helper directly
            await OptimizationOptions.ExecuteToggleDirectAsync(tag, preApplyState).ConfigureAwait(false);
            await RestoreServiceStatesAsync(tag).ConfigureAwait(false);

            await Task.Delay(300).ConfigureAwait(false);

            // Clear the rollback point since it has been restored
            ClearBackup(tag);

            _ = LogHelper.Log($"[ItemRollbackService] Successfully rolled back item '{tag}'.");
            return true;
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"[ItemRollbackService] Failed to rollback item '{tag}': {ex.Message}");
            return false;
        }
    }

    // Rolls back multiple items sequentially
    public static async Task<int> RollbackMultipleAsync(IEnumerable<string> tags)
    {
        int successCount = 0;
        foreach (var tag in tags)
        {
            if (await RollbackItemAsync(tag).ConfigureAwait(false))
            {
                successCount++;
            }
        }
        return successCount;
    }

    // Removes the rollback backup for a specified item tag
    public static void ClearBackup(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return;

        try
        {
            using var baseKey = GetBaseKey(writable: true);
            baseKey?.DeleteSubKeyTree(tag, throwOnMissingSubKey: false);
            InvalidateRollbackCache();
        }
        catch (Exception ex)
        {
            _ = LogHelper.LogError($"[ItemRollbackService] Error clearing backup for {tag}: {ex.Message}");
        }
    }
}
