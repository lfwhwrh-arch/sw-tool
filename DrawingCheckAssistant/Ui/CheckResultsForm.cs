using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using DrawingCheckAssistant.Checks;

namespace DrawingCheckAssistant.Ui
{
    public sealed class CheckResultsForm : Form
    {
        public const string ApplicationTitle = "图纸发布检查助手 V1.2";

        private static readonly Color PageBackground = Color.FromArgb(245, 247, 250);
        private static readonly Color SidebarBackground = Color.FromArgb(249, 250, 251);
        private static readonly Color BorderColor = Color.FromArgb(226, 232, 240);
        private static readonly Color TextColor = Color.FromArgb(31, 41, 55);
        private static readonly Color MutedTextColor = Color.FromArgb(100, 116, 139);
        private static readonly Color PrimaryColor = Color.FromArgb(25, 118, 210);
        private static readonly Color ErrorColor = Color.FromArgb(217, 45, 32);
        private static readonly Color WarningColor = Color.FromArgb(247, 144, 9);
        private static readonly Color SuccessColor = Color.FromArgb(18, 183, 106);

        private readonly Func<List<CheckResult>> _refreshResults;
        private readonly Func<string> _drawingNameProvider;
        private readonly Func<string> _pdfFileNameProvider;
        private readonly Func<long> _durationProvider;
        private readonly Func<DateTime> _checkedAtProvider;
        private readonly Action<string> _exportPdf;
        private readonly Action<string> _exportStep;
        private readonly bool _autoRefresh;
        private readonly Label _drawingLabel;
        private readonly Label _checkedAtLabel;
        private readonly Label _statusLabel;
        private readonly Label _durationLabel;
        private readonly Button _refreshButton;
        private readonly Button _exportPdfButton;
        private readonly Button _exportStepButton;
        private readonly FlowLayoutPanel _resultsPanel;
        private readonly Dictionary<string, Button> _filterButtons;
        private readonly Dictionary<string, Label> _statValues;
        private List<CheckResult> _results;
        private string _activeFilter = "all";

        public CheckResultsForm(IEnumerable<CheckResult> results)
            : this(results, null, false, null, null, null, null, null, null)
        {
        }

        public CheckResultsForm(IEnumerable<CheckResult> results, Func<List<CheckResult>> refreshResults)
            : this(results, refreshResults, false, null, null, null, null, null, null)
        {
        }

        public CheckResultsForm(
            IEnumerable<CheckResult> results,
            Func<List<CheckResult>> refreshResults,
            bool autoRefresh)
            : this(results, refreshResults, autoRefresh, null, null, null, null, null, null)
        {
        }

        public CheckResultsForm(
            IEnumerable<CheckResult> results,
            Func<List<CheckResult>> refreshResults,
            bool autoRefresh,
            Func<string> drawingNameProvider,
            Func<long> durationProvider,
            Func<DateTime> checkedAtProvider,
            Action<string> exportPdf,
            Action<string> exportStep)
            : this(
                results,
                refreshResults,
                autoRefresh,
                drawingNameProvider,
                null,
                durationProvider,
                checkedAtProvider,
                exportPdf,
                exportStep)
        {
        }

        public CheckResultsForm(
            IEnumerable<CheckResult> results,
            Func<List<CheckResult>> refreshResults,
            bool autoRefresh,
            Func<string> drawingNameProvider,
            Func<string> pdfFileNameProvider,
            Func<long> durationProvider,
            Func<DateTime> checkedAtProvider,
            Action<string> exportPdf,
            Action<string> exportStep)
        {
            _results = results == null ? new List<CheckResult>() : results.ToList();
            _refreshResults = refreshResults;
            _autoRefresh = autoRefresh;
            _drawingNameProvider = drawingNameProvider;
            _pdfFileNameProvider = pdfFileNameProvider;
            _durationProvider = durationProvider;
            _checkedAtProvider = checkedAtProvider;
            _exportPdf = exportPdf;
            _exportStep = exportStep;
            _filterButtons = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
            _statValues = new Dictionary<string, Label>(StringComparer.OrdinalIgnoreCase);

            Text = ApplicationTitle;
            Width = 1180;
            Height = 760;
            MinimumSize = new Size(980, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = PageBackground;
            Font = new Font("Microsoft YaHei UI", 9F);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = PageBackground,
                ColumnCount = 2,
                RowCount = 3,
                Padding = new Padding(0),
                Margin = new Padding(0)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 92F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));

