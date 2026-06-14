using System;
using System.IO;

namespace DrawingCheckAssistant.SolidWorks
{
    public sealed class SolidWorksExportService
    {
        private const int SwDocPart = 1;
        private const int SwDocAssembly = 2;
        private const int SwDocDrawing = 3;
        private const int SwOpenDocOptionsSilent = 1;
        private const int SwSaveAsCurrentVersion = 0;
        private const int SwSaveAsOptionsSilent = 1;

        private readonly object _swApp;
        public Action<string> DiagnosticSink { get; set; }

        public SolidWorksExportService(object swApp)
        {
            if (swApp == null)
            {
                throw new ArgumentNullException("swApp");
            }

            _swApp = swApp;
        }

        public void ExportActiveDrawingToPdf(string outputPath)
        {
            WriteDiagnostic("读取当前工程图");
            var drawing = GetActiveDrawing();
            WriteDiagnostic("调用 SolidWorks 保存 PDF");
            SaveDocument(drawing, NormalizeExtension(outputPath, ".pdf"), "PDF");
            WriteDiagnostic("PDF 保存完成");
        }

        public void ExportReferencedModelToStep(string outputPath)
        {
            var drawing = GetActiveDrawing();
            WriteDiagnostic("读取工程图引用模型");
            var modelPath = FindFirstReferencedModelPath(drawing);
            if (string.IsNullOrWhiteSpace(modelPath))
            {
                throw new InvalidOperationException("当前工程图没有找到可导出的零件或装配体视图。");
            }

            object model = ComDispatch.Call(_swApp, "GetOpenDocumentByName", modelPath);
            var openedForExport = false;
            if (model == null)
            {
                object[] openArgs =
                {
                    modelPath,
                    GuessDocumentType(modelPath),
                    SwOpenDocOptionsSilent,
                    string.Empty,
                    0,
                    0
                };
                model = ComDispatch.CallWithRef(_swApp, "OpenDoc6", openArgs, 4, 5);
                openedForExport = model != null;
            }

            if (model == null)
            {
                throw new InvalidOperationException("无法打开工程图引用的模型：" + modelPath);
            }

            try
            {
                WriteDiagnostic("调用 SolidWorks 保存 STEP");
                SaveDocument(model, NormalizeExtension(outputPath, ".step"), "STEP");
                WriteDiagnostic("STEP 保存完成");
            }
            finally
            {
                if (openedForExport)
                {
                    CloseDocument(model);
                }
            }
        }

        private object GetActiveDrawing()
        {
            var document = ComDispatch.GetProperty(_swApp, "ActiveDoc");
            if (document == null)
            {
                throw new InvalidOperationException("SolidWorks 当前没有打开文档。");
            }

            if (ComDispatch.IntCall(document, "GetType") != SwDocDrawing)
            {
                throw new InvalidOperationException("SolidWorks 当前活动文档不是工程图。");
            }

            return document;
        }

        private static string FindFirstReferencedModelPath(object drawing)
        {
            var view = ComDispatch.Call(drawing, "GetFirstView");
            while (view != null)
            {
                var referencedModel = ComDispatch.StringCall(view, "GetReferencedModelName");
                if (!string.IsNullOrWhiteSpace(referencedModel))
                {
                    return referencedModel;
                }

                view = ComDispatch.Call(view, "GetNextView");
            }

            return string.Empty;
        }

        private static void SaveDocument(object document, string outputPath, string formatName)
        {
            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var result = ComDispatch.Call(
                document,
                "SaveAs3",
                outputPath,
                SwSaveAsCurrentVersion,
                SwSaveAsOptionsSilent);
            var success = Convert.ToBoolean(result);
            var exportedFile = new FileInfo(outputPath);
            if (!exportedFile.Exists || exportedFile.Length == 0)
            {
                throw new InvalidOperationException(
                    string.Format(
                        "{0} 导出失败。SolidWorks 返回：成功={1}。",
                        formatName,
                        success));
            }
        }

        private void CloseDocument(object document)
        {
            try
            {
                var title = ComDispatch.StringCall(document, "GetTitle");
                if (!string.IsNullOrWhiteSpace(title))
                {
                    ComDispatch.Call(_swApp, "CloseDoc", title);
                }
            }
            catch
            {
            }
        }

        private static int GuessDocumentType(string path)
        {
            return string.Equals(Path.GetExtension(path), ".sldasm", StringComparison.OrdinalIgnoreCase)
                ? SwDocAssembly
                : SwDocPart;
        }

        private static string NormalizeExtension(string path, string extension)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("导出路径不能为空。", "path");
            }

            return string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase)
                ? path
                : Path.ChangeExtension(path, extension);
        }

        private void WriteDiagnostic(string message)
        {
            var sink = DiagnosticSink;
            if (sink != null)
            {
                sink(message);
            }
        }
    }
}
