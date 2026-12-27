using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SuperPuttySetup;

public partial class MainWindow : Window
{
    private enum PayloadMode { EmbeddedZip, ExternalZip, ExternalFolder, PreviewOnly }

    private int _currentStep;
    private bool _isInstalling;
    private bool _installCompleted;
    private PayloadMode _payloadMode = PayloadMode.PreviewOnly;
    private string? _externalPayloadPath;
    private DispatcherTimer? _highlightTimer;
    private int _highlightIndex;

    private readonly (string Tag, string Title, string Body)[] _highlights =
    [
        ("FEATURE HIGHLIGHT", "Windows Terminal-Style Tabs",
            "Sleek rounded tabs with drag-to-reorder, middle-click close, '+' new tab button, and a quick-launch dropdown menu."),
        ("CONPTY & PUTTY", "Bring Your Own PuTTY or ConPTY",
            "Use your own PuTTY installation or launch native Windows OpenSSH, PowerShell 7, WSL2, and Git Bash directly in tabs."),
        ("SESSION MANAGER", "Search & Import from PuTTY",
            "Find any server instantly and import all saved sessions directly from HKCU\\Software\\SimonTatham\\PuTTY\\Sessions."),
        ("OPEN SOURCE", "Soft Light, Dark & Slate Blue",
            "Switch themes anytime from View → Theme. Originally by Jim Radford; modernized by Bipul Jaishwal (2026).")
    ];

    public MainWindow()
    {
        InitializeComponent();

        InstallPathBox.Text = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "SuperPutty Pro");

        var asmVersion = Assembly.GetExecutingAssembly().GetName().Version;
        if (asmVersion is not null)
        {
            VersionBadgeText.Text = $"v{asmVersion}";
        }