            var header = CreateHeader(
                out _drawingLabel,
                out _checkedAtLabel,
                out _refreshButton,
                out _exportPdfButton,
                out _exportStepButton);
            root.Controls.Add(header, 0, 0);
            root.SetColumnSpan(header, 2);

            var sidebar = CreateSidebar();
            root.Controls.Add(sidebar, 0, 1);

            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = PageBackground,
                Padding = new Padding(20, 16, 20, 12),
                ColumnCount = 1,
                RowCount = 2
            };
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 94F));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            content.Controls.Add(CreateStatistics(), 0, 0);

            _resultsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = PageBackground,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(0, 2, 8, 8)
            };
            _resultsPanel.SizeChanged += ResultsPanelSizeChanged;
            content.Controls.Add(_resultsPanel, 0, 1);
            root.Controls.Add(content, 1, 1);

            var footer = CreateFooter(out _statusLabel, out _durationLabel);
            root.Controls.Add(footer, 0, 2);
            root.SetColumnSpan(footer, 2);

            Controls.Add(root);
            Load += CheckResultsFormLoad;
        }

        private Panel CreateHeader(
            out Label drawingLabel,
            out Label checkedAtLabel,
            out Button refreshButton,
            out Button exportPdfButton,
            out Button exportStepButton)
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(24, 16, 24, 14)
            };
            panel.Paint += DrawBottomBorder;

            var title = new Label
            {
                AutoSize = true,
                Text = ApplicationTitle,
                Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold),
                ForeColor = TextColor,
                Location = new Point(24, 15)
            };
            panel.Controls.Add(title);

            drawingLabel = new Label
            {
                AutoEllipsis = true,
                Text = "当前图纸：等待检查",
                Font = new Font("Microsoft YaHei UI", 9.5F),
                ForeColor = MutedTextColor,
                Location = new Point(26, 56),
                Size = new Size(650, 24)
            };
            panel.Controls.Add(drawingLabel);

            checkedAtLabel = new Label
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                TextAlign = ContentAlignment.MiddleRight,
                Text = "尚未检查",
                ForeColor = MutedTextColor,
                Location = new Point(780, 17),
                Size = new Size(220, 26)
            };
            panel.Controls.Add(checkedAtLabel);

            refreshButton = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Text = "重新检查",
                FlatStyle = FlatStyle.Flat,
                BackColor = PrimaryColor,
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold),
                Size = new Size(126, 40),
                Location = new Point(1016, 25),
                Cursor = Cursors.Hand,
                Enabled = _refreshResults != null
            };
            refreshButton.FlatAppearance.BorderSize = 0;
            refreshButton.Click += RefreshButtonClick;
            panel.Controls.Add(refreshButton);

            exportStepButton = CreateExportButton("导出 STEP", _exportStep != null);
            exportStepButton.Click += ExportStepButtonClick;
            panel.Controls.Add(exportStepButton);

            exportPdfButton = CreateExportButton("导出 PDF", _exportPdf != null);
            exportPdfButton.Click += ExportPdfButtonClick;
            panel.Controls.Add(exportPdfButton);

            var localRefreshButton = refreshButton;
            var localExportPdfButton = exportPdfButton;
            var localExportStepButton = exportStepButton;
            var localCheckedAtLabel = checkedAtLabel;
            panel.Resize += (sender, args) =>
            {
                localRefreshButton.Left = panel.ClientSize.Width - localRefreshButton.Width - 24;
                localExportStepButton.Left = localRefreshButton.Left - localExportStepButton.Width - 10;
                localExportPdfButton.Left = localExportStepButton.Left - localExportPdfButton.Width - 10;
                localCheckedAtLabel.Left = localExportPdfButton.Left - localCheckedAtLabel.Width - 16;
            };
            return panel;
        }

        private static Button CreateExportButton(string text, bool enabled)
        {
            var button = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = PrimaryColor,
                Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold),
                Size = new Size(112, 40),
                Location = new Point(0, 25),
                Cursor = Cursors.Hand,
                Enabled = enabled
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(144, 202, 249);
            button.FlatAppearance.BorderSize = 1;
            return button;
        }

        private Panel CreateSidebar()
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = SidebarBackground,
                Padding = new Padding(14, 18, 14, 12)
            };
            panel.Paint += (sender, args) =>
            {
                using (var pen = new Pen(BorderColor))
                {
                    args.Graphics.DrawLine(pen, panel.Width - 1, 0, panel.Width - 1, panel.Height);
                }
            };

            var layout = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = SidebarBackground,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false
            };
            layout.Controls.Add(CreateSidebarCaption("检查结果"));
            layout.Controls.Add(CreateFilterButton("all", "全部"));
            layout.Controls.Add(CreateFilterButton("error", "错误"));
            layout.Controls.Add(CreateFilterButton("warning", "警告"));
            layout.Controls.Add(CreateFilterButton("pass", "通过"));
            layout.Controls.Add(CreateSpacer(12));
            layout.Controls.Add(CreateSidebarCaption("检查分类"));
            layout.Controls.Add(CreateFilterButton("basic", "基本信息"));
            layout.Controls.Add(CreateFilterButton("dimension", "尺寸标注"));
            layout.Controls.Add(CreateFilterButton("technical", "技术要求"));
            layout.Controls.Add(CreateFilterButton("release", "发布检查"));
            panel.Controls.Add(layout);
            return panel;
        }

        private Control CreateStatistics()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = PageBackground,
                Margin = new Padding(0)
            };
            for (var index = 0; index < 4; index++)
            {
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            }

            layout.Controls.Add(CreateStatCard("error", "错误", ErrorColor), 0, 0);
            layout.Controls.Add(CreateStatCard("warning", "警告", WarningColor), 1, 0);
            layout.Controls.Add(CreateStatCard("pass", "通过", SuccessColor), 2, 0);
            layout.Controls.Add(CreateStatCard("duration", "检查耗时", PrimaryColor), 3, 0);
            return layout;
        }

        private Panel CreateStatCard(string key, string caption, Color color)
        {
            var card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Margin = new Padding(0, 0, 12, 14),
                Padding = new Padding(16, 12, 16, 8)
            };
            card.Paint += DrawCardBorder;
            var dot = new Panel
            {
                BackColor = color,
                Size = new Size(5, 42),
                Location = new Point(0, 17)
            };
            card.Controls.Add(dot);
            var value = new Label
            {
                AutoSize = true,
                Text = key == "duration" ? "--" : "0",
                Font = new Font("Microsoft YaHei UI", 18F, FontStyle.Bold),
                ForeColor = TextColor,
                Location = new Point(18, 9)
            };
            var label = new Label
            {
                AutoSize = true,
                Text = caption,
                ForeColor = MutedTextColor,
                Location = new Point(20, 52)
            };
            card.Controls.Add(value);
            card.Controls.Add(label);
            _statValues[key] = value;
            return card;
        }

        private Panel CreateFooter(out Label statusLabel, out Label durationLabel)
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White
            };
            panel.Paint += (sender, args) =>
            {
                using (var pen = new Pen(BorderColor))
                {
                    args.Graphics.DrawLine(pen, 0, 0, panel.Width, 0);
                }
            };
            statusLabel = new Label
            {
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                ForeColor = MutedTextColor,
                Location = new Point(22, 13),
                Text = "等待检查"
            };
            durationLabel = new Label
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = MutedTextColor,
                Location = new Point(760, 9),
                Size = new Size(390, 25),
                Text = "规则：drawing-check-rules.json"
            };
            var localDurationLabel = durationLabel;
            panel.Resize += (sender, args) =>
            {
                localDurationLabel.Left = panel.ClientSize.Width - localDurationLabel.Width - 20;
            };
            panel.Controls.Add(statusLabel);
            panel.Controls.Add(durationLabel);
            return panel;
        }

        private Label CreateSidebarCaption(string text)
        {
            return new Label
            {
                Text = text,
                ForeColor = MutedTextColor,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold),
                Size = new Size(158, 28),
                Padding = new Padding(10, 8, 0, 0),
                Margin = new Padding(0, 0, 0, 4)
            };
        }

        private Button CreateFilterButton(string key, string text)
        {
            var button = new Button
            {
                Text = text,
                TextAlign = ContentAlignment.MiddleLeft,
                FlatStyle = FlatStyle.Flat,
                BackColor = key == "all" ? Color.FromArgb(229, 239, 250) : SidebarBackground,
                ForeColor = key == "all" ? PrimaryColor : TextColor,
                Font = new Font("Microsoft YaHei UI", 9.5F, key == "all" ? FontStyle.Bold : FontStyle.Regular),
                Size = new Size(158, 40),
                Padding = new Padding(12, 0, 0, 0),
                Margin = new Padding(0, 1, 0, 1),
                Cursor = Cursors.Hand,
                Tag = key
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += FilterButtonClick;
            _filterButtons[key] = button;
            return button;
        }

        private static Control CreateSpacer(int height)
        {
            return new Panel { Size = new Size(158, height), Margin = new Padding(0) };
        }

        private void CheckResultsFormLoad(object sender, EventArgs e)
        {
            BindResults();
            if (_autoRefresh && _refreshResults != null)
            {
                StartRefresh();
            }
        }

        private void BindResults()
        {
            var displayResults = BuildDisplayResults();
            var filtered = displayResults.Where(MatchesActiveFilter).ToList();
            var errors = _results.Count(item => item.Severity == Severity.Error);
            var warnings = _results.Count(item => item.Severity == Severity.Warning);
            var passed = displayResults.Count(item => item.Severity == Severity.Info);

            _statValues["error"].Text = errors.ToString();
            _statValues["warning"].Text = warnings.ToString();
            _statValues["pass"].Text = passed.ToString();
            var duration = _durationProvider == null ? 0 : Math.Max(0, _durationProvider());
            _statValues["duration"].Text = duration > 0 ? (duration / 1000.0).ToString("0.0") + "s" : "--";

            var drawingName = _drawingNameProvider == null ? string.Empty : _drawingNameProvider();
            _drawingLabel.Text = "当前图纸：" + (string.IsNullOrWhiteSpace(drawingName) ? "等待检查" : drawingName);
            var checkedAt = _checkedAtProvider == null ? DateTime.MinValue : _checkedAtProvider();
            _checkedAtLabel.Text = checkedAt == DateTime.MinValue
                ? "尚未检查"
                : "最后检查 " + checkedAt.ToString("yyyy-MM-dd HH:mm:ss");

            if (errors > 0)
            {
                _statusLabel.Text = "●  存在红色问题，当前不可发布";
                _statusLabel.ForeColor = ErrorColor;
            }
            else if (warnings > 0)
            {
                _statusLabel.Text = "●  检查通过，但仍有黄色提醒";
                _statusLabel.ForeColor = WarningColor;
            }
            else
            {
                _statusLabel.Text = "●  全部检查通过，可以发布";
                _statusLabel.ForeColor = SuccessColor;
            }

            _durationLabel.Text = (duration > 0 ? "检查耗时 " + (duration / 1000.0).ToString("0.0") + "s  ·  " : string.Empty) +
                                  "规则：drawing-check-rules.json";

            UpdateFilterLabels(errors, warnings, passed);
            _resultsPanel.SuspendLayout();
            _resultsPanel.Controls.Clear();
            if (filtered.Count == 0)
            {
                _resultsPanel.Controls.Add(CreateEmptyState());
            }
            else
            {
                foreach (var result in filtered.OrderByDescending(item => item.Severity).ThenBy(item => item.Id))
                {
                    _resultsPanel.Controls.Add(CreateResultCard(result));
                }
            }
            _resultsPanel.ResumeLayout();
            ResizeResultCards();
        }

        private List<CheckResult> BuildDisplayResults()
        {
            var result = new List<CheckResult>(_results);
            var problemIds = new HashSet<string>(_results.Select(item => item.Id), StringComparer.OrdinalIgnoreCase);
            foreach (var definition in CheckDefinitions)
            {
                if (!problemIds.Contains(definition.Key))
                {
                    result.Add(new CheckResult(
                        definition.Key,
                        Severity.Info,
                        definition.Value,
                        "该项目检查通过。",
                        GetCategoryLabel(definition.Key)));
                }
            }

            return result;
        }

        private bool MatchesActiveFilter(CheckResult result)
        {
            if (_activeFilter == "all") return true;
            if (_activeFilter == "error") return result.Severity == Severity.Error;
            if (_activeFilter == "warning") return result.Severity == Severity.Warning;
            if (_activeFilter == "pass") return result.Severity == Severity.Info;
            return string.Equals(GetCategoryKey(result.Id), _activeFilter, StringComparison.OrdinalIgnoreCase);
        }

        private Control CreateResultCard(CheckResult result)
        {
            var color = GetSeverityColor(result.Severity);
            var card = new Panel
            {
                BackColor = Color.White,
                Height = result.Severity == Severity.Info ? 74 : 116,
                Width = Math.Max(500, _resultsPanel.ClientSize.Width - 30),
                Margin = new Padding(0, 0, 0, 12),
                Padding = new Padding(22, 12, 18, 10)
            };
            card.Paint += (sender, args) =>
            {
                DrawCardBorder(sender, args);
                using (var brush = new SolidBrush(color))
                {
                    args.Graphics.FillRectangle(brush, 0, 0, 5, card.Height);
                }
            };

            var badge = new Label
            {
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = GetSeverityText(result.Severity),
                ForeColor = color,
                BackColor = Lighten(color),
                Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold),
                Location = new Point(22, 14),
                Size = new Size(48, 24)
            };
            card.Controls.Add(badge);

            var id = new Label
            {
                AutoSize = true,
                Text = result.Id,
                ForeColor = MutedTextColor,
                Location = new Point(82, 18)
            };
            card.Controls.Add(id);

            var title = new Label
            {
                AutoEllipsis = true,
                Text = result.Title,
                Font = new Font("Microsoft YaHei UI", 10.5F, FontStyle.Bold),
                ForeColor = TextColor,
                Location = new Point(145, 14),
                Size = new Size(Math.Max(260, card.Width - 300), 28)
            };
            card.Controls.Add(title);

            var category = new Label
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                TextAlign = ContentAlignment.MiddleRight,
                Text = GetCategoryLabel(result.Id),
                ForeColor = MutedTextColor,
                Location = new Point(card.Width - 150, 16),
                Size = new Size(125, 24)
            };
            card.Controls.Add(category);

            var message = new Label
            {
                AutoEllipsis = true,
                Text = result.Message,
                ForeColor = result.Severity == Severity.Info ? MutedTextColor : TextColor,
                Location = new Point(23, 53),
                Size = new Size(Math.Max(420, card.Width - 48), result.Severity == Severity.Info ? 24 : 48)
            };
            card.Controls.Add(message);

            card.Resize += (sender, args) =>
            {
                title.Width = Math.Max(260, card.Width - 310);
                category.Left = card.Width - category.Width - 22;
                message.Width = Math.Max(420, card.Width - 48);
            };
            return card;
        }

        private Control CreateEmptyState()
        {
            return new Label
            {
                Text = "当前筛选条件下没有检查项",
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = MutedTextColor,
                BackColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 10F),
                Size = new Size(Math.Max(500, _resultsPanel.ClientSize.Width - 30), 120),
                Margin = new Padding(0, 0, 0, 12)
            };
        }

        private void RefreshButtonClick(object sender, EventArgs e)
        {
            if (_refreshResults != null)
            {
                StartRefresh();
            }
        }

        private void ExportPdfButtonClick(object sender, EventArgs e)
        {
            SelectExportPathAndRun(
                "PDF 文件 (*.pdf)|*.pdf",
                ".pdf",
                "PDF",
                _exportPdf,
                _exportPdfButton,
                _pdfFileNameProvider);
        }

        private void ExportStepButtonClick(object sender, EventArgs e)
        {
            SelectExportPathAndRun(
                "STEP 文件 (*.step)|*.step|STP 文件 (*.stp)|*.stp",
                ".step",
                "STEP",
                _exportStep,
                _exportStepButton,
                _drawingNameProvider);
        }

        private void SelectExportPathAndRun(
            string filter,
            string defaultExtension,
            string formatName,
            Action<string> exportAction,
            Button sourceButton,
            Func<string> fileNameProvider)
        {
            if (exportAction == null)
            {
                return;
            }

            using (var dialog = new SaveFileDialog())
            {
                dialog.Filter = filter;
                dialog.DefaultExt = defaultExtension.TrimStart('.');
                dialog.AddExtension = true;
                dialog.OverwritePrompt = true;
                dialog.FileName = GetSafeExportFileName(fileNameProvider) + defaultExtension;
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                StartExport(formatName, dialog.FileName, exportAction, sourceButton);
            }
        }

        private void StartExport(string formatName, string outputPath, Action<string> exportAction, Button sourceButton)
        {
            SetExportButtonsEnabled(false);
            sourceButton.Text = "导出中...";
            _statusLabel.Text = "正在通过 SolidWorks 导出 " + formatName;
            _statusLabel.ForeColor = PrimaryColor;

            var thread = new Thread(() =>
            {
                try
                {
                    exportAction(outputPath);
                    BeginInvoke(new Action(() =>
                    {
                        MessageBox.Show(
                            this,
                            formatName + " 已导出：\n" + outputPath,
                            "导出完成",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                        BindResults();
                        RestoreExportButtons();
                    }));
                }
                catch (Exception ex)
                {
                    BeginInvoke(new Action(() =>
                    {
                        MessageBox.Show(
                            this,
                            ex.Message,
                            formatName + " 导出失败",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        BindResults();
                        RestoreExportButtons();
                    }));
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        private string GetSafeExportFileName(Func<string> fileNameProvider)
        {
            var name = fileNameProvider == null ? string.Empty : fileNameProvider();
            if (string.IsNullOrWhiteSpace(name))
            {
                name = "SolidWorks导出";
            }

            foreach (var invalidCharacter in System.IO.Path.GetInvalidFileNameChars())
            {
                name = name.Replace(invalidCharacter, '_');
            }

            return name;
        }

        private void SetExportButtonsEnabled(bool enabled)
        {
            _exportPdfButton.Enabled = enabled && _exportPdf != null;
            _exportStepButton.Enabled = enabled && _exportStep != null;
        }

        private void RestoreExportButtons()
        {
            _exportPdfButton.Text = "导出 PDF";
            _exportStepButton.Text = "导出 STEP";
            SetExportButtonsEnabled(true);
        }

        private void StartRefresh()
        {
            _refreshButton.Enabled = false;
            _refreshButton.Text = "检查中...";
            _statusLabel.Text = "●  正在读取 SolidWorks 图纸";
            _statusLabel.ForeColor = PrimaryColor;

            var thread = new Thread(() =>
            {
                try
                {
                    var refreshed = _refreshResults();
                    BeginInvoke(new Action(() =>
                    {
                        _results = refreshed ?? new List<CheckResult>();
                        BindResults();
                        SetIdleState();
                    }));
                }
                catch (Exception ex)
                {
                    BeginInvoke(new Action(() =>
                    {
                        MessageBox.Show(this, ex.Message, ApplicationTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        SetIdleState();
                    }));
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        private void SetIdleState()
        {
            _refreshButton.Enabled = _refreshResults != null;
            _refreshButton.Text = "重新检查";
        }

        private void FilterButtonClick(object sender, EventArgs e)
        {
            var button = sender as Button;
            if (button == null)
            {
                return;
            }

            _activeFilter = Convert.ToString(button.Tag);
            foreach (var item in _filterButtons)
            {
                var selected = string.Equals(item.Key, _activeFilter, StringComparison.OrdinalIgnoreCase);
                item.Value.BackColor = selected ? Color.FromArgb(229, 239, 250) : SidebarBackground;
                item.Value.ForeColor = selected ? PrimaryColor : TextColor;
                item.Value.Font = new Font("Microsoft YaHei UI", 9.5F, selected ? FontStyle.Bold : FontStyle.Regular);
            }
            BindResults();
        }

        private void UpdateFilterLabels(int errors, int warnings, int passed)
        {
            _filterButtons["all"].Text = "全部    " + (errors + warnings + passed);
            _filterButtons["error"].Text = "错误    " + errors;
            _filterButtons["warning"].Text = "警告    " + warnings;
            _filterButtons["pass"].Text = "通过    " + passed;
        }

        private void ResultsPanelSizeChanged(object sender, EventArgs e)
        {
            ResizeResultCards();
        }

        private void ResizeResultCards()
        {
            var width = Math.Max(500, _resultsPanel.ClientSize.Width - 30);
            foreach (Control control in _resultsPanel.Controls)
            {
                control.Width = width;
            }
        }

        private static string GetSeverityText(Severity severity)
        {
            if (severity == Severity.Error) return "错误";
            if (severity == Severity.Warning) return "警告";
            return "通过";
        }

        private static Color GetSeverityColor(Severity severity)
        {
            if (severity == Severity.Error) return ErrorColor;
            if (severity == Severity.Warning) return WarningColor;
            return SuccessColor;
        }

        private static Color Lighten(Color color)
        {
            return Color.FromArgb(
                255,
                240 + color.R / 16,
                240 + color.G / 16,
                240 + color.B / 16);
        }

        private static string GetCategoryKey(string id)
        {
            if (id == CheckIds.NameModelMatchesFileName ||
                id == CheckIds.MaterialPresentAndAllowed ||
                id == CheckIds.WeightMatchesModel)
            {
                return "basic";
            }
            if (id == CheckIds.OverallDimensionsPresent ||
                id == CheckIds.HoleEdgeDistancePresent ||
                id == CheckIds.FeatureDimensionsPresent ||
                id == CheckIds.DanglingAnnotations)
            {
                return "dimension";
            }
            if (id == CheckIds.TechnicalRequirementsComplete ||
                id == CheckIds.SurfaceTreatmentMatchesMaterial)
            {
                return "technical";
            }
            return "release";
        }

        private static string GetCategoryLabel(string id)
        {
            var key = GetCategoryKey(id);
            if (key == "basic") return "基本信息";
            if (key == "dimension") return "尺寸标注";
            if (key == "technical") return "技术要求";
            return "发布检查";
        }

        private static void DrawBottomBorder(object sender, PaintEventArgs e)
        {
            var control = sender as Control;
            if (control == null) return;
            using (var pen = new Pen(BorderColor))
            {
                e.Graphics.DrawLine(pen, 0, control.Height - 1, control.Width, control.Height - 1);
            }
        }

        private static void DrawCardBorder(object sender, PaintEventArgs e)
        {
            var control = sender as Control;
            if (control == null) return;
            using (var pen = new Pen(BorderColor))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, control.Width - 1, control.Height - 1);
            }
        }

        private static readonly Dictionary<string, string> CheckDefinitions =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { CheckIds.NameModelMatchesFileName, "文件名与图纸属性" },
                { CheckIds.MaterialPresentAndAllowed, "材质规范" },
                { CheckIds.WeightMatchesModel, "重量与模型一致性" },
                { CheckIds.IsometricViewRendered, "轴测图显示" },
                { CheckIds.TechnicalRequirementsComplete, "技术要求完整性" },
                { CheckIds.SurfaceTreatmentMatchesMaterial, "表面处理合理性" },
                { CheckIds.OverallDimensionsPresent, "外形尺寸" },
                { CheckIds.HoleEdgeDistancePresent, "孔定位尺寸" },
                { CheckIds.FeatureDimensionsPresent, "特征尺寸" },
                { CheckIds.DanglingAnnotations, "悬空标注" }
            };
    }
}
