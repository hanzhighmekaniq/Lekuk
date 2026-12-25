using System;
using System.Globalization;
using System.Linq;
using System.Management;

namespace Lekuk.Sensor;

/// <summary>Memanggil fungsi firmware lewat WMI. Dicari dengan tanda pengenal dan nomornya, karena nama kelasnya bisa berbeda antar model.</summary>
public static class Firmware
{
    private const string Space = @"root\WMI";

    /// <summary>Nama kelas dan fungsi, supaya pencariannya bisa diperiksa tanpa menjalankan apa pun.</summary>
    public static (string Class, string Method, string Input, string Output) Find(string guid, uint number)
    {
        using var search = new ManagementObjectSearcher(Space, "SELECT * FROM meta_class", new EnumerationOptions { UseAmendedQualifiers = true });
        using var classes = search.Get();
        foreach (var type in classes.Cast<ManagementClass>())
            using (type)
            {
                if (Qualifier(type.Qualifiers, "guid") is not string own || !own.Trim('{', '}').Equals(guid, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var method in type.Methods)
                {
                    if (Qualifier(method.Qualifiers, "WmiMethodId") is not { } id || Convert.ToUInt32(id, CultureInfo.InvariantCulture) != number) continue;
                    string input = Only(method.InParameters), output = Only(method.OutParameters);
                    return (type.ClassPath.ClassName, method.Name, input, output);
                }
            }
        throw new InvalidOperationException("Firmware ini tidak ada.");
    }

    /// <returns>Fungsi dengan satu angka masuk dan satu angka keluar.</returns>
    public static Func<uint, ulong> Method(string guid, uint number)
    {
        var (name, method, input, output) = Find(guid, number);
        using var type = new ManagementClass(Space, name, null);
        using var found = type.GetInstances();
        var firmware = found.Cast<ManagementObject>().FirstOrDefault() ?? throw new InvalidOperationException("Tidak ada sensor.");
        return value =>
        {
            using var question = firmware.GetMethodParameters(method);
            question[input] = question.Properties[input].Type is CimType.UInt64 or CimType.SInt64 ? (ulong)value : value;
            using var answer = firmware.InvokeMethod(method, question, null);
            return Convert.ToUInt64(answer[output], CultureInfo.InvariantCulture);
        };
    }

    private static string Only(ManagementBaseObject? parameters) => parameters?.Properties.Cast<PropertyData>().Single(p => p.Name != "ReturnValue" && !p.IsArray).Name ?? throw new InvalidOperationException("Bentuknya lain.");

    private static object? Qualifier(QualifierDataCollection all, string name) => all.Cast<QualifierData>().FirstOrDefault(q => q.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
}
