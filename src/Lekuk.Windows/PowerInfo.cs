using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <param name="Percent">Null bila perangkat tidak punya baterai.</param>
public readonly record struct PowerState(int? Percent, bool PluggedIn, bool BatterySaver, TimeSpan? Remaining = null);

public static class PowerInfo
{
    public static PowerState Read()
    {
        if (!GetSystemPowerStatus(out var s)) return new(null, true, false);
        bool noBattery = s.BatteryFlag != 255 && (s.BatteryFlag & 128) != 0;
        int? percent = noBattery || s.BatteryLifePercent > 100 ? null : s.BatteryLifePercent;
        return new(percent, s.ACLineStatus == 1, s.SystemStatusFlag == 1, s.BatteryLifeTime > 0 ? TimeSpan.FromSeconds(s.BatteryLifeTime) : null);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
}
