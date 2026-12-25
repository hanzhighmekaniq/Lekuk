using System;
using System.Globalization;
using System.Linq;
using System.Management;

namespace Lekuk.Sensor;

/// <summary>Sensor laptop Lenovo lewat firmware-nya. Hanya fungsi baca yang dipanggil; kipasnya tidak pernah diatur.</summary>
public sealed class Fans
{
    private const uint Fan1 = 0x04030001, Fan2 = 0x04030002, CpuTemperature = 0x05040000;

    private ManagementObject? _firmware;

    /// <returns>Putaran dua kipas dan suhu prosesor, dipisah spasi: "4200 4500 74".</returns>
    /// <exception cref="ManagementException">Komputer ini tidak menyediakannya.</exception>
    public string Read()
    {
        _firmware ??= Find();
        return string.Join(" ", new[] { Fan1, Fan2, CpuTemperature }.Select(id => Value(_firmware, id).ToString(CultureInfo.InvariantCulture)));
    }

    private static ManagementObject Find()
    {
        using var type = new ManagementClass(@"root\WMI", "LENOVO_OTHER_METHOD", null);
        using var found = type.GetInstances();
        return found.Cast<ManagementObject>().FirstOrDefault() ?? throw new InvalidOperationException("Tidak ada sensor.");
    }

    private static uint Value(ManagementObject firmware, uint id)
    {
        using var question = firmware.GetMethodParameters("GetFeatureValue");
        question["IDs"] = id;
        using var answer = firmware.InvokeMethod("GetFeatureValue", question, null);
        return Convert.ToUInt32(answer["value"], CultureInfo.InvariantCulture);
    }
}
