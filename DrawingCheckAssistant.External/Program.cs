using System;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Windows.Forms;
using DrawingCheckAssistant.Checks;
using DrawingCheckAssistant.Rules;
using DrawingCheckAssistant.SolidWorks;
using DrawingCheckAssistant.Ui;

namespace DrawingCheckAssistant.External
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            WriteExportStartupArguments(args);

            try
            {
                dynamic swApp = GetRunningOrCreateSolidWorks();
                var exportService = new SolidWorksExportService(swApp);
                if (TryWriteSuggestedPdfName(args, swApp))
                {
                    return;
                }

                if (TryRunBenchmarkCommand(args, swApp))
                {
                    return;
                }

                if (TryRunExportCommand(args, exportService))
                {
                    return;
                }

                var currentDrawingName = string.Empty;
                var currentPdfFileName = string.Empty;
                var lastDurationMs = 0L;
                var lastCheckedAt = DateTime.MinValue;
                var contextFactory = new DrawingContextFactory(swApp);
                Func<System.Collections.Generic.List<CheckResult>> runCheck = () =>
                {
                    var timer = Stopwatch.StartNew();
                    var rules = RuleConfigLoader.Load(RuleConfigLoader.GetDefaultRulesPath());
                    var context = contextFactory.CreateFromActiveDocument();
                    var results = new CheckEngine(rules).Run(context);
                    timer.Stop();
                    currentDrawingName = context.DrawingFileNameWithoutExtension ?? string.Empty;
                    currentPdfFileName = BuildPdfExportBaseName(context);
                    lastDurationMs = timer.ElapsedMilliseconds;
                    lastCheckedAt = DateTime.Now;
                    WriteLastCheckResults(context, results);
                    return results;
                };

                Application.Run(new CheckResultsForm(
                    new CheckResult[0],
                    runCheck,
                    true,
                    () => currentDrawingName,
                    () => currentPdfFileName,
                    () => lastDurationMs,
                    () => lastCheckedAt,
                    exportService.ExportActiveDrawingToPdf,
                    exportService.ExportReferencedModelToStep));
            }
            catch (COMException ex)
            {
                if (args != null && args.Length > 0)
                {
                    WriteLastExportResult(
                        args[0],
                        args.Length > 1 ? args[1] : string.Empty,
                        "Failed",
                        ex + Environment.NewLine + _lastComDetails);
                    return;
                }

                MessageBox.Show(
                    "SOLIDWORKS COM operation failed.\n\n" +
                    "Please check:\n" +
                    "1. SOLIDWORKS is fully started.\n" +
                    "2. A drawing (.slddrw) is open.\n" +
                    "3. SOLIDWORKS and this checker are running with the same privilege level.\n\n" +
                    "If SOLIDWORKS was started as Administrator, run this checker as Administrator too.\n\n" +
                    "Error:\n" + ex.Message + "\n\n" +
                    "Connect details:\n" + _lastComDetails,
                    "Drawing Check Assistant",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                if (args != null && args.Length > 0)
                {
                    WriteLastExportResult(
                        args[0],
                        args.Length > 1 ? args[1] : string.Empty,
                        "Failed",
                        ex.ToString());
                    return;
                }

                MessageBox.Show(
                    ex.ToString(),
                    "Drawing Check Assistant",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private static bool TryRunBenchmarkCommand(string[] args, object swApp)
        {
            if (args == null ||
                args.Length != 1 ||
                !string.Equals(args[0], "--benchmark-check", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "last-performance-results.txt");
            try
            {
                var rules = RuleConfigLoader.Load(RuleConfigLoader.GetDefaultRulesPath());
                var factory = new DrawingContextFactory(swApp);
                var builder = new StringBuilder();
                string firstSignature = null;
                for (var index = 1; index <= 3; index++)
                {
                    var timer = Stopwatch.StartNew();
                    var context = factory.CreateFromActiveDocument();
                    var results = new CheckEngine(rules).Run(context);
                    timer.Stop();
                    var signature = string.Join(
                        "\n",
                        results.Select(result =>
                            result.Id + "|" + result.Severity + "|" + result.Title + "|" + result.Message));
                    if (firstSignature == null)
                    {
                        firstSignature = signature;
                    }

                    builder.AppendLine("Run" + index + "Ms = " + timer.ElapsedMilliseconds);
                    builder.AppendLine("Run" + index + "ResultCount = " + results.Count);
                    builder.AppendLine("Run" + index + "MatchesFirst = " +
                                       string.Equals(firstSignature, signature, StringComparison.Ordinal));
                }

                File.WriteAllText(path, builder.ToString(), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                File.WriteAllText(path, ex.ToString(), Encoding.UTF8);
            }

            return true;
        }

        private static bool TryWriteSuggestedPdfName(string[] args, object swApp)
        {
            if (args == null ||
                args.Length != 1 ||
                !string.Equals(args[0], "--suggest-pdf-name", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "last-pdf-name.txt");
            try
            {
                var context = new DrawingContextFactory(swApp).CreateFromActiveDocument();
                File.WriteAllText(path, BuildPdfExportBaseName(context) + ".pdf", Encoding.UTF8);
            }
            catch (Exception ex)
            {
                File.WriteAllText(path, ex.ToString(), Encoding.UTF8);
            }

            return true;
        }

        private static void WriteExportStartupArguments(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return;
            }

            try
            {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "last-export-startup.txt");
                File.WriteAllLines(path, args, Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static bool TryRunExportCommand(string[] args, SolidWorksExportService exportService)
        {
            if (args == null || args.Length != 2)
            {
                return false;
            }

            Action<string> export;
            if (string.Equals(args[0], "--export-pdf", StringComparison.OrdinalIgnoreCase))
            {
                export = exportService.ExportActiveDrawingToPdf;
            }
            else if (string.Equals(args[0], "--export-step", StringComparison.OrdinalIgnoreCase))
            {
                export = exportService.ExportReferencedModelToStep;
            }
            else
            {
                return false;
            }

            exportService.DiagnosticSink = message =>
                WriteLastExportResult(args[0], args[1], "Running", message);
            try
            {
                export(args[1]);
                WriteLastExportResult(args[0], args[1], "Success", string.Empty);
            }
            catch (Exception ex)
            {
                WriteLastExportResult(args[0], args[1], "Failed", ex.ToString());
            }

            return true;
        }

        private static void WriteLastExportResult(string command, string outputPath, string status, string details)
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "last-export-results.txt");
            var builder = new StringBuilder();
            builder.AppendLine("Command = " + command);
            builder.AppendLine("Output = " + outputPath);
            builder.AppendLine("Status = " + status);
            builder.AppendLine("Time = " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            if (!string.IsNullOrWhiteSpace(details))
            {
                builder.AppendLine();
                builder.AppendLine(details);
            }

            File.WriteAllText(path, builder.ToString(), Encoding.UTF8);
        }

        private static dynamic GetRunningOrCreateSolidWorks()
        {
            var progIds = new[]
            {
                "SldWorks.Application.30",
                "SldWorks.Application",
                "SldWorks.Application.31",
                "SldWorks.Application.32",
                "SldWorks.Application.29",
                "SldWorks.Application.28"
            };

            var errors = new StringBuilder();
            foreach (var progId in progIds)
            {
                try
                {
                    return Marshal.GetActiveObject(progId);
                }
                catch (COMException ex)
                {
                    errors.AppendLine(progId + ": " + ex.Message);
                }
            }

            foreach (var progId in progIds)
            {
                try
                {
                    var type = Type.GetTypeFromProgID(progId);
                    if (type == null)
                    {
                        continue;
                    }

                    dynamic instance = Activator.CreateInstance(type);
                    instance.Visible = true;
                    return instance;
                }
                catch (Exception ex)
                {
                    errors.AppendLine("Create " + progId + ": " + ex.Message);
                }
            }

            _lastComDetails = errors.ToString();
            throw new COMException(_lastComDetails);
        }

        private static void WriteLastCheckResults(DrawingContext context, System.Collections.Generic.IEnumerable<CheckResult> results)
        {
            try
            {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "last-check-results.txt");
                var builder = new StringBuilder();
                builder.AppendLine("Drawing = " + (context.DrawingFileNameWithoutExtension ?? string.Empty));
                builder.AppendLine("CheckedAt = " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                builder.AppendLine();
                foreach (var result in results ?? Enumerable.Empty<CheckResult>())
                {
                    builder.AppendLine(
                        result.Id + " | " + result.Severity + " | " +
                        result.Title + " | " + result.Message + " | " + result.Location);
                }

                File.WriteAllText(path, builder.ToString(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        internal static string BuildPdfExportBaseName(DrawingContext context)
        {
            if (context == null)
            {
                return string.Empty;
            }

            var baseName = context.DrawingFileNameWithoutExtension ?? string.Empty;
            var version = FindVersion(context);
            if (string.IsNullOrWhiteSpace(version))
            {
                return baseName;
            }

            var parts = System.Text.RegularExpressions.Regex.Match(
                baseName.Trim(),
                @"^(?<number>\S+)\s+(?<name>.+)$");
            if (!parts.Success)
            {
                return baseName.IndexOf(version, StringComparison.OrdinalIgnoreCase) >= 0
                    ? baseName
                    : baseName.TrimEnd() + "-" + version;
            }

            var drawingNumber = parts.Groups["number"].Value;
            var drawingName = parts.Groups["name"].Value;
            drawingName = System.Text.RegularExpressions.Regex.Replace(
                drawingName,
                @"(?:[\s_-]+)V\s*\d+(?:[._-]\d+)*$",
                string.Empty,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();

            if (drawingNumber.IndexOf(version, StringComparison.OrdinalIgnoreCase) < 0)
            {
                drawingNumber = drawingNumber.TrimEnd('-') + "-" + version;
            }

            return drawingNumber + "  " + drawingName;
        }

        private static string FindVersion(DrawingContext context)
        {
            var candidates = new System.Collections.Generic.List<string>
            {
                context.DrawingFileNameWithoutExtension,
                context.ReferencedModelFileNameWithoutExtension
            };
            candidates.AddRange((context.DrawingProperties ?? new System.Collections.Generic.Dictionary<string, string>()).Values);
            candidates.AddRange((context.ModelProperties ?? new System.Collections.Generic.Dictionary<string, string>()).Values);
            candidates.AddRange(context.NoteTexts ?? new System.Collections.Generic.List<string>());

            foreach (var candidate in candidates)
            {
                var match = System.Text.RegularExpressions.Regex.Match(
                    candidate ?? string.Empty,
                    @"(?<![A-Za-z0-9])V\s*(?<number>\d+(?:[._-]\d+)*)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    return "V" + match.Groups["number"].Value.Replace("_", ".").Replace("-", ".");
                }
            }

            return string.Empty;
        }

        private static string _lastComDetails = string.Empty;
    }
}
