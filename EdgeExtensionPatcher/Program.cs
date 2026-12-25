using EdgeExtensionPatcher.Core;

namespace EdgeExtensionPatcher;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        var localRules = Path.Combine(AppContext.BaseDirectory, "rules.local.json");
        EdgePatchService service;
        string? warning;
        try
        {
            service = EdgePatchService.CreateDefault(localRules, out warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"加载内置规则失败：\n{ex.Message}",
                "Edge 扩展限制补丁器",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        var initialPath = args.Length > 0 && File.Exists(args[0]) ? args[0] : null;
        Application.Run(new MainForm(service, warning, initialPath));
    }
}
