using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace FriendLauncher
{
    internal static class Program
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string SettingsKey = @"Software\FriendAvatar";
        private const string StartupValueName = "FriendAvatar";
        private const string ConfiguredValueName = "StartupConfigured";

        private static readonly string[] Images =
        {
            "standing.png", "smiling.png", "talking.png", "pickup.png", "farting.png",
            "loving.png", "movie.png", "walking1.png",
            "walking2.png", "walking3.png", "walking4.png"
        };

        [STAThread]
        private static void Main(string[] args)
        {
            bool silent = HasArgument(args, "--startup");

            try
            {
                string desktopLauncher = EnsureLauncherOnDesktop();
                ConfigureStartupIfNeeded(desktopLauncher);

                // Don't replace app files while the avatar is already running.
                if (IsFriendRunning())
                {
                    return;
                }

                string installFolder = GetInstallFolder();
                InstallPayloadIfNeeded(installFolder);

                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = Path.Combine(installFolder, "Friend.exe"),
                    WorkingDirectory = installFolder,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                Process.Start(startInfo);
            }
            catch (Exception ex)
            {
                if (!silent)
                {
                    ShowMessage(
                        "Friend Avatar could not start. Please keep FriendLauncher.exe on the Desktop " +
                        "and try again.\r\n\r\nDetails: " + ex.Message,
                        MessageBoxIcon.Error);
                }
            }
        }

        private static bool HasArgument(string[] args, string expected)
        {
            foreach (string argument in args)
            {
                if (String.Equals(argument, expected, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string EnsureLauncherOnDesktop()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            Directory.CreateDirectory(desktop);

            string desktopPath = Path.Combine(desktop, "FriendLauncher.exe");
            string runningPath = Assembly.GetExecutingAssembly().Location;

            if (!String.Equals(Path.GetFullPath(runningPath), Path.GetFullPath(desktopPath),
                StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(runningPath, desktopPath, true);
            }

            return desktopPath;
        }

        private static void ConfigureStartupIfNeeded(string desktopLauncher)
        {
            using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(SettingsKey))
            {
                if (settings == null)
                {
                    throw new InvalidOperationException("Windows could not save the startup setting.");
                }

                int configured = Convert.ToInt32(settings.GetValue(ConfiguredValueName, 0));
                if (configured == 0)
                {
                    SetStartupEnabled(desktopLauncher, true);
                }
                else if (IsStartupEnabled())
                {
                    // Keep the sign-in entry pointed at the current Desktop copy.
                    SetStartupEnabled(desktopLauncher, true);
                }

                settings.SetValue(ConfiguredValueName, 1, RegistryValueKind.DWord);
            }
        }

        private static bool IsStartupEnabled()
        {
            using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                return run != null && run.GetValue(StartupValueName) != null;
            }
        }

        private static void SetStartupEnabled(string desktopLauncher, bool enabled)
        {
            using (RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (run == null)
                {
                    throw new InvalidOperationException("Windows could not save the startup setting.");
                }

                if (enabled)
                {
                    run.SetValue(StartupValueName, "\"" + desktopLauncher + "\" --startup");
                }
                else
                {
                    run.DeleteValue(StartupValueName, false);
                }
            }

            using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(SettingsKey))
            {
                if (settings != null)
                {
                    settings.SetValue(ConfiguredValueName, 1, RegistryValueKind.DWord);
                }
            }
        }

        private static string GetInstallFolder()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FriendAvatar");
        }

        private static void InstallPayloadIfNeeded(string installFolder)
        {
            Directory.CreateDirectory(installFolder);
            string versionPath = Path.Combine(installFolder, "payload.version");
            string currentVersion = Assembly.GetExecutingAssembly().ManifestModule.ModuleVersionId.ToString("N");
            bool versionChanged = !File.Exists(versionPath) ||
                                  !String.Equals(File.ReadAllText(versionPath).Trim(), currentVersion,
                                      StringComparison.Ordinal);

            ExtractResourceIfNeeded(
                "FriendPayload.Friend.exe",
                Path.Combine(installFolder, "Friend.exe"),
                versionChanged);

            // Keep the user's editable message list if it already exists.
            ExtractResourceIfNeeded(
                "FriendPayload.lines.txt",
                Path.Combine(installFolder, "lines.txt"),
                false);

            string imageFolder = Path.Combine(installFolder, "img");
            Directory.CreateDirectory(imageFolder);
            foreach (string image in Images)
            {
                ExtractResourceIfNeeded(
                    "FriendPayload.img." + image,
                    Path.Combine(imageFolder, image),
                    versionChanged);
            }

            File.WriteAllText(versionPath, currentVersion);
        }

        private static void ExtractResourceIfNeeded(string resourceName, string destination, bool forceUpdate)
        {
            if (!forceUpdate && File.Exists(destination))
            {
                return;
            }

            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (input == null)
                {
                    throw new FileNotFoundException("The launcher package is missing " + resourceName + ".");
                }

                using (FileStream output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    input.CopyTo(output);
                }
            }
        }

        private static bool IsFriendRunning()
        {
            return Process.GetProcessesByName("Friend").Length > 0;
        }

        private static void ShowMessage(string text, MessageBoxIcon icon)
        {
            MessageBox.Show(text, "Friend Avatar", MessageBoxButtons.OK, icon);
        }
    }
}
