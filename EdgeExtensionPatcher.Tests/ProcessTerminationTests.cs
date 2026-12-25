using System.Diagnostics;
using EdgeExtensionPatcher.Core;
using Xunit;

namespace EdgeExtensionPatcher.Tests;

public sealed class ProcessTerminationTests
{
    [Fact]
    public void TerminateProcessesByName_KillsAllMatchingProcesses()
    {
        const string processName = "edgepatcherkilltest";
        var tempDir = TestSupport.CreateTempDirectory();
        var ping = Path.Combine(Environment.SystemDirectory, "ping.exe");
        Assert.True(File.Exists(ping), $"ping.exe not found at {ping}");
        var copiedExe = Path.Combine(tempDir, processName + ".exe");
        File.Copy(ping, copiedExe);

        Process? process = null;
        try
        {
            process = Process.Start(new ProcessStartInfo
            {
                FileName = copiedExe,
                Arguments = "-t 127.0.0.1",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            Assert.NotNull(process);

            var appeared = false;
            for (var i = 0; i < 30; i++)
            {
                if (EdgePatchService.CountProcessesByName(processName) > 0)
                {
                    appeared = true;
                    break;
                }

                Thread.Sleep(100);
            }

            Assert.True(appeared, "Synthetic process did not start in time.");

            EdgePatchService.TerminateProcessesByName(processName, timeout: TimeSpan.FromSeconds(5));

            Assert.Equal(0, EdgePatchService.CountProcessesByName(processName));
            Assert.True(process.WaitForExit(3000));
        }
        finally
        {
            try
            {
                if (process is { HasExited: false })
                {
                    process.Kill(entireProcessTree: true);
                }

                process?.Dispose();
                Directory.Delete(tempDir, recursive: true);
            }
            catch
            {
                // Best effort cleanup.
            }
        }
    }
}
