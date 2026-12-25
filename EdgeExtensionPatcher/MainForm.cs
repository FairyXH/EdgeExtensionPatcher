using EdgeExtensionPatcher.Core;

namespace EdgeExtensionPatcher;

public sealed class MainForm : Form
{
    private readonly EdgePatchService _service;
    private readonly string? _startupWarning;
    private readonly string? _initialPath;

    private readonly TextBox _pathBox = new();
    private readonly Button _detectButton = new();
    private readonly Button _browseButton = new();
    private readonly Label _versionValue = new();
    private readonly Label _stateValue = new();
    private readonly Label _profileValue = new();
    private readonly Label _shaValue = new();
    private readonly Label _backupValue = new();
    private readonly TextBox _rulesBox = new();
    private readonly Label _warningLabel = new();
    private readonly Label _statusLabel = new();
    private readonly Button _patchButton = new();
    private readonly Button _restoreButton = new();

    private InspectionResult? _current;
    private string? _selectedPath;
    private bool _busy;

    public MainForm(EdgePatchService service, string? startupWarning, string? initialPath = null)
    {
        _service = service;
        _startupWarning = startupWarning;
        _initialPath = initialPath;

        Text = "Edge 扩展限制补丁器";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(860, 640);
        MinimumSize = new Size(820, 600);
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildLayout();

        Shown += async (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_initialPath))
            {
                await SelectAndInspectAsync(_initialPath);
            }
            else
            {
                await AutoDetectAsync();
            }
        };
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(14),
            BackColor = SystemColors.Window,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var title = new Label
        {
            Text = "Edge 扩展限制补丁器",
            AutoSize = true,
            Font = new Font(Font.FontFamily, 15f, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 4),
        };
        var subtitle = new Label
        {
            Text = "针对本机 Microsoft Edge msedge.dll 的特征码补丁：保持开发人员模式开启、移除启动警告、允许任意签名扩展。",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(0, 0, 0, 12),
        };
        var header = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
        };
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        root.Controls.Add(header, 0, 0);

        var pathPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
        };
        pathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _pathBox.Dock = DockStyle.Fill;
        _pathBox.ReadOnly = true;
        _pathBox.PlaceholderText = "选择或自动检测 msedge.dll";
        _pathBox.Margin = new Padding(0, 4, 8, 0);

        _detectButton.Text = "自动检测当前 Edge";
        _detectButton.AutoSize = true;
        _detectButton.Height = 30;
        _detectButton.Margin = new Padding(0, 0, 6, 0);
        _detectButton.Click += async (_, _) => await AutoDetectAsync();

        _browseButton.Text = "选择 msedge.dll...";
        _browseButton.AutoSize = true;
        _browseButton.Height = 30;
        _browseButton.Margin = new Padding(0);
        _browseButton.Click += async (_, _) => await BrowseAsync();

        pathPanel.Controls.Add(_pathBox, 0, 0);
        pathPanel.Controls.Add(_detectButton, 1, 0);
        pathPanel.Controls.Add(_browseButton, 2, 0);
        root.Controls.Add(pathPanel, 0, 1);

        root.Controls.Add(BuildInfoGroup(), 0, 2);
        root.Controls.Add(BuildRulesGroup(), 0, 4);

        _warningLabel.Text = "风险提示：修补会修改已签名的 msedge.dll，并放宽扩展签名/商店信任校验。仅从可信来源安装扩展。Edge 更新后补丁会失效，需要重新适配。";
        _warningLabel.AutoSize = true;
        _warningLabel.ForeColor = Color.FromArgb(160, 70, 0);
        _warningLabel.Margin = new Padding(0, 8, 0, 8);
        root.Controls.Add(_warningLabel, 0, 3);

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 8, 0, 0),
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _statusLabel.AutoSize = true;
        _statusLabel.ForeColor = SystemColors.GrayText;
        _statusLabel.Anchor = AnchorStyles.Left;
        _statusLabel.Margin = new Padding(0, 8, 8, 0);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
        };

        _patchButton.Text = "修补并备份";
        _patchButton.AutoSize = true;
        _patchButton.MinimumSize = new Size(116, 34);
        _patchButton.Margin = new Padding(0, 0, 8, 0);
        _patchButton.Click += async (_, _) => await PatchAsync();

        _restoreButton.Text = "还原原版";
        _restoreButton.AutoSize = true;
        _restoreButton.MinimumSize = new Size(100, 34);
        _restoreButton.Margin = new Padding(0);
        _restoreButton.Click += async (_, _) => await RestoreAsync();

        buttons.Controls.Add(_patchButton);
        buttons.Controls.Add(_restoreButton);
        bottom.Controls.Add(_statusLabel, 0, 0);
        bottom.Controls.Add(buttons, 1, 0);
        root.Controls.Add(bottom, 0, 5);

        Controls.Add(root);
    }

    private GroupBox BuildInfoGroup()
    {
        var group = new GroupBox
        {
            Text = "目标信息",
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new Padding(10, 6, 10, 8),
            Margin = new Padding(0, 0, 0, 8),
        };

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 5,
            Margin = new Padding(0),
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddInfoRow(table, 0, "版本", _versionValue);
        AddInfoRow(table, 1, "状态", _stateValue);
        AddInfoRow(table, 2, "规则集", _profileValue);
        AddInfoRow(table, 3, "SHA-256", _shaValue);
        AddInfoRow(table, 4, "备份", _backupValue);
        group.Controls.Add(table);
        return group;
    }

    private static void AddInfoRow(TableLayoutPanel table, int row, string labelText, Label valueLabel)
    {
        var key = new Label
        {
            Text = labelText,
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(0, 2, 18, 2),
        };
        valueLabel.AutoSize = true;
        valueLabel.MaximumSize = new Size(700, 0);
        valueLabel.Margin = new Padding(0, 2, 0, 2);
        table.Controls.Add(key, 0, row);
        table.Controls.Add(valueLabel, 1, row);
    }

    private GroupBox BuildRulesGroup()
    {
        var group = new GroupBox
        {
            Text = "规则状态",
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 6, 10, 10),
            Margin = new Padding(0),
        };

        _rulesBox.Dock = DockStyle.Fill;
        _rulesBox.Multiline = true;
        _rulesBox.ReadOnly = true;
        _rulesBox.ScrollBars = ScrollBars.Vertical;
        _rulesBox.BackColor = SystemColors.Window;
        _rulesBox.BorderStyle = BorderStyle.None;
        _rulesBox.Font = new Font("Consolas", 9f, FontStyle.Regular, GraphicsUnit.Point);
        group.Controls.Add(_rulesBox);
        return group;
    }

    private async Task AutoDetectAsync()
    {
        if (_busy)
        {
            return;
        }

        var dll = EdgeLocator.FindInstalledDll(out var detail);
        if (dll is null)
        {
            _statusLabel.Text = detail ?? "未找到 Edge。";
            return;
        }

        await SelectAndInspectAsync(dll);
    }

    private async Task BrowseAsync()
    {
        if (_busy)
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "选择 msedge.dll",
            Filter = "msedge.dll|msedge.dll|DLL 文件 (*.dll)|*.dll|所有文件|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };

        if (!string.IsNullOrWhiteSpace(_selectedPath))
        {
            var directory = Path.GetDirectoryName(_selectedPath);
            if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory))
            {
                dialog.InitialDirectory = directory;
            }
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await SelectAndInspectAsync(dialog.FileName);
        }
    }

    private async Task SelectAndInspectAsync(string path)
    {
        _selectedPath = path;
        _pathBox.Text = path;
        _current = null;
        SetBusy(true, "正在校验 msedge.dll ...");
        try
        {
            var result = await Task.Run(() => _service.Inspect(path));
            _current = result;
        }
        catch (Exception ex)
        {
            _current = null;
            _statusLabel.Text = "读取失败。";
            MessageBox.Show(this, ex.Message, "读取失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
            UpdateUi();
        }
    }

    private async Task PatchAsync()
    {
        if (_busy || _current is null || _selectedPath is null || _current.State != PatchState.Original)
        {
            return;
        }

        var confirmation =
            $"目标：{_selectedPath}\r\n" +
            $"版本：{_current.Version}\r\n" +
            $"备份：{_service.GetBackupPath(_selectedPath)}\r\n\r\n" +
            "补丁将：\r\n" +
            "  • 强制开启开发人员模式并禁止关闭；\r\n" +
            "  • 移除“禁用开发人员模式扩展”启动弹窗；\r\n" +
            "  • 放宽商店信任与 CRX 密码学签名校验，允许安装任意签名/无效签名的扩展。\r\n\r\n" +
            "这会明显降低扩展安装的安全边界，请仅从可信来源获取扩展。\r\n\r\n" +
            "修补前将自动结束全部 msedge.exe 进程（含后台/托盘），未保存的页面内容可能丢失。是否继续？";

        if (MessageBox.Show(this, confirmation, "确认修补", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        SetBusy(true, "准备修补 ...");
        try
        {
            var progress = new Progress<string>(text => _statusLabel.Text = text);
            var result = await Task.Run(() => _service.Patch(_selectedPath, terminateEdgeProcesses: true, progress));
            _current = result.After;
            UpdateUi();

            if (result.Changed)
            {
                MessageBox.Show(
                    this,
                    $"修补完成。\r\n\r\n原版备份：\r\n{result.BackupPath}\r\n\r\n请重新启动 Microsoft Edge。",
                    "修补成功",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            else
            {
                _statusLabel.Text = "文件已经是修补状态，无需重复写入。";
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = "修补失败，未修改目标文件。";
            MessageBox.Show(this, ex.Message, "修补失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            try
            {
                _current = await Task.Run(() => _service.Inspect(_selectedPath));
            }
            catch
            {
                _current = null;
            }

            UpdateUi();
        }
        finally
        {
            SetBusy(false);
            UpdateUi();
        }
    }

    private async Task RestoreAsync()
    {
        if (_busy || _current is null || _selectedPath is null || !_current.IsBackupPresent)
        {
            return;
        }

        if (MessageBox.Show(
                this,
                $"将从以下备份还原 msedge.dll：\r\n{_current.BackupPath}\r\n\r\n还原前将自动结束全部 msedge.exe 进程（含后台/托盘），未保存的页面内容可能丢失。是否继续？",
                "确认还原",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        SetBusy(true, "准备还原 ...");
        try
        {
            var progress = new Progress<string>(text => _statusLabel.Text = text);
            var result = await Task.Run(() => _service.Restore(_selectedPath, terminateEdgeProcesses: true, progress));
            _current = result.After;
            MessageBox.Show(
                this,
                result.Changed ? "已还原为原版 msedge.dll。" : "当前文件已经是原版，无需还原。",
                "还原完成",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = "还原失败。";
            MessageBox.Show(this, ex.Message, "还原失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            try
            {
                _current = await Task.Run(() => _service.Inspect(_selectedPath));
            }
            catch
            {
                _current = null;
            }
        }
        finally
        {
            SetBusy(false);
            UpdateUi();
        }
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _busy = busy;
        if (status is not null)
        {
            _statusLabel.Text = status;
        }

        UseWaitCursor = busy;
        _detectButton.Enabled = !busy;
        _browseButton.Enabled = !busy;
        UpdateActionButtons();
    }

    private void UpdateUi()
    {
        if (_current is null)
        {
            _versionValue.Text = "—";
            _stateValue.Text = "未选择或无法读取";
            _stateValue.ForeColor = SystemColors.GrayText;
            _profileValue.Text = "—";
            _shaValue.Text = "—";
            _backupValue.Text = "—";
            _rulesBox.Text = "";
            UpdateActionButtons();
            return;
        }

        _pathBox.Text = _current.Path;
        _versionValue.Text = _current.Version;
        _stateValue.Text = _current.State switch
        {
            PatchState.Original when _current.IsTestedBuild => "原版（已实测，可修补）",
            PatchState.Original => "原版（未实测构建，特征码匹配）",
            PatchState.Patched => "已修补",
            PatchState.Damaged => "状态异常（不会修改）",
            _ => "不支持（不会修改）",
        };
        _stateValue.ForeColor = _current.State switch
        {
            PatchState.Original => Color.FromArgb(0, 110, 60),
            PatchState.Patched => Color.FromArgb(0, 90, 170),
            _ => Color.FromArgb(170, 45, 45),
        };

        _profileValue.Text = _current.Profile is null
            ? "无匹配规则集"
            : $"{_current.Profile.DisplayName}  ({_current.Profile.Id})";
        _shaValue.Text = _current.Sha256;
        _backupValue.Text = _current.IsBackupPresent
            ? _current.BackupPath
            : (_current.State == PatchState.Patched ? "未找到备份（无法自动还原）" : "尚无备份（修补时自动创建）");

        var lines = new List<string> { _current.Message };
        if (_startupWarning is not null)
        {
            lines.Add(_startupWarning);
        }

        foreach (var rule in _current.Rules)
        {
            var state = rule.State switch
            {
                RuleState.Original => "原版",
                RuleState.Patched => "已修补",
                RuleState.Missing => "未匹配",
                RuleState.Ambiguous => "多命中",
                RuleState.Invalid => "字节不符",
                RuleState.Mixed => "混合",
                _ => rule.State.ToString(),
            };
            var location = rule.Rva is null ? "" : $"  RVA 0x{rule.Rva:X8}";
            var detail = string.IsNullOrEmpty(rule.Detail) ? "" : $"  ({rule.Detail})";
            lines.Add($"[{state}] {rule.RuleId} — {rule.Title}{location}{detail}");
        }

        _rulesBox.Text = string.Join(Environment.NewLine, lines);

        var running = EdgePatchService.GetRunningEdgeProcessCount();
        _statusLabel.Text = running > 0
            ? $"检测到 {running} 个 msedge.exe 进程；修补前将自动结束全部进程。"
            : "就绪。";

        UpdateActionButtons();
    }

    private void UpdateActionButtons()
    {
        var canPatch = !_busy && _current is { State: PatchState.Original };
        var canRestore = !_busy && _current is not null &&
                         _current.State is PatchState.Patched or PatchState.Damaged &&
                         _current.IsBackupPresent;
        _patchButton.Enabled = canPatch;
        _restoreButton.Enabled = canRestore;
    }
}
