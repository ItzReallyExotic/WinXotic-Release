using System.Diagnostics;
using System.Reflection;

namespace GHelper.AutoUpdate;

public class AutoUpdateControl
{
    public AutoUpdateControl(SettingsForm settings)
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version!;
        settings.SetVersionLabel(Properties.Strings.VersionLabel + $": {version.Major}.{version.Minor}.{version.Build}");
    }

    public void Update()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/ItzReallyExotic/WinXotic-Release/releases") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Could not open WinXotic releases: " + ex.Message);
        }
    }
}
