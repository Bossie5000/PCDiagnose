using System.IO;
using System.Text.Json;
using PcDiagnose.Core.Json;
using PcDiagnose.Core.Running;
using PcDiagnose.Windows;
using PcDiagnose.Windows.Checks;

namespace PcDiagnose.App;

/// <summary>`PcDiagnose.exe --scan &lt;file&gt;`: run every check without UI and write the scan JSON. Used by CI and for support.</summary>
public static class HeadlessScan
{
    public static async Task<int> RunAsync(string outPath)
    {
        try
        {
            var user = WindowsUserResolver.Resolve();
            var scan = await AllChecks.CreateRunner().RunAsync(new ScanContext(user), null, CancellationToken.None);
            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(scan, new JsonSerializerOptions(JsonDefaults.Options) { WriteIndented = true }));
            return 0;
        }
        catch (Exception ex)
        {
            await File.WriteAllTextAsync(outPath + ".error.txt", ex.ToString());
            return 1;
        }
    }
}
