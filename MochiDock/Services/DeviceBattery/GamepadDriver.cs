using System.Runtime.InteropServices;
using MochiDock.Core;
using Windows.Gaming.Input;

namespace MochiDock.Services.DeviceBattery;

/// <summary>
/// Read-only battery polling for game controllers:
/// PlayStation DualShock 4 / DualSense (HID), Nintendo Switch Pro / Switch mode (HID),
/// Xbox Wireless / Bluetooth / GameSir GIP (Windows.Gaming.Input), and XInput fallback.
/// </summary>
static class GamepadDriver
{
    public static IEnumerable<DeviceBatteryReading> PollHid(
        List<HidCollection> collections,
        HashSet<(ushort, ushort)> claimed,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var results = new List<DeviceBatteryReading>();
        results.AddRange(PollPlayStation(collections, claimed, now, cancellationToken));
        results.AddRange(PollSwitchPro(collections, claimed, now, cancellationToken));
        return results;
    }

    public static IEnumerable<DeviceBatteryReading> PollXbox(
        HashSet<(ushort, ushort)> claimed,
        IReadOnlyList<DeviceBatteryReading> existing,
        DateTimeOffset now)
    {
        var results = new List<DeviceBatteryReading>();
        bool btXbox = existing.Any(r => r.Via == "Bluetooth" && r.Name.Contains("Xbox", StringComparison.OrdinalIgnoreCase));
        int preciseCount = btXbox ? 0 : PollWgi(claimed, results, now);
        if (!btXbox && preciseCount == 0) PollXInput(results, now);
        return results;
    }

    static IEnumerable<DeviceBatteryReading> PollPlayStation(
        List<HidCollection> collections,
        HashSet<(ushort, ushort)> claimed,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        foreach (var c in collections.Where(c =>
            c.Vid == GamepadBatteryProtocol.SonyVendorId &&
            (GamepadBatteryProtocol.IsDualShock4(c.Pid) || GamepadBatteryProtocol.IsDualSense(c.Pid)) &&
            c.UsagePage == 0x01 && c.Usage == 0x05 && c.InputLength >= 10))
        {
            if (cancellationToken.IsCancellationRequested) yield break;
            bool bt = c.InputLength > 64;
            if (bt && c.FeatureLength > 0) HidNative.ReadFeature(c.Path, 0x05, c.FeatureLength);

            var frame = HidNative.ReadInputReport(
                c.Path,
                c.InputLength,
                r => GamepadBatteryProtocol.TryParsePlayStation(c.Pid, bt, r, out _, out _),
                450,
                cancellationToken);
            if (frame is null || !GamepadBatteryProtocol.TryParsePlayStation(c.Pid, bt, frame, out var percent, out var charging))
                continue;

            claimed.Add((c.Vid, c.Pid));
            string via = bt ? "Bluetooth" : (c.Pid == 0x0BA0 ? "Wireless adapter" : "USB cable");
            yield return new DeviceBatteryReading(
                $"ps:{c.Pid:X4}:{PathHash(c.Path)}",
                GamepadBatteryProtocol.PlayStationName(c.Pid),
                BatteryDeviceKind.Gamepad,
                via,
                percent,
                charging,
                true,
                now);
        }
    }

    static IEnumerable<DeviceBatteryReading> PollSwitchPro(
        List<HidCollection> collections,
        HashSet<(ushort, ushort)> claimed,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        foreach (var c in collections.Where(c =>
            c.Vid == GamepadBatteryProtocol.NintendoVendorId &&
            c.Pid == GamepadBatteryProtocol.SwitchProProductId &&
            c.UsagePage == 0x01 && (c.Usage is 0x04 or 0x05) && c.InputLength >= 13 &&
            !claimed.Contains((c.Vid, c.Pid))))
        {
            if (cancellationToken.IsCancellationRequested) yield break;
            var frame = HidNative.ReadInputReport(
                c.Path,
                c.InputLength,
                r => GamepadBatteryProtocol.TryParseSwitchPro(r, out _, out _),
                350,
                cancellationToken);
            if (frame is null || !GamepadBatteryProtocol.TryParseSwitchPro(frame, out var percent, out var charging))
                continue;

            claimed.Add((c.Vid, c.Pid));
            string name = !string.IsNullOrWhiteSpace(c.Product) ? c.Product : "Nintendo Switch Pro Controller";
            yield return new DeviceBatteryReading(
                $"switchpro:{PathHash(c.Path)}",
                name,
                BatteryDeviceKind.Gamepad,
                "Switch mode",
                percent,
                charging,
                true,
                now);
        }
    }

