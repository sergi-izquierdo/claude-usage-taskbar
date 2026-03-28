using System.Windows;

namespace ClaudeUsageTaskbar;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Placeholder — will wire up services and main window in later tasks
        MessageBox.Show("Claude Usage Taskbar — scaffold working!");
        Shutdown();
    }
}