        LoadLicenseText();
        UpdateStepperVisuals();
        Loaded += async (_, _) => await RunSystemCheckAsync();
    }

    private void LoadLicenseText()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("SuperPuttySetup.License.txt");
        if (stream is not null)
        {
            using var reader = new StreamReader(stream);
            LicenseTextBlock.Text = reader.ReadToEnd();
        }
        else
        {
            LicenseTextBlock.Text =
                "MIT License\n\n" +
                "Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/\n" +
                "Copyright (c) 2026 Bipul Jaishwal (modifications and modern installer)";
        }
    }

    private async Task RunSystemCheckAsync()
    {
        FooterStatusText.Text = "Running system compatibility check...";
        await Task.Delay(350);

        // 1. OS Check
        SetCheckItem(CheckOsIcon, CheckOsDetail, CheckOsStatus,
            $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})", "Passed", true);
        await Task.Delay(300);

        // 2. Disk Check
        var root = Path.GetPathRoot(InstallPathBox.Text) ?? "C:\\";
        long freeMb = 0;
        try
        {
            var drive = new DriveInfo(root);
            freeMb = drive.AvailableFreeSpace / (1024 * 1024);
        }
        catch { /* ignore */ }

        bool diskOk = freeMb >= 100 || freeMb == 0;
        SetCheckItem(CheckDiskIcon, CheckDiskDetail, CheckDiskStatus,
            freeMb > 0 ? $"{freeMb:N0} MB available on {root}" : $"Target drive: {root}",
            diskOk ? "Passed" : "Low Space", diskOk);
        await Task.Delay(300);

        // 3. Payload detection
        DetectPayload();
        string payloadText = _payloadMode switch
        {
            PayloadMode.EmbeddedZip => "Embedded payload.zip archive detected and ready.",
            PayloadMode.ExternalZip => $"External archive found: {Path.GetFileName(_externalPayloadPath)}",
            PayloadMode.ExternalFolder => "External payload folder detected.",
            _ => "No payload.zip bundled yet (runs in Preview Mode)."
        };
        string payloadStatus = _payloadMode == PayloadMode.PreviewOnly ? "Preview" : "Ready";
        SetCheckItem(CheckPayloadIcon, CheckPayloadDetail, CheckPayloadStatus, payloadText, payloadStatus, true);

        CheckProgressBar.IsIndeterminate = false;
        CheckProgressBar.Value = 100;
        SystemCheckHeading.Text = "System ready for installation";
        FooterStatusText.Text = _payloadMode == PayloadMode.PreviewOnly
            ? "Preview mode: build SuperPutty & place payload.zip beside the project to bundle files."
            : "Compatibility check passed";
        BtnNext.IsEnabled = true;
    }

    private void DetectPayload()
    {
        var asm = Assembly.GetExecutingAssembly();
        if (asm.GetManifestResourceInfo("SuperPuttySetup.payload.zip") is not null)
        {
            _payloadMode = PayloadMode.EmbeddedZip;
            return;
        }

        var exeDir = AppContext.BaseDirectory;
        var extZip = Path.Combine(exeDir, "payload.zip");
        if (File.Exists(extZip))
        {
            _payloadMode = PayloadMode.ExternalZip;
            _externalPayloadPath = extZip;
            return;
        }

        var extDir = Path.Combine(exeDir, "payload");
        if (Directory.Exists(extDir))
        {
            _payloadMode = PayloadMode.ExternalFolder;
            _externalPayloadPath = extDir;
            return;
        }

        _payloadMode = PayloadMode.PreviewOnly;
    }

    private void SetCheckItem(TextBlock icon, TextBlock detail, TextBlock status, string detailText, string statusText, bool ok)
    {
        var brush = ok
            ? (Brush)FindResource("AccentBrush")
            : new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23));

        icon.Text = ok ? "✓" : "!";
        icon.Foreground = brush;
        detail.Text = detailText;
        status.Text = statusText;
        status.Foreground = brush;
    }

    private void GoToStep(int step)
    {
        _currentStep = step;

        PanelSystemCheck.Visibility = step == 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelLicense.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        PanelOptions.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        PanelInstalling.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        PanelFinish.Visibility = step == 4 ? Visibility.Visible : Visibility.Collapsed;

        // Smooth slide-in transition
        StepSlideTransform.X = 28;
        StepHost.Opacity = 0.0;
        var slide = new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var fade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(260));
        StepSlideTransform.BeginAnimation(TranslateTransform.XProperty, slide);
        StepHost.BeginAnimation(OpacityProperty, fade);

        UpdateStepperVisuals();
        UpdateButtonsForStep();
    }

    private void UpdateStepperVisuals()
    {
        var dots = new[] { StepDot0, StepDot1, StepDot2, StepDot3, StepDot4 };
        var nums = new[] { StepNum0, StepNum1, StepNum2, StepNum3, StepNum4 };
        var titles = new[] { StepTitle0, StepTitle1, StepTitle2, StepTitle3, StepTitle4 };

        var accent = (Brush)FindResource("AccentBrush");
        var accentDim = (Brush)FindResource("AccentDimBrush");
        var textPrimary = (Brush)FindResource("TextPrimaryBrush");
        var textMuted = (Brush)FindResource("TextMutedBrush");
        var borderSubtle = (Brush)FindResource("BorderSubtleBrush");

        for (int i = 0; i < 5; i++)
        {
            if (i < _currentStep)
            {
                dots[i].Background = accent;
                dots[i].BorderBrush = accent;
                nums[i].Text = "✓";
                nums[i].Foreground = new SolidColorBrush(Color.FromRgb(0x0B, 0x0D, 0x0F));
                titles[i].Foreground = textPrimary;
            }
            else if (i == _currentStep)
            {
                dots[i].Background = accentDim;
                dots[i].BorderBrush = accent;
                nums[i].Text = (i + 1).ToString();
                nums[i].Foreground = accent;
                titles[i].Foreground = textPrimary;
            }
            else
            {
                dots[i].Background = Brushes.Transparent;
                dots[i].BorderBrush = borderSubtle;
                nums[i].Text = (i + 1).ToString();
                nums[i].Foreground = textMuted;
                titles[i].Foreground = textMuted;
            }
        }
    }

    private void UpdateButtonsForStep()
    {
        switch (_currentStep)
        {
            case 0:
                BtnBack.Visibility = Visibility.Collapsed;
                BtnCancel.Visibility = Visibility.Visible;
                BtnNext.Content = "AGREE & CONTINUE";
                BtnNext.IsEnabled = true;
                break;
            case 1:
                BtnBack.Visibility = Visibility.Visible;
                BtnCancel.Visibility = Visibility.Visible;
                BtnNext.Content = "CONTINUE";
                BtnNext.IsEnabled = AcceptLicenseCheck.IsChecked == true;
                FooterStatusText.Text = "Accept the MIT License to proceed";
                break;
            case 2:
                BtnBack.Visibility = Visibility.Visible;
                BtnCancel.Visibility = Visibility.Visible;
                BtnNext.Content = "INSTALL";
                BtnNext.IsEnabled = true;
                FooterStatusText.Text = RadioExpress.IsChecked == true
                    ? "Express installation selected"
                    : "Custom installation selected";
                break;
            case 3:
                BtnBack.Visibility = Visibility.Collapsed;
                BtnCancel.Visibility = Visibility.Collapsed;
                BtnNext.Content = "INSTALLING...";
                BtnNext.IsEnabled = false;
                FooterStatusText.Text = "Do not close this window while installing";
                break;
            case 4:
                BtnBack.Visibility = Visibility.Collapsed;
                BtnCancel.Visibility = Visibility.Collapsed;
                BtnNext.Content = "CLOSE";
                BtnNext.IsEnabled = true;
                FooterStatusText.Text = "Installation finished";
                break;
        }
    }

    private void StartHighlightCarousel()
    {
        _highlightIndex = 0;
        ShowHighlight(0, animate: false);
        _highlightTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        _highlightTimer.Tick += (_, _) =>
        {
            _highlightIndex = (_highlightIndex + 1) % _highlights.Length;
            ShowHighlight(_highlightIndex, animate: true);
        };
        _highlightTimer.Start();
    }

    private void ShowHighlight(int index, bool animate)
    {
        var item = _highlights[index];
        if (!animate)
        {
            HighlightTag.Text = item.Tag;
            HighlightTitle.Text = item.Title;
            HighlightBody.Text = item.Body;
            return;
        }

        var fadeOut = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(220));
        fadeOut.Completed += (_, _) =>
        {
            HighlightTag.Text = item.Tag;
            HighlightTitle.Text = item.Title;
            HighlightBody.Text = item.Body;
            var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(280));
            HighlightCard.BeginAnimation(OpacityProperty, fadeIn);
        };
        HighlightCard.BeginAnimation(OpacityProperty, fadeOut);
    }

    private async Task RunInstallationAsync()
    {
        _isInstalling = true;
        StartHighlightCarousel();
        InstallLogText.Text = "";

        string targetDir = InstallPathBox.Text.Trim();
        bool express = RadioExpress.IsChecked == true;
        bool createDesktop = express || ChkDesktopShortcut.IsChecked == true;
        bool createStartMenu = express || ChkStartMenuShortcut.IsChecked == true;
        bool includeThemes = express || ChkDefaultThemes.IsChecked == true;

        try
        {
            await ReportStepAsync(8, "Preparing environment...", "Checking for running instances",
                $"[INIT] Target directory: {targetDir}");

            if (_payloadMode != PayloadMode.PreviewOnly)
            {
                await EnsureAppClosedAsync(targetDir);
                Directory.CreateDirectory(targetDir);
            }

            await ReportStepAsync(22, "Extracting core components...", "SuperPuttyPro.exe & runtime libraries",
                "[CORE] Deploying SuperPutty Pro binaries...");

            if (_payloadMode == PayloadMode.EmbeddedZip)
            {
                await Task.Run(() => ExtractEmbeddedZip(targetDir, includeThemes));
                AppendLog("[CORE] Embedded archive extracted successfully.");
            }
            else if (_payloadMode == PayloadMode.ExternalZip && _externalPayloadPath is not null)
            {
                await Task.Run(() => ExtractZipFile(_externalPayloadPath, targetDir, includeThemes));
                AppendLog($"[CORE] Extracted {Path.GetFileName(_externalPayloadPath)}.");
            }
            else if (_payloadMode == PayloadMode.ExternalFolder && _externalPayloadPath is not null)
            {
                await Task.Run(() => CopyDirectory(_externalPayloadPath, targetDir, includeThemes));
                AppendLog("[CORE] Copied files from payload directory.");
            }
            else
            {
                await Task.Delay(650);
                AppendLog("[PREVIEW] Simulating SuperPuttyPro.exe extraction");
                await Task.Delay(500);
                AppendLog("[PREVIEW] Simulating log4net.dll, Renci.SshNet.dll, WeifenLuo.WinFormsUI.Docking.dll");
            }

            await ReportStepAsync(52, "Installing themes & assets...",
                includeThemes ? "Applying default icon theme pack" : "Skipping optional themes",
                includeThemes ? "[THEME] Installing default session icons..." : "[THEME] Skipped by user.");
            await Task.Delay(600);

            await ReportStepAsync(72, "Configuring shortcuts...",
                "Updating Start Menu & Desktop entries",
                "[SHORTCUT] Processing shortcut preferences...");

            if (_payloadMode != PayloadMode.PreviewOnly)
            {
                string exePath = Path.Combine(targetDir, "SuperPuttyPro.exe");
                if (File.Exists(exePath))
                {
                    if (createDesktop)
                    {
                        var desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "SuperPutty Pro.lnk");
                        CreateWindowsShortcut(desktopLnk, exePath, targetDir, "SuperPutty Pro SSH Window Manager");
                        AppendLog("[SHORTCUT] Created Desktop shortcut.");
                    }
                    if (createStartMenu)
                    {
                        var menuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "SuperPutty Pro");
                        Directory.CreateDirectory(menuDir);
                        CreateWindowsShortcut(Path.Combine(menuDir, "SuperPutty Pro.lnk"), exePath, targetDir, "SuperPutty Pro SSH Window Manager");
                        AppendLog("[SHORTCUT] Created Start Menu shortcut.");
                    }
                }
            }
            else
            {
                await Task.Delay(550);
                if (createDesktop) AppendLog("[PREVIEW] Would create Desktop shortcut.");
                if (createStartMenu) AppendLog("[PREVIEW] Would create Start Menu shortcut.");
            }

            await ReportStepAsync(88, "Registering installation...", "Writing application metadata",
                "[REG] Registering SuperPuTTY metadata...");

            if (_payloadMode != PayloadMode.PreviewOnly)
            {
                RegisterUninstallEntry(targetDir);
                AppendLog("[REG] Registered HKCU\\Software\\BJ\\SuperPuttyPro and Apps & Features entry.");
            }
            else
            {
                await Task.Delay(500);
                AppendLog("[PREVIEW] Would register HKCU\\Software\\BJ\\SuperPuttyPro and uninstall entry.");
            }

            await ReportStepAsync(100, "Finalizing setup...", "Installation complete",
                "[DONE] SuperPuTTY setup completed successfully.");
            await Task.Delay(450);

            _highlightTimer?.Stop();
            _isInstalling = false;
            _installCompleted = true;

            SummaryPathText.Text = $"Location: {targetDir}";
            SummaryModeText.Text = $"Mode: {(express ? "Express" : "Custom")}  •  Publisher: Bipul Jaishwal";
            SummaryModeNotice.Text = _payloadMode == PayloadMode.PreviewOnly
                ? "Preview Mode completed. Drop a payload.zip into SuperPuttySetup/ and rebuild to create a full standalone installer."
                : "All files, shortcuts, and metadata were installed cleanly.";
            ChkLaunchApp.IsEnabled = _payloadMode != PayloadMode.PreviewOnly && File.Exists(Path.Combine(targetDir, "SuperPuttyPro.exe"));
            ChkLaunchApp.IsChecked = ChkLaunchApp.IsEnabled;

            GoToStep(4);
        }
        catch (Exception ex)
        {
            _highlightTimer?.Stop();
            _isInstalling = false;
            AppendLog($"[ERROR] {ex.Message}");
            InstallActionText.Text = "Installation encountered an error";
            InstallDetailText.Text = ex.Message;
            FooterStatusText.Text = "Installation failed";
            BtnCancel.Visibility = Visibility.Visible;
            BtnCancel.Content = "CLOSE";
            BtnNext.Visibility = Visibility.Collapsed;
        }
    }

    private async Task EnsureAppClosedAsync(string targetDir)
    {
        string normalizedTarget = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                  + Path.DirectorySeparatorChar;

        var candidates = new List<Process>();
        candidates.AddRange(Process.GetProcessesByName("SuperPuttyPro"));
        foreach (var legacy in Process.GetProcessesByName("SuperPutty"))
        {
            try
            {
                string? exePath = legacy.MainModule?.FileName;
                if (!string.IsNullOrEmpty(exePath) &&
                    exePath.StartsWith(normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    candidates.Add(legacy);
                }
                else
                {
                    legacy.Dispose();
                }
            }
            catch
            {
                legacy.Dispose();
            }
        }

        // Deduplicate by PID in case a process matches twice
        var running = candidates
            .GroupBy(p => { try { return p.Id; } catch { return -1; } })
            .Where(g => g.Key > 0)
            .Select(g => g.First())
            .ToList();

        if (running.Count == 0) return;

        var answer = MessageBox.Show(
            "SuperPutty Pro is currently running and locking files (such as log4net.dll).\n\nClose SuperPutty Pro automatically to continue installing?",
            "SuperPutty Pro Installer",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Information);

        if (answer != MessageBoxResult.OK)
        {
            foreach (var p in running) p.Dispose();
            throw new InvalidOperationException("Please close SuperPutty Pro and run the installer again.");
        }

        AppendLog($"[INIT] Closing {running.Count} running SuperPutty Pro process(es)...");
        int selfPid = Environment.ProcessId;
        foreach (var proc in running)
        {
            try
            {
                if (proc.Id == selfPid) continue;
                if (!proc.HasExited)
                {
                    try { proc.CloseMainWindow(); } catch { }
                    if (!proc.WaitForExit(1500))
                    {
                        // Do NOT pass entireProcessTree: true — if the updater launched this installer,
                        // killing the parent's process tree would kill the installer itself.
                        try
                        {
                            proc.Kill();
                            proc.WaitForExit(5000);
                        }
                        catch (Exception killEx)
                        {
                            AppendLog($"[WARN] Direct kill failed for PID {proc.Id} ({killEx.Message}); trying taskkill...");
                            try
                            {
                                using var tk = Process.Start(new ProcessStartInfo
                                {
                                    FileName = "taskkill.exe",
                                    Arguments = $"/F /PID {proc.Id}",
                                    UseShellExecute = false,
                                    CreateNoWindow = true
                                });
                                tk?.WaitForExit(5000);
                            }
                            catch (Exception tkEx)
                            {
                                AppendLog($"[WARN] taskkill failed for PID {proc.Id}: {tkEx.Message}");
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[WARN] Error closing process: {ex.Message}");
            }
            finally
            {
                proc.Dispose();
            }
        }

        // Wait until locked DLL file handles are actually released by Windows; fail clearly if still locked.
        string lockProbe = Path.Combine(targetDir, "log4net.dll");
        bool unlocked = !File.Exists(lockProbe);
        for (int attempt = 0; attempt < 15 && !unlocked; attempt++)
        {
            try
            {
                using var fs = new FileStream(lockProbe, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                unlocked = true;
            }
            catch (IOException)
            {
                if (attempt == 3 || attempt == 8)
                {
                    foreach (var name in new[] { "SuperPuttyPro", "SuperPutty" })
                    {
                        foreach (var p in Process.GetProcessesByName(name))
                        {
                            try
                            {
                                if (p.Id == selfPid) continue;
                                string? exePath = p.MainModule?.FileName;
                                if (!string.IsNullOrEmpty(exePath) &&
                                    exePath.StartsWith(normalizedTarget, StringComparison.OrdinalIgnoreCase))
                                {
                                    p.Kill();
                                    p.WaitForExit(3000);
                                }
                            }
                            catch { }
                            finally { p.Dispose(); }
                        }
                    }
                }
                await Task.Delay(350);
            }
        }

        if (!unlocked)
        {
            throw new IOException(
                $"'{lockProbe}' is still locked by another process. Please close SuperPutty Pro manually and click Install again.");
        }

        AppendLog("[INIT] SuperPutty Pro closed and files unlocked. Continuing installation.");
    }

    private async Task ReportStepAsync(double percent, string action, string detail, string logLine)
    {
        InstallActionText.Text = action;
        InstallDetailText.Text = detail;
        AppendLog(logLine);

        var anim = new DoubleAnimation(InstallProgressBar.Value, percent, TimeSpan.FromMilliseconds(380))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        InstallProgressBar.BeginAnimation(ProgressBar.ValueProperty, anim);
        InstallPercentText.Text = $"{(int)Math.Round(percent)}%";
        await Task.Delay(250);
    }

    private void AppendLog(string line)
    {
        var ts = DateTime.Now.ToString("HH:mm:ss");
        InstallLogText.Text += $"[{ts}] {line}\n";
        LogScrollViewer.ScrollToEnd();
    }

    private static void ExtractEmbeddedZip(string targetDir, bool includeThemes)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("SuperPuttySetup.payload.zip")
            ?? throw new InvalidOperationException("Embedded payload.zip stream not found.");
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        ExtractArchive(archive, targetDir, includeThemes);
    }

    private static void ExtractZipFile(string zipPath, string targetDir, bool includeThemes)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        ExtractArchive(archive, targetDir, includeThemes);
    }

    private static void ExtractArchive(ZipArchive archive, string targetDir, bool includeThemes)
    {
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            if (!includeThemes && entry.FullName.StartsWith("themes/", StringComparison.OrdinalIgnoreCase)) continue;

            var destPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
            if (!destPath.StartsWith(Path.GetFullPath(targetDir), StringComparison.OrdinalIgnoreCase)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    entry.ExtractToFile(destPath, overwrite: true);
                    break;
                }
                catch (IOException) when (attempt < 4)
                {
                    Thread.Sleep(400);
                }
            }
        }
    }

    private static void CopyDirectory(string sourceDir, string targetDir, bool includeThemes)
    {
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, file);
            if (!includeThemes && rel.StartsWith("themes" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;

            var dest = Path.Combine(targetDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, overwrite: true);
        }
    }

    private static void CreateWindowsShortcut(string shortcutPath, string targetPath, string workingDir, string description)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(shortcutPath);
        shortcut.TargetPath = targetPath;
        shortcut.WorkingDirectory = workingDir;
        shortcut.Description = description;
        shortcut.Save();
    }

    private static void RegisterUninstallEntry(string targetDir)
    {
        using (var appKey = Registry.CurrentUser.CreateSubKey(@"Software\BJ\SuperPuttyPro"))
        {
            appKey.SetValue("installed", 1, RegistryValueKind.DWord);
        }

        // Write a real, self-cleaning uninstaller so Windows Settings & Control Panel enable Uninstall.
        WriteUninstallerScripts(targetDir);
        string uninstallCmd = Path.Combine(targetDir, "uninstall.cmd");

        // Compute installed size in KB for Windows Apps & Features / Control Panel.
        long totalBytes = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(targetDir, "*", SearchOption.AllDirectories))
            {
                try { totalBytes += new FileInfo(file).Length; } catch { }
            }
        }
        catch { }
        int estimatedSizeKb = (int)Math.Clamp(totalBytes / 1024, 1, int.MaxValue);

        var appVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.8.10.0";
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\SuperPuttyPro");
        key.SetValue("DisplayName", "SuperPutty Pro");
        key.SetValue("DisplayVersion", appVersion);
        key.SetValue("Publisher", "Bipul Jaishwal");
        key.SetValue("InstallLocation", targetDir);
        key.SetValue("DisplayIcon", Path.Combine(targetDir, "SuperPuttyPro.exe") + ",0");
        key.SetValue("UninstallString", $"\"{uninstallCmd}\"");
        key.SetValue("QuietUninstallString", $"\"{uninstallCmd}\" /quiet");
        key.SetValue("EstimatedSize", estimatedSizeKb, RegistryValueKind.DWord);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
        key.SetValue("URLInfoAbout", "https://github.com/bipuljaishwal/SuperPutty-Pro", RegistryValueKind.String);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);

        // Remove stale duplicate "SuperPutty Pro" entries left by older installers (e.g., 1.6.2.0)
        // without ever touching Jim Radford's original "SuperPuTTY" (1.5.0.1).
        CleanupLegacyProUninstallEntries();
    }

    private static void WriteUninstallerScripts(string targetDir)
    {
        string psScriptPath = Path.Combine(targetDir, "Uninstall-SuperPuttyPro.ps1");
        string cmdPath = Path.Combine(targetDir, "uninstall.cmd");

        string psScript = """
param([switch]$Quiet)
$ErrorActionPreference = 'SilentlyContinue'
$targetDir = Split-Path -Parent $MyInvocation.MyCommand.Path

if (-not $Quiet) {
    Add-Type -AssemblyName System.Windows.Forms
    $res = [System.Windows.Forms.MessageBox]::Show(
        "Uninstall SuperPutty Pro?`n`nYour saved sessions, layouts, settings, and vault will be preserved.",
        "Uninstall SuperPutty Pro",
        [System.Windows.Forms.MessageBoxButtons]::YesNo,
        [System.Windows.Forms.MessageBoxIcon]::Question)
    if ($res -ne [System.Windows.Forms.DialogResult]::Yes) {
        exit 0
    }
}

Get-Process -Name 'SuperPuttyPro' | Where-Object {
    try { $_.MainModule.FileName -like "$targetDir*" } catch { $false }
} | Stop-Process -Force

$desktopLnk = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'SuperPutty Pro.lnk'
if (Test-Path $desktopLnk) { Remove-Item $desktopLnk -Force }

$startMenuDir = Join-Path ([Environment]::GetFolderPath('Programs')) 'SuperPutty Pro'
if (Test-Path $startMenuDir) { Remove-Item $startMenuDir -Recurse -Force }

Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SuperPuttyPro' -Recurse -Force
Remove-Item 'HKCU:\Software\BJ\SuperPuttyPro' -Recurse -Force

# Delete the install folder after this PowerShell process exits.
$escaped = $targetDir.Replace('"', '""')
Start-Process -FilePath 'cmd.exe' -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$escaped`"" -WindowStyle Hidden
""";
        // Write UTF-8 without BOM; trim leading blank line.
        File.WriteAllText(psScriptPath, psScript.TrimStart('\r', '\n') + Environment.NewLine, new System.Text.UTF8Encoding(false));

        string cmdContent = "@echo off\r\n" +
                            "set QUIET=\r\n" +
                            "if /I \"%~1\"==\"/quiet\" set QUIET=-Quiet\r\n" +
                            "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"%~dp0Uninstall-SuperPuttyPro.ps1\" %QUIET%\r\n";
        File.WriteAllText(cmdPath, cmdContent, System.Text.Encoding.ASCII);
    }

    private static void CleanupLegacyProUninstallEntries()
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall", writable: true);
            if (root == null) return;

            foreach (string subName in root.GetSubKeyNames())
            {
                if (string.Equals(subName, "SuperPuttyPro", StringComparison.OrdinalIgnoreCase))
                    continue;

                bool shouldDelete = false;
                using (var sub = root.OpenSubKey(subName))
                {
                    if (sub == null) continue;
                    string? name = sub.GetValue("DisplayName") as string;
                    string? pub = sub.GetValue("Publisher") as string;
                    if (string.Equals(name, "SuperPutty Pro", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(pub, "Bipul Jaishwal", StringComparison.OrdinalIgnoreCase))
                    {
                        shouldDelete = true;
                    }
                }

                if (shouldDelete)
                {
                    root.DeleteSubKeyTree(subName, throwOnMissingSubKey: false);
                }
            }
        }
        catch
        {
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        if (_isInstalling)
        {
            var result = MessageBox.Show(
                "Installation is currently in progress. Are you sure you want to exit?",
                "SuperPuTTY Installer",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes) return;
        }
        Close();
    }

    private void AcceptLicense_Changed(object sender, RoutedEventArgs e)
    {
        if (_currentStep == 1)
            BtnNext.IsEnabled = AcceptLicenseCheck.IsChecked == true;
    }

    private void InstallMode_Changed(object sender, RoutedEventArgs e)
    {
        if (CustomOptionsPanel is null) return;
        CustomOptionsPanel.Visibility = RadioCustom.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (_currentStep == 2)
        {
            FooterStatusText.Text = RadioExpress.IsChecked == true
                ? "Express installation selected"
                : "Custom installation selected";
        }
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select SuperPuTTY Installation Folder",
            InitialDirectory = Directory.Exists(InstallPathBox.Text) ? InstallPathBox.Text : null
        };
        if (dialog.ShowDialog(this) == true)
            InstallPathBox.Text = dialog.FolderName;
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_currentStep > 0 && !_isInstalling)
            GoToStep(_currentStep - 1);
    }

    private async void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_currentStep < 2)
        {
            GoToStep(_currentStep + 1);
        }
        else if (_currentStep == 2)
        {
            GoToStep(3);
            await RunInstallationAsync();
        }
        else if (_currentStep == 4 && _installCompleted)
        {
            if (ChkLaunchApp.IsChecked == true)
            {
                var exePath = Path.Combine(InstallPathBox.Text.Trim(), "SuperPuttyPro.exe");
                if (File.Exists(exePath))
                {
                    Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true });
                }
            }
            Close();
        }
    }
}
