using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace MochiDock.Services;

public sealed record DriverReloadResult(
    bool Success,
    bool RestartRequired,
    string? DeviceInstanceId,
    string? ErrorMessage);

/// <summary>
/// Restarts a Windows display adapter via SetupAPI (<c>DIF_PROPERTYCHANGE</c>) so registry changes
/// such as <c>DALNonStandardModesBCD1</c> take effect without a full reboot when Windows permits.
/// </summary>
public static class DisplayDriverReloader
{
    private static readonly Guid GuidDevClassDisplay = new("4d36e968-e325-11ce-bfc1-08002be10318");
    private static readonly IntPtr InvalidHandleValue = new(-1);

    private const uint DIGCF_PRESENT = 0x00000002;
    private const uint SPDRP_DRIVER = 0x00000009;

    private const uint DIF_PROPERTYCHANGE = 0x00000012;
    private const uint DICS_ENABLE = 0x00000001;
    private const uint DICS_DISABLE = 0x00000002;
    private const uint DICS_PROPCHANGE = 0x00000003;
    private const uint DICS_FLAG_GLOBAL = 0x00000001;

    private const uint DI_NEEDRESTART = 0x00000080;
    private const uint DI_NEEDREBOOT = 0x00000100;

    private const int ERROR_NO_MORE_ITEMS = 259;
    private const int ERROR_RESTART_REQUIRED = 3010;
    private const int ERROR_REBOOT_REQUIRED = 3011;

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVINFO_DATA
    {
        public int cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_CLASSINSTALL_HEADER
    {
        public int cbSize;
        public uint InstallFunction;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_PROPCHANGE_PARAMS
    {
        public SP_CLASSINSTALL_HEADER ClassInstallHeader;
        public uint StateChange;
        public uint Scope;
        public uint HwProfile;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SP_DEVINSTALL_PARAMS_W
    {
        public int cbSize;
        public uint Flags;
        public uint FlagsEx;
        public IntPtr hwndParent;
        public IntPtr InstallMsgHandler;
        public IntPtr InstallMsgHandlerContext;
        public IntPtr FileQueue;
        public IntPtr ClassInstallReserved;
        public uint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DriverPath;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(
        ref Guid ClassGuid,
        string? Enumerator,
        IntPtr hwndParent,
        uint Flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(
        IntPtr DeviceInfoSet,
        uint MemberIndex,
        ref SP_DEVINFO_DATA DeviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryPropertyW(
        IntPtr DeviceInfoSet,
        ref SP_DEVINFO_DATA DeviceInfoData,
        uint Property,
        out uint PropertyRegDataType,
        byte[]? PropertyBuffer,
        int PropertyBufferSize,
        out int RequiredSize);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstanceIdW(
        IntPtr DeviceInfoSet,
        ref SP_DEVINFO_DATA DeviceInfoData,
        char[]? DeviceInstanceId,
        int DeviceInstanceIdSize,
        out int RequiredSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiSetClassInstallParamsW(
        IntPtr DeviceInfoSet,
        ref SP_DEVINFO_DATA DeviceInfoData,
        ref SP_PROPCHANGE_PARAMS ClassInstallParams,
        int ClassInstallParamsSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiCallClassInstaller(
        uint InstallFunction,
        IntPtr DeviceInfoSet,
        ref SP_DEVINFO_DATA DeviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstallParamsW(
        IntPtr DeviceInfoSet,
        ref SP_DEVINFO_DATA DeviceInfoData,
        ref SP_DEVINSTALL_PARAMS_W DeviceInstallParams);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

    /// <summary>
    /// Restarts the display adapter whose <c>SPDRP_DRIVER</c> matches <c>{4d36e968-e325-11ce-bfc1-08002be10318}\&lt;subkeyName&gt;</c>.
    /// Requires Administrator privileges.
    /// </summary>
    public static DriverReloadResult RestartDisplayAdapter(string subkeyName)
    {
        if (string.IsNullOrWhiteSpace(subkeyName))
            return new DriverReloadResult(false, false, null, "No display adapter subkey was provided.");

        var classGuid = GuidDevClassDisplay;
        IntPtr devInfoSet = SetupDiGetClassDevsW(ref classGuid, null, IntPtr.Zero, DIGCF_PRESENT);
        if (devInfoSet == InvalidHandleValue || devInfoSet == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            return new DriverReloadResult(false, false, null, $"SetupDiGetClassDevs failed: {new Win32Exception(err).Message}");
        }

        try
        {
            string expectedDriver = $@"{GuidDevClassDisplay:B}\{subkeyName.Trim()}";
            var devInfo = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf<SP_DEVINFO_DATA>() };

            for (uint index = 0; SetupDiEnumDeviceInfo(devInfoSet, index, ref devInfo); index++)
            {
                string? driverKey = GetStringProperty(devInfoSet, ref devInfo, SPDRP_DRIVER);
                if (!string.Equals(driverKey, expectedDriver, StringComparison.OrdinalIgnoreCase))
                    continue;

                string? instanceId = GetDeviceInstanceId(devInfoSet, ref devInfo);
                return RestartDevice(devInfoSet, ref devInfo, instanceId);
            }

            int lastErr = Marshal.GetLastWin32Error();
            if (lastErr != 0 && lastErr != ERROR_NO_MORE_ITEMS)
            {
                return new DriverReloadResult(false, false, null, $"SetupDiEnumDeviceInfo failed: {new Win32Exception(lastErr).Message}");
            }

            return new DriverReloadResult(false, false, null, $"Could not find active PnP display device for {expectedDriver}.");
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(devInfoSet);
        }
    }

    private static DriverReloadResult RestartDevice(IntPtr devInfoSet, ref SP_DEVINFO_DATA devInfo, string? instanceId)
    {
        if (TryPropChange(devInfoSet, ref devInfo, DICS_PROPCHANGE, out bool restartRequired, out int err))
        {
            return new DriverReloadResult(true, restartRequired, instanceId, null);
        }

        if (err == ERROR_RESTART_REQUIRED || err == ERROR_REBOOT_REQUIRED)
        {
            return new DriverReloadResult(true, true, instanceId, null);
        }

        // Fallback: DICS_DISABLE followed by DICS_ENABLE if DICS_PROPCHANGE was rejected by the driver stack.
        if (TryPropChange(devInfoSet, ref devInfo, DICS_DISABLE, out bool disableRestart, out _))
        {
            bool enabled = TryPropChange(devInfoSet, ref devInfo, DICS_ENABLE, out bool enableRestart, out int enableErr);
            if (enabled || enableErr == ERROR_RESTART_REQUIRED || enableErr == ERROR_REBOOT_REQUIRED)
            {
                return new DriverReloadResult(
                    true,
                    disableRestart || enableRestart || enableErr == ERROR_RESTART_REQUIRED || enableErr == ERROR_REBOOT_REQUIRED,
                    instanceId,
                    null);
            }
            return new DriverReloadResult(false, false, instanceId, $"Display adapter was disabled but re-enable failed: {new Win32Exception(enableErr).Message}");
        }

        return new DriverReloadResult(false, false, instanceId, $"SetupDiCallClassInstaller failed: {new Win32Exception(err).Message}");
    }

    private static bool TryPropChange(IntPtr devInfoSet, ref SP_DEVINFO_DATA devInfo, uint stateChange, out bool restartRequired, out int errorCode)
    {
        restartRequired = false;
        errorCode = 0;

        var propChange = new SP_PROPCHANGE_PARAMS
        {
            ClassInstallHeader = new SP_CLASSINSTALL_HEADER
            {
                cbSize = Marshal.SizeOf<SP_CLASSINSTALL_HEADER>(),
                InstallFunction = DIF_PROPERTYCHANGE
            },
            StateChange = stateChange,
            Scope = DICS_FLAG_GLOBAL,
            HwProfile = 0
        };

        if (!SetupDiSetClassInstallParamsW(devInfoSet, ref devInfo, ref propChange, Marshal.SizeOf<SP_PROPCHANGE_PARAMS>()))
        {
            errorCode = Marshal.GetLastWin32Error();
            return false;
        }

        if (!SetupDiCallClassInstaller(DIF_PROPERTYCHANGE, devInfoSet, ref devInfo))
        {
            errorCode = Marshal.GetLastWin32Error();
            restartRequired = errorCode == ERROR_RESTART_REQUIRED || errorCode == ERROR_REBOOT_REQUIRED;
            return false;
        }

        var installParams = new SP_DEVINSTALL_PARAMS_W { cbSize = Marshal.SizeOf<SP_DEVINSTALL_PARAMS_W>() };
        if (SetupDiGetDeviceInstallParamsW(devInfoSet, ref devInfo, ref installParams))
        {
            restartRequired = (installParams.Flags & (DI_NEEDRESTART | DI_NEEDREBOOT)) != 0;
        }

        return true;
    }

    private static string? GetStringProperty(IntPtr devInfoSet, ref SP_DEVINFO_DATA devInfo, uint property)
    {
        SetupDiGetDeviceRegistryPropertyW(devInfoSet, ref devInfo, property, out _, null, 0, out int requiredSize);
        if (requiredSize <= 0) return null;

        var buffer = new byte[requiredSize];
        if (!SetupDiGetDeviceRegistryPropertyW(devInfoSet, ref devInfo, property, out _, buffer, buffer.Length, out _))
            return null;

        return System.Text.Encoding.Unicode.GetString(buffer).TrimEnd('\0');
    }

    private static string? GetDeviceInstanceId(IntPtr devInfoSet, ref SP_DEVINFO_DATA devInfo)
    {
        SetupDiGetDeviceInstanceIdW(devInfoSet, ref devInfo, null, 0, out int requiredSize);
        if (requiredSize <= 0) return null;

        var chars = new char[requiredSize];
        if (!SetupDiGetDeviceInstanceIdW(devInfoSet, ref devInfo, chars, chars.Length, out _))
            return null;

        return new string(chars).TrimEnd('\0');
    }
}
