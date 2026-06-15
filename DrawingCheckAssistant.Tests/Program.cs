using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using DrawingCheckAssistant.Checks;
using DrawingCheckAssistant.Rules;
using DrawingCheckAssistant.SolidWorks;
using DrawingCheckAssistant.Ui;
using System.Windows.Forms;

namespace DrawingCheckAssistant.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main(string[] args)
        {
            if (args != null && args.Any(arg => string.Equals(arg, "--live", StringComparison.OrdinalIgnoreCase)))
            {
                return RunLiveCheck();
            }

            Run("完整图纸通过全部检查", CompleteDrawingPasses);
            Run("DCA001 文件名规则", FileNameMismatchIsReported);
            Run("DCA001 型号缺失时可选", MissingOptionalModelDoesNotWarn);
            Run("DCA001 文件名省略版本号", DrawingNameMayOmitRevision);
            Run("DCA001 模型标题栏信息不能代替图纸填写", HiddenTitleBlockValueIsReported);
            Run("DCA002 非标准材质", UnknownMaterialIsReported);
            Run("DCA003 重量偏差", WeightMismatchIsReported);
            Run("DCA002 模型材质不能代替图纸材质", HiddenDrawingMaterialIsReported);
            Run("DCA003 模型重量不能代替图纸重量", HiddenDrawingWeightIsReported);
            Run("DCA004 缺少轴测图", MissingIsometricViewIsReported);
            Run("DCA004 方向未知但轴测图存在", UnknownIsometricOrientationDoesNotWarn);
            Run("DCA004 显示模式未知", UnknownIsometricDisplayModeIsReported);
            Run("DCA004 方向未知且未着色", UnknownOrientationUnshadedIsometricIsReported);
            Run("DCA005 技术要求缺失", MissingTechnicalRequirementsIsReported);
            Run("DCA006 表面处理不匹配", SurfaceTreatmentMismatchIsReported);
            Run("DCA006 防锈漆识别为喷漆", RustPreventivePaintIsRecognized);
            Run("DCA007 外形尺寸缺失", MissingOverallDimensionIsReported);
            Run("DCA007 标注文字数字不能冒充外形尺寸", CalloutNumberDoesNotPassOverallDimension);
            Run("DCA007 型材规格厚度缺失", MissingProfileThicknessIsReported);
            Run("DCA008 M6不能冒充孔边距", HoleCalloutDoesNotPassEdgeDistance);
            Run("DCA009 逐类检查特征尺寸", MissingSlotDimensionIsReported);
            Run("DCA009 空直径占位符不能通过", EmptyDiameterPlaceholderDoesNotPass);
            Run("DCA009 组合后的孔标注通过", CompositeHoleCalloutPasses);
            Run("DCA009 COM误返回直径令牌时匹配模型螺纹", ThreadTokenMatchesModelSpecification);
            Run("真实组焊图孔标注场景", RealWeldmentDrawingPassesHoleChecks);
            Run("DCA010 悬空标注", DanglingAnnotationIsReported);
            Run("模型不可用不会误判通过", MissingModelDataProducesWarnings);
            Run("新版界面结构与CSV移除", ModernUiHasRequiredControls);

            Console.WriteLine();
            Console.WriteLine("Passed: " + _passed);
            Console.WriteLine("Failed: " + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static int RunLiveCheck()
        {
            try
            {
                var swApp = GetRunningSolidWorks();
                var rulesPath = new[]
                {
                    Path.Combine(Environment.CurrentDirectory, @"DrawingCheckAssistant.External\bin\Release\drawing-check-rules.json"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "drawing-check-rules.json"),
                    Path.Combine(Environment.CurrentDirectory, @"DrawingCheckAssistant\Rules\drawing-check-rules.sample.json"),
                    Path.GetFullPath(Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory,
                        @"..\..\..\DrawingCheckAssistant.External\bin\Release\drawing-check-rules.json")),
                    Path.GetFullPath(Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory,
                        @"..\..\..\DrawingCheckAssistant\Rules\drawing-check-rules.sample.json"))
                }.FirstOrDefault(File.Exists);

                if (string.IsNullOrWhiteSpace(rulesPath))
                {
                    throw new FileNotFoundException("Rules file was not found.");
                }

                var rules = RuleConfigLoader.Load(rulesPath);
                var context = new DrawingContextFactory(swApp).CreateFromActiveDocument();
                var results = new CheckEngine(rules).Run(context);

                Console.WriteLine("Drawing: " + context.DrawingFileNameWithoutExtension);
                Console.WriteLine("Model: " + context.ReferencedModelFileNameWithoutExtension);
                Console.WriteLine("ModelDataAvailable: " + context.ModelDataAvailable);
                Console.WriteLine("DimensionValues: " + (context.DimensionValuesMm == null ? 0 : context.DimensionValuesMm.Count));
                Console.WriteLine("ModelFeatures: " + string.Join(", ", context.ModelFeatureKinds ?? new List<string>()));
                Console.WriteLine("Results: " + results.Count);
                foreach (var result in results)
                {
                    Console.WriteLine(
                        result.Id + " | " + result.Severity + " | " +
                        result.Title + " | " + result.Message);
                }

                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        private static object GetRunningSolidWorks()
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

            COMException lastError = null;
            foreach (var progId in progIds)
            {
                try
                {
                    return Marshal.GetActiveObject(progId);
                }
                catch (COMException ex)
                {
                    lastError = ex;
                }
            }

            throw lastError ?? new COMException("No running SOLIDWORKS instance was found.");
        }

        private static void CompleteDrawingPasses()
        {
            AssertEqual(0, RunChecks(CreateCompleteContext()).Count, "完整上下文不应产生问题");
        }

        private static void FileNameMismatchIsReported()
        {
            var context = CreateCompleteContext();
            context.DrawingFileNameWithoutExtension = "错误文件名";
            AssertHas(RunChecks(context), CheckIds.NameModelMatchesFileName, Severity.Error);
        }

        private static void MissingOptionalModelDoesNotWarn()
        {
            var context = CreateCompleteContext();
            context.ModelProperties.Remove("型号");
            context.DrawingFileNameWithoutExtension = "P001_测试件";
            var rules = CreateRules();
            rules.FileNamePattern = "{图号}_{名称}_{型号}";
            var results = new CheckEngine(rules).Run(context);
            AssertMissing(results, CheckIds.NameModelMatchesFileName);
        }

        private static void DrawingNameMayOmitRevision()
        {
            var context = CreateCompleteContext();
            context.ModelProperties["代号"] = "NT250-02-02-V1.1";
            context.ModelProperties["名称"] = "NT250底座拼接连接件";
            context.NoteTexts.Add("NT250-02-02-V1.1");
            context.NoteTexts.Add("NT250底座拼接连接件");
            context.DrawingFileNameWithoutExtension = "NT250-02-02 NT250底座拼接连接件";
            var rules = CreateRules();
            rules.FileNamePattern = "{图号基础} {名称}";
            AssertMissing(new CheckEngine(rules).Run(context), CheckIds.NameModelMatchesFileName);
        }

        private static void HiddenTitleBlockValueIsReported()
        {
            var context = CreateCompleteContext();
            context.NoteTexts.RemoveAll(text => text.Contains("测试件"));
            AssertHas(RunChecks(context), CheckIds.NameModelMatchesFileName, Severity.Error);
        }

        private static void UnknownMaterialIsReported()
        {
            var context = CreateCompleteContext();
            context.ModelProperties["材料"] = "未知材料";
            context.NoteTexts.RemoveAll(text => text.Contains("6061"));
            context.NoteTexts.Add("未知材料");
            AssertHas(RunChecks(context), CheckIds.MaterialPresentAndAllowed, Severity.Warning);
        }

        private static void WeightMismatchIsReported()
        {
            var context = CreateCompleteContext();
            context.ModelProperties["单重"] = "1.5kg";
            AssertHas(RunChecks(context), CheckIds.WeightMatchesModel, Severity.Error);
        }

        private static void HiddenDrawingMaterialIsReported()
        {
            var context = CreateCompleteContext();
            context.NoteTexts.RemoveAll(text => text.Contains("6061"));
            AssertHas(RunChecks(context), CheckIds.MaterialPresentAndAllowed, Severity.Error);
        }

        private static void HiddenDrawingWeightIsReported()
        {
            var context = CreateCompleteContext();
            context.NoteTexts.RemoveAll(text => text.Trim() == "1");
            context.NoteTexts.RemoveAll(text => text.Trim().Equals("1kg", StringComparison.OrdinalIgnoreCase));
            AssertHas(RunChecks(context), CheckIds.WeightMatchesModel, Severity.Error);
        }

        private static void MissingIsometricViewIsReported()
        {
            var context = CreateCompleteContext();
            context.HasAnyIsometricView = false;
            AssertHas(RunChecks(context), CheckIds.IsometricViewRendered, Severity.Warning);
        }

        private static void UnknownIsometricOrientationDoesNotWarn()
        {
            var context = CreateCompleteContext();
            context.IsometricOrientationKnown = false;
            AssertMissing(RunChecks(context), CheckIds.IsometricViewRendered);
        }

        private static void UnknownIsometricDisplayModeIsReported()
        {
            var context = CreateCompleteContext();
            context.IsometricDisplayModeKnown = false;
            context.HasRenderedIsometricView = false;
            AssertHas(RunChecks(context), CheckIds.IsometricViewRendered, Severity.Warning);
        }

        private static void UnknownOrientationUnshadedIsometricIsReported()
        {
            var context = CreateCompleteContext();
            context.IsometricOrientationKnown = false;
            context.HasRenderedIsometricView = false;
            AssertHas(RunChecks(context), CheckIds.IsometricViewRendered, Severity.Warning);
        }

        private static void MissingTechnicalRequirementsIsReported()
        {
            var context = CreateCompleteContext();
            context.NoteTexts.Clear();
            AssertHas(RunChecks(context), CheckIds.TechnicalRequirementsComplete, Severity.Error);
        }

        private static void SurfaceTreatmentMismatchIsReported()
        {
            var context = CreateCompleteContext();
            context.ModelProperties["表面处理"] = "发黑";
            context.NoteTexts[0] = context.NoteTexts[0].Replace("阳极氧化", "发黑");
            AssertHas(RunChecks(context), CheckIds.SurfaceTreatmentMatchesMaterial, Severity.Error);
        }

        private static void RustPreventivePaintIsRecognized()
        {
            var context = CreateCompleteContext();
            context.ModelProperties.Remove("表面处理");
            context.ModelProperties["材料"] = "Q235";
            context.ModelProperties["Material"] = "Q235";
            context.NoteTexts = new List<string>
            {
                "技术要求\n1.槽钢平直，表面光滑；\n2.锐边倒钝，去毛刺、飞边；\n3.表面除锈，涂红色防锈漆。"
            };

            var rules = CreateRules();
            rules.MaterialRules.Add(new MaterialRule
            {
                Material = "Q235",
                AllowedSurfaceTreatments = new List<string> { "喷粉", "喷漆", "镀锌", "发黑" }
            });
            AssertMissing(new CheckEngine(rules).Run(context), CheckIds.SurfaceTreatmentMatchesMaterial);
        }

        private static void MissingOverallDimensionIsReported()
        {
            var context = CreateCompleteContext();
            context.DimensionValuesMm.Remove(100);
            context.MeasuredDimensionValuesMm.Remove(100);
            context.OverallDimensionValuesMm.Remove(100);
            AssertHas(RunChecks(context), CheckIds.OverallDimensionsPresent, Severity.Error);
        }

        private static void CalloutNumberDoesNotPassOverallDimension()
        {
            var context = CreateCompleteContext();
            context.MeasuredDimensionValuesMm.Remove(100);
            context.OverallDimensionValuesMm.Remove(100);
            context.DimensionValuesMm.Add(100);
            context.DimensionTexts.Add("孔深100");
            AssertHas(RunChecks(context), CheckIds.OverallDimensionsPresent, Severity.Error);
        }

        private static void MissingProfileThicknessIsReported()
        {
            var context = CreateCompleteContext();
            context.ModelProperties["名称"] = "矩形管100x50x5×20";
            context.DimensionValuesMm.Remove(5);
            context.MeasuredDimensionValuesMm.Remove(5);
            context.OverallDimensionValuesMm.Remove(5);
            var result = AssertHas(RunChecks(context), CheckIds.OverallDimensionsPresent, Severity.Error);
            AssertTrue(result.Message.Contains("5mm"), "结果应指出缺少5mm规格厚度");
        }

        private static void HoleCalloutDoesNotPassEdgeDistance()
        {
            var context = CreateCompleteContext();
            context.DimensionTexts.RemoveAll(text => text.IndexOf("孔边距", StringComparison.OrdinalIgnoreCase) >= 0);
            context.DimensionTexts = new List<string> { "M6x1" };
            context.DimensionValuesMm = new List<double> { 6 };
            AssertHas(RunChecks(context), CheckIds.HoleEdgeDistancePresent, Severity.Warning);
        }

        private static void MissingSlotDimensionIsReported()
        {
            var context = CreateCompleteContext();
            context.DimensionTexts.RemoveAll(text => text.IndexOf("槽", StringComparison.OrdinalIgnoreCase) >= 0);
            var result = AssertHas(RunChecks(context), CheckIds.FeatureDimensionsPresent, Severity.Warning);
            AssertTrue(result.Message.Contains("槽"), "结果应指出缺少槽尺寸证据");
        }

        private static void EmptyDiameterPlaceholderDoesNotPass()
        {
            var context = CreateCompleteContext();
            context.DimensionTexts = new List<string>
            {
                "2-<MOD-DIAM>",
                "<HOLE-DEPTH>40埋柱焊",
                "20",
                "40",
                "80",
                "145"
            };
            context.NoteTexts = new List<string>
            {
                "技术要求：所有螺纹孔按GB/T197-2003执行，端面倒角。"
            };
            context.ModelFeatureKinds = new List<string> { "孔", "螺纹" };

            var results = RunChecks(context);
            var result = AssertHas(results, CheckIds.FeatureDimensionsPresent, Severity.Warning);
            AssertTrue(result.Message.Contains("孔"), "结果应指出缺少孔尺寸");
            AssertTrue(result.Message.Contains("螺纹"), "结果应指出缺少螺纹规格");
        }

        private static void CompositeHoleCalloutPasses()
        {
            var context = CreateCompleteContext();
            context.ModelFeatureKinds = new List<string> { "孔" };
            context.DimensionTexts = new List<string>
            {
                "8-<MOD-DIAM>17 8-<MOD-DIAM> 贯穿",
                "20",
                "40",
                "80",
                "145"
            };
            context.DimensionValuesMm = new List<double> { 17, 20, 40, 80, 145 };
            context.NoteTexts = new List<string>
            {
                "技术要求：未注尺寸公差按GB/T1804执行；去毛刺；表面处理为阳极氧化。"
            };

            var results = RunChecks(context);
            AssertMissing(results, CheckIds.HoleEdgeDistancePresent);
            AssertMissing(results, CheckIds.FeatureDimensionsPresent);
        }

        private static void ThreadTokenMatchesModelSpecification()
        {
            var context = CreateCompleteContext();
            context.ModelFeatureKinds = new List<string> { "孔", "螺纹" };
            context.ModelFeatureDetails = new List<string>
            {
                "Type=HoleWzd; Name=M14 螺纹孔2",
                "Type=HoleWzd; Name=M14 间隙孔1"
            };
            context.DimensionTexts = new List<string>
            {
                "8-<MOD-DIAM>17 贯穿",
                "2-<MOD-DIAM>14 <HOLE-DEPTH>40埋柱焊",
                "20",
                "40",
                "80",
                "145"
            };
            context.DimensionValuesMm = new List<double> { 14, 17, 20, 40, 80, 145 };

            var results = RunChecks(context);
            AssertMissing(results, CheckIds.HoleEdgeDistancePresent);
            AssertMissing(results, CheckIds.FeatureDimensionsPresent);
        }

        private static void DanglingAnnotationIsReported()
        {
            var context = CreateCompleteContext();
            context.HasDanglingDimensions = true;
            AssertHas(RunChecks(context), CheckIds.DanglingAnnotations, Severity.Error);
        }

        private static void RealWeldmentDrawingPassesHoleChecks()
        {
            var context = CreateCompleteContext();
            context.DrawingFileNameWithoutExtension = "NT250-02-02-V1.1_NT250底座拼接连接件";
            context.ModelProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "代号", "NT250-02-02-V1.1" },
                { "名称", "NT250底座拼接连接件" },
                { "材料", "Q235" },
                { "单重", "45.76" },
                { "表面处理", "喷塑" }
            };
            context.ModelWeightKg = 45.76;
            context.NoteTexts = new List<string>
            {
                "技术要求：未注尺寸公差按GB/T1804执行；去毛刺；表面处理喷塑；所有螺纹孔按GB/T197执行。",
                "2-M14螺纹孔",
                "8×⌀10孔"
            };
            context.DimensionTexts = new List<string>
            {
                "20", "40", "80", "145", "165", "175", "265", "320", "606", "635", "648"
            };
            context.DimensionValuesMm = new List<double>
            {
                20, 40, 80, 145, 165, 175, 265, 320, 606, 635, 648
            };
            context.BoundingBoxMeters = new[] { 0.0, 0.0, 0.0, 0.648, 0.635, 0.06 };
            context.ModelFeatureKinds = new List<string> { "孔", "螺纹" };

            var rules = CreateRules();
            rules.FileNamePattern = "{图号}_{名称}";
            rules.MaterialRules.Add(new MaterialRule
            {
                Material = "Q235",
                Aliases = new List<string> { "Q235A" },
                AllowedSurfaceTreatments = new List<string> { "喷塑" }
            });
            var results = new CheckEngine(rules).Run(context);
            AssertMissing(results, CheckIds.HoleEdgeDistancePresent);
            AssertMissing(results, CheckIds.FeatureDimensionsPresent);
        }

        private static void MissingModelDataProducesWarnings()
        {
            var context = CreateCompleteContext();
            context.ModelDataAvailable = false;
            context.ModelWeightKg = 0;
            context.BoundingBoxMeters = null;
            context.ModelFeatureKinds.Clear();
            var results = RunChecks(context);
            AssertHas(results, CheckIds.WeightMatchesModel, Severity.Warning);
            AssertHas(results, CheckIds.OverallDimensionsPresent, Severity.Warning);
            AssertHas(results, CheckIds.HoleEdgeDistancePresent, Severity.Warning);
            AssertHas(results, CheckIds.FeatureDimensionsPresent, Severity.Warning);
        }

        private static void ModernUiHasRequiredControls()
        {
            using (var form = new CheckResultsForm(
                new[]
                {
                    new CheckResult("DCA001", Severity.Error, "文件名不符合规则", "测试错误信息", "文件名")
                },
                () => new List<CheckResult>(),
                false,
                () => "P001 测试件",
                () => 6200,
                () => new DateTime(2026, 6, 13, 20, 0, 0),
                path => { },
                path => { }))
            {
                var texts = GetControlTexts(form).ToList();
                AssertTrue(texts.Any(text => text.Contains("图纸发布检查助手")), "界面应包含应用标题");
                AssertTrue(texts.Any(text => text.Contains("重新检查")), "界面应包含重新检查按钮");
                AssertTrue(texts.Any(text => text == "错误"), "界面应包含错误统计卡");
                AssertTrue(texts.Any(text => text == "警告"), "界面应包含警告统计卡");
                AssertTrue(texts.Any(text => text == "通过"), "界面应包含通过统计卡");
                AssertTrue(texts.Any(text => text == "导出 PDF"), "界面应包含导出 PDF 按钮");
                AssertTrue(texts.Any(text => text == "导出 STEP"), "界面应包含导出 STEP 按钮");
                AssertTrue(!texts.Any(text => text.IndexOf("CSV", StringComparison.OrdinalIgnoreCase) >= 0), "界面不应包含CSV");
            }
        }

        private static IEnumerable<string> GetControlTexts(Control parent)
        {
            if (!string.IsNullOrWhiteSpace(parent.Text))
            {
                yield return parent.Text;
            }

            foreach (Control child in parent.Controls)
            {
                foreach (var text in GetControlTexts(child))
                {
                    yield return text;
                }
            }
        }

        private static List<CheckResult> RunChecks(DrawingContext context)
        {
            return new CheckEngine(CreateRules()).Run(context);
        }

        private static RuleConfiguration CreateRules()
        {
            return new RuleConfiguration
            {
                FileNamePattern = "{图号}_{名称}_{型号}",
                NamePropertyKeys = new List<string> { "名称" },
                ModelPropertyKeys = new List<string> { "型号" },
                DrawingNumberPropertyKeys = new List<string> { "代号" },
                MaterialPropertyKeys = new List<string> { "材料" },
                SurfaceTreatmentPropertyKeys = new List<string> { "表面处理" },
                WeightPropertyKeys = new List<string> { "单重" },
                TechnicalRequirementKeywords = new List<string> { "未注公差", "去毛刺", "表面处理" },
                OverallDimensionKeywords = new List<string> { "外形尺寸" },
                HoleDistanceKeywords = new List<string> { "孔边距", "到边", "距边" },
                FeatureDimensionKeywords = new List<string> { "孔", "槽", "倒角", "圆角", "螺纹" },
                WeightTolerancePercent = 2,
                RequireRenderedIsometricView = true,
                OverallDimensionMode = "all",
                MaterialRules = new List<MaterialRule>
                {
                    new MaterialRule
                    {
                        Material = "6061",
                        Aliases = new List<string> { "AL6061" },
                        AllowedSurfaceTreatments = new List<string> { "阳极氧化", "喷砂阳极" }
                    }
                }
            };
        }

        private static DrawingContext CreateCompleteContext()
        {
            return new DrawingContext
            {
                DrawingPath = @"C:\drawings\P001_测试件_A.slddrw",
                DrawingFileNameWithoutExtension = "P001_测试件_A",
                ReferencedModelPath = @"C:\models\P001.sldprt",
                ReferencedModelFileNameWithoutExtension = "P001",
                DrawingProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                ModelProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "代号", "P001" },
                    { "名称", "测试件" },
                    { "型号", "A" },
                    { "材料", "6061" },
                    { "单重", "1kg" },
                    { "表面处理", "阳极氧化" }
                },
                ModelDataAvailable = true,
                ModelWeightKg = 1,
                IsometricOrientationKnown = true,
                HasAnyIsometricView = true,
                IsometricDisplayModeKnown = true,
                HasRenderedIsometricView = true,
                HasDanglingDimensions = false,
                NoteTexts = new List<string>
                {
                    "技术要求：未注尺寸公差按GB/T1804执行；去毛刺；表面处理为阳极氧化。",
                    "P001",
                    "测试件",
                    "A",
                    "6061",
                    "1kg"
                },
                DimensionTexts = new List<string>
                {
                    "孔边距 10",
                    "⌀6",
                    "槽宽 10",
                    "C1",
                    "R2",
                    "M6x1"
                },
                DimensionValuesMm = new List<double> { 100, 50, 20, 10, 6, 2, 1 },
                MeasuredDimensionValuesMm = new List<double> { 100, 50, 20, 10, 6, 2, 1 },
                OverallDimensionValuesMm = new List<double> { 100, 50, 20 },
                OverallDimensionEvidenceAvailable = true,
                BoundingBoxMeters = new[] { 0.0, 0.0, 0.0, 0.1, 0.05, 0.02 },
                ModelFeatureKinds = new List<string> { "孔", "槽", "倒角", "圆角", "螺纹" }
                ,
                ModelFeatureDetails = new List<string> { "Type=HoleWzd; Name=M6 螺纹孔1" }
            };
        }

        private static CheckResult AssertHas(IEnumerable<CheckResult> results, string id, Severity severity)
        {
            var result = results.FirstOrDefault(item => item.Id == id && item.Severity == severity);
            if (result == null)
            {
                throw new InvalidOperationException("未找到预期结果：" + id + " / " + severity);
            }

            return result;
        }

        private static void AssertMissing(IEnumerable<CheckResult> results, string id)
        {
            var result = results.FirstOrDefault(item => item.Id == id);
            if (result != null)
            {
                throw new InvalidOperationException("不应出现结果：" + id + " / " + result.Title);
            }
        }

        private static void AssertEqual(int expected, int actual, string message)
        {
            if (expected != actual)
            {
                throw new InvalidOperationException(message + "，期望 " + expected + "，实际 " + actual);
            }
        }

        private static void AssertTrue(bool value, string message)
        {
            if (!value)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + ": " + ex.Message);
            }
        }
    }
}