    static int PollWgi(HashSet<(ushort, ushort)> claimed, List<DeviceBatteryReading> into, DateTimeOffset now)
    {
        int added = 0;
        try
        {
            var list = RawGameController.RawGameControllers;
            for (int i = 0; i < list.Count; i++)
            {
                var raw = list[i];
                ushort vid = raw.HardwareVendorId, pid = raw.HardwareProductId;
                if (claimed.Contains((vid, pid)) || !GamepadBatteryProtocol.IsWgiBatterySupported(vid, pid)) continue;
                var report = raw.TryGetBatteryReport();
                if (report == null || report.Status == Windows.System.Power.BatteryStatus.NotPresent) continue;
                var percent = GamepadBatteryProtocol.ComputeWgiPercent(
                    report.RemainingCapacityInMilliwattHours,
                    report.FullChargeCapacityInMilliwattHours);
                if (percent is null) continue;

                string name = vid == GamepadBatteryProtocol.GameSirVendorId
                    ? "GameSir controller"
                    : (!string.IsNullOrWhiteSpace(raw.DisplayName) ? raw.DisplayName : "Xbox controller");

                claimed.Add((vid, pid));
                into.Add(new DeviceBatteryReading(
                    $"xbox:{pid:X4}:{i}",
                    name,
                    BatteryDeviceKind.Gamepad,
                    "Xbox Wireless / Bluetooth",
                    percent,
                    report.Status == Windows.System.Power.BatteryStatus.Charging,
                    true,
                    now));
                added++;
            }
        }
        catch (Exception ex) { AppLog.Warn("DeviceBattery", ex); }
        return added;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct XInputBatteryInfo { public byte BatteryType; public byte BatteryLevel; }

    [StructLayout(LayoutKind.Sequential)]
    struct XInputGamepad { public ushort Buttons; public byte LeftTrigger, RightTrigger; public short ThumbLX, ThumbLY, ThumbRX, ThumbRY; }

    [StructLayout(LayoutKind.Sequential)]
    struct XInputState { public uint PacketNumber; public XInputGamepad Gamepad; }

    [DllImport("xinput1_4.dll")]
    static extern uint XInputGetState(uint dwUserIndex, out XInputState pState);

    [DllImport("xinput1_4.dll")]
    static extern uint XInputGetBatteryInformation(uint dwUserIndex, byte devType, out XInputBatteryInfo pBatteryInformation);

    static void PollXInput(List<DeviceBatteryReading> into, DateTimeOffset now)
    {
        try
        {
            for (uint user = 0; user < 4; user++)
            {
                if (XInputGetState(user, out _) != 0) continue;
                if (XInputGetBatteryInformation(user, 0, out var info) != 0) continue;
                var percent = GamepadBatteryProtocol.XInputBatteryPercent(info.BatteryType, info.BatteryLevel);
                if (percent is null) continue;

                into.Add(new DeviceBatteryReading(
                    $"xinput:{user}",
                    "Xbox controller",
                    BatteryDeviceKind.Gamepad,
                    "XInput",
                    percent,
                    false,
                    true,
                    now));
            }
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    static uint PathHash(string path)
    {
        uint h = 2166136261u;
        foreach (char ch in path) { h ^= ch; h *= 16777619u; }
        return h;
    }
}
