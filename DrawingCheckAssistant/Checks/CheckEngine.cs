using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DrawingCheckAssistant.Rules;
using DrawingCheckAssistant.SolidWorks;

namespace DrawingCheckAssistant.Checks
{
    public sealed class CheckEngine
    {
        private readonly RuleConfiguration _rules;

        public CheckEngine(RuleConfiguration rules)
        {
            if (rules == null)
            {
                throw new ArgumentNullException("rules");
            }

            _rules = rules;
        }

        public List<CheckResult> Run(DrawingContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException("context");
            }

            var results = new List<CheckResult>();
            CheckNameModelAgainstFileName(context, results);
            CheckMaterial(context, results);
            CheckWeight(context, results);
            CheckIsometricView(context, results);
            CheckTechnicalRequirements(context, results);
            CheckSurfaceTreatment(context, results);
            CheckOverallDimensions(context, results);
            CheckHoleEdgeDistance(context, results);
            CheckFeatureDimensions(context, results);
            CheckDanglingAnnotations(context, results);
            return results;
        }

        private void CheckNameModelAgainstFileName(DrawingContext context, ICollection<CheckResult> results)
        {
            var name = FirstNonEmpty(context, _rules.NamePropertyKeys);
            var model = FirstNonEmpty(context, _rules.ModelPropertyKeys);
            var drawingNumber = FirstNonEmpty(context, _rules.DrawingNumberPropertyKeys);

            var fileName = context.DrawingFileNameWithoutExtension ?? string.Empty;
            if (string.IsNullOrWhiteSpace(fileName))
            {
                fileName = context.ReferencedModelFileNameWithoutExtension ?? string.Empty;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                results.Add(Error(CheckIds.NameModelMatchesFileName, "图纸名称缺失", "标题栏和模型属性中没有找到图纸名称。", "标题栏"));
            }

            var hiddenFields = new List<string>();
            if (PatternUsesAnyPlaceholder(_rules.FileNamePattern, "名称") &&
                !string.IsNullOrWhiteSpace(name) &&
                !IsValueVisibleInDrawing(context.NoteTexts, name))
            {
                hiddenFields.Add("名称");
            }

            if (PatternUsesAnyPlaceholder(_rules.FileNamePattern, "图号", "图号基础", "代号") &&
                !string.IsNullOrWhiteSpace(drawingNumber) &&
                !IsValueVisibleInDrawing(context.NoteTexts, drawingNumber))
            {
                hiddenFields.Add("图号");
            }

            if (PatternUsesAnyPlaceholder(_rules.FileNamePattern, "型号") &&
                !string.IsNullOrWhiteSpace(model) &&
                !IsValueVisibleInDrawing(context.NoteTexts, model))
            {
                hiddenFields.Add("型号");
            }

            if (hiddenFields.Count > 0)
            {
                results.Add(Error(
                    CheckIds.NameModelMatchesFileName,
                    "图纸标题栏信息缺失",
                    "模型属性中存在" + string.Join("、", hiddenFields) + "，但图纸标题栏中没有显示对应内容。",
                    "标题栏"));
                return;
            }

            string expectedFileName;
            string unresolvedPlaceholder;
            if (TryBuildExpectedFileName(_rules.FileNamePattern, drawingNumber, name, model, out expectedFileName, out unresolvedPlaceholder))
            {
                if (!string.Equals(fileName.Trim(), expectedFileName.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(Error(
                        CheckIds.NameModelMatchesFileName,
                        "文件名不符合规则",
                        "期望文件名为“" + expectedFileName + "”，实际为“" + fileName + "”。",
                        "文件名"));
                }

                return;
            }

            if (!string.IsNullOrWhiteSpace(name) && !LooseFileNameContains(fileName, name))
            {
                results.Add(Error(CheckIds.NameModelMatchesFileName, "图纸名称与文件名不一致", "文件名中没有包含图纸名称：" + name, "文件名"));
            }

            if (!string.IsNullOrWhiteSpace(drawingNumber) && !LooseFileNameContains(fileName, drawingNumber))
            {
                results.Add(Error(CheckIds.NameModelMatchesFileName, "图号与文件名不一致", "文件名中没有包含图号：" + drawingNumber, "文件名"));
            }

            if (!string.IsNullOrWhiteSpace(model) && !LooseFileNameContains(fileName, model))
            {
                results.Add(Error(CheckIds.NameModelMatchesFileName, "型号与文件名不一致", "文件名中没有包含型号：" + model, "文件名"));
            }

            if (!string.IsNullOrWhiteSpace(unresolvedPlaceholder))
            {
                results.Add(Warning(
                    CheckIds.NameModelMatchesFileName,
                    "文件名规则无法完整验证",
                    "规则中的“{" + unresolvedPlaceholder + "}”没有对应属性值，已退回为内容包含检查。",
                    "文件名"));
            }
        }

        private void CheckMaterial(DrawingContext context, ICollection<CheckResult> results)
        {
            var material = FirstNonEmpty(context, _rules.MaterialPropertyKeys);
            if (string.IsNullOrWhiteSpace(material))
            {
                results.Add(Error(CheckIds.MaterialPresentAndAllowed, "材质缺失", "标题栏或模型属性中没有找到材质。", "标题栏"));
                return;
            }

            if (!IsValueVisibleInDrawing(context.NoteTexts, material))
            {
                results.Add(Error(
                    CheckIds.MaterialPresentAndAllowed,
                    "图纸材质缺失",
                    "模型材质为“" + material + "”，但图纸标题栏中没有显示该材质。",
                    "标题栏"));
                return;
            }

            if (FindMaterialRule(material) == null)
            {
                results.Add(Warning(CheckIds.MaterialPresentAndAllowed, "材质未在规则表中", "当前材质为“" + material + "”，请确认是否为标准材质。", "规则表"));
            }
        }

        private void CheckWeight(DrawingContext context, ICollection<CheckResult> results)
        {
            var weightText = FirstNonEmpty(context, _rules.WeightPropertyKeys);
            if (string.IsNullOrWhiteSpace(weightText))
            {
                results.Add(Error(CheckIds.WeightMatchesModel, "重量缺失", "标题栏或模型属性中没有找到重量。", "标题栏"));
                return;
            }

            var declaredWeight = ParseWeightKg(weightText);
            if (!declaredWeight.HasValue ||
                !HasVisibleWeight(context.NoteTexts, declaredWeight.Value))
            {
                results.Add(Error(
                    CheckIds.WeightMatchesModel,
                    "图纸重量缺失",
                    "模型重量为“" + weightText + "”，但图纸标题栏中没有显示重量值。",
                    "标题栏"));
                return;
            }

            if (!context.ModelDataAvailable || !declaredWeight.HasValue || context.ModelWeightKg <= 0)
            {
                results.Add(Warning(CheckIds.WeightMatchesModel, "重量无法自动比对", "无法解析标题栏重量或模型质量属性，请人工确认。", "重量"));
                return;
            }

            var tolerance = Math.Max(0.1, _rules.WeightTolerancePercent) / 100.0;
            var delta = Math.Abs(declaredWeight.Value - context.ModelWeightKg);
            if (delta > context.ModelWeightKg * tolerance)
            {
                results.Add(Error(
                    CheckIds.WeightMatchesModel,
                    "重量与模型不一致",
                    string.Format(CultureInfo.InvariantCulture, "标题栏重量 {0:0.###} kg，模型计算重量 {1:0.###} kg。", declaredWeight.Value, context.ModelWeightKg),
                    "重量"));
            }
        }

        private void CheckIsometricView(DrawingContext context, ICollection<CheckResult> results)
        {
            if (!context.IsometricOrientationKnown)
            {
                results.Add(Warning(CheckIds.IsometricViewRendered, "轴测图方向无法识别", "SOLIDWORKS 未返回可识别的视图方向，请人工确认轴测图。", "视图"));
                return;
            }

            if (!context.HasAnyIsometricView)
            {
                results.Add(Warning(CheckIds.IsometricViewRendered, "缺少轴测图", "图纸中没有识别到轴测图。", "视图"));
                return;
            }

            if (_rules.RequireRenderedIsometricView && !context.IsometricDisplayModeKnown)
            {
                results.Add(Warning(CheckIds.IsometricViewRendered, "轴测图显示模式无法识别", "已找到轴测图，但无法读取显示模式，请人工确认是否为着色或着色带边线。", "轴测图"));
            }
            else if (_rules.RequireRenderedIsometricView && !context.HasRenderedIsometricView)
            {
                results.Add(Warning(CheckIds.IsometricViewRendered, "轴测图未使用着色显示", "轴测图存在，但未识别到着色或着色带边线显示。", "轴测图"));
            }
        }

        private void CheckTechnicalRequirements(DrawingContext context, ICollection<CheckResult> results)
        {
            var allNotes = SelectTechnicalRequirementText(context);
            if (string.IsNullOrWhiteSpace(allNotes))
            {
                results.Add(Error(CheckIds.TechnicalRequirementsComplete, "技术要求缺失", "图纸中没有识别到技术要求文本。", "技术要求"));
                return;
            }

            foreach (var keyword in ExpandTechnicalRequirementKeywords(_rules.TechnicalRequirementKeywords))
            {
                if (!ContainsAny(allNotes, keyword))
                {
                    results.Add(Warning(CheckIds.TechnicalRequirementsComplete, "技术要求可能不完整", "技术要求中没有发现关键词组：“" + string.Join("/", keyword) + "”。", "技术要求"));
                }
            }
        }

        private void CheckSurfaceTreatment(DrawingContext context, ICollection<CheckResult> results)
        {
            var material = FirstNonEmpty(context, _rules.MaterialPropertyKeys);
            var treatment = ExtractSurfaceTreatmentFromTexts(context);

            if (string.IsNullOrWhiteSpace(treatment))
            {
                var emptyRule = FindMaterialRule(material);
                if (emptyRule != null && emptyRule.AllowEmptySurfaceTreatment)
                {
                    return;
                }

                results.Add(Warning(CheckIds.SurfaceTreatmentMatchesMaterial, "表面处理缺失", "图纸标题栏或技术要求中没有显示表面处理；模型属性不能代替图纸填写。", "表面处理"));
                return;
            }

            var rule = FindMaterialRule(material);
            if (rule == null || rule.AllowedSurfaceTreatments == null || rule.AllowedSurfaceTreatments.Count == 0)
            {
                results.Add(Warning(CheckIds.SurfaceTreatmentMatchesMaterial, "无法判断表面处理合理性", "材质没有对应的表面处理规则，请人工确认。", "规则表"));
                return;
            }

            var ok = rule.AllowedSurfaceTreatments.Any(item => TreatmentsMatch(treatment, item));
            if (!ok)
            {
                results.Add(Error(CheckIds.SurfaceTreatmentMatchesMaterial, "表面处理与材质不匹配", "材质“" + material + "”不建议使用表面处理“" + treatment + "”。", "表面处理"));
            }
        }

        private void CheckOverallDimensions(DrawingContext context, ICollection<CheckResult> results)
        {
            var dimensionText = Join(context.DimensionTexts);
            if (context.BoundingBoxMeters != null && context.BoundingBoxMeters.Length >= 6)
            {
                var measuredValues = context.MeasuredDimensionValuesMm;
                var overallValues = context.OverallDimensionValuesMm;
                var dimensionValues = context.OverallDimensionEvidenceAvailable
                    ? overallValues ?? new List<double>()
                    : measuredValues != null && measuredValues.Count > 0
                    ? measuredValues.Distinct().ToList()
                    : context.DimensionValuesMm != null && context.DimensionValuesMm.Count > 0
                    ? context.DimensionValuesMm.Distinct().ToList()
                    : new List<double>();
                var specificationText = string.Join(
                    "\n",
                    new[]
                    {
                        context.DrawingFileNameWithoutExtension,
                        context.ReferencedModelFileNameWithoutExtension,
                        CustomPropertyReader.FirstValue(
                            context.ModelProperties,
                            new[] { "名称", "零件名称", "Description" })
                    }.Where(value => !string.IsNullOrWhiteSpace(value)));
                var specificationDimensions = ExtractSpecificationDimensions(specificationText);
                var missing = FindMissingBoundingDimensions(
                    context.BoundingBoxMeters,
                    dimensionValues,
                    _rules.OverallDimensionMode,
                    specificationDimensions);
                if (missing.Count > 0)
                {
                    results.Add(Error(
                        CheckIds.OverallDimensionsPresent,
                        "外形尺寸缺失",
                        "模型外形尺寸未在图纸尺寸标注对象中找到匹配值：" + string.Join(", ", missing.Select(item => item.ToString("0.##", CultureInfo.InvariantCulture) + "mm")),
                        "尺寸"));
                }

                return;
            }

            if (!context.ModelDataAvailable)
            {
                results.Add(Warning(CheckIds.OverallDimensionsPresent, "外形尺寸无法自动比对", "未能读取引用模型，无法用模型包围盒验证长宽高。", "尺寸"));
                return;
            }

            var hasKeyword = (_rules.OverallDimensionKeywords ?? new List<string>()).Any(keyword => Contains(dimensionText, keyword));
            if (!hasKeyword)
            {
                results.Add(Error(CheckIds.OverallDimensionsPresent, "外形尺寸缺失", "未在尺寸文本中发现外形尺寸关键词，请补充外形尺寸。", "尺寸"));
            }
        }

        private void CheckHoleEdgeDistance(DrawingContext context, ICollection<CheckResult> results)
        {
            var dimensionText = Join(context.DimensionTexts);
            var annotationText = Join(context.NoteTexts);
            var allDrawingText = dimensionText + "\n" + annotationText;
            var hasKeyword = (_rules.HoleDistanceKeywords ?? new List<string>()).Any(keyword => Contains(dimensionText, keyword));
            var modelHasHoles = HasModelFeature(context, "孔");
            if (context.ModelDataAvailable && !modelHasHoles)
            {
                return;
            }

            if (!context.ModelDataAvailable)
            {
                results.Add(Warning(CheckIds.HoleEdgeDistancePresent, "孔到边距离无法自动验证", "未能读取模型孔特征，无法确认孔到边距离是否完整。", "孔位"));
                return;
            }

            if (hasKeyword)
            {
                return;
            }

            var hasHoleCallout = HasFeatureDimensionEvidence("孔", allDrawingText) ||
                                 HasFeatureDimensionEvidence("螺纹", allDrawingText);
            var distinctPositionValues = (context.DimensionValuesMm ?? new List<double>())
                .Where(value => value > 0.001)
                .Select(value => Math.Round(value, 2))
                .Distinct()
                .Count();
            if (hasHoleCallout && distinctPositionValues >= 4)
            {
                return;
            }

            results.Add(Warning(CheckIds.HoleEdgeDistancePresent, "孔到边距离需要确认", "模型中检测到孔特征，但没有发现孔边距标注证据；螺纹或孔径标注不能替代孔到边定位尺寸。", "孔位"));
        }

        private void CheckFeatureDimensions(DrawingContext context, ICollection<CheckResult> results)
        {
            var dimensionText = Join(context.DimensionTexts) + "\n" + Join(context.NoteTexts);
            if (!context.ModelDataAvailable)
            {
                results.Add(Warning(CheckIds.FeatureDimensionsPresent, "特征尺寸无法自动验证", "未能读取模型特征树，无法确认孔、槽、倒角、圆角和螺纹标注是否齐全。", "特征尺寸"));
                return;
            }

            var missingKinds = (context.ModelFeatureKinds ?? new List<string>())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(kind => !HasFeatureDimensionEvidence(kind, dimensionText, context.ModelFeatureDetails))
                .ToList();
            if (missingKinds.Count > 0)
            {
                results.Add(Warning(
                    CheckIds.FeatureDimensionsPresent,
                    "零件特征尺寸可能不完整",
                    "模型中存在以下特征，但未找到对应标注证据：" + string.Join("、", missingKinds) + "。",
                    "特征尺寸"));
            }
        }

        private static void CheckDanglingAnnotations(DrawingContext context, ICollection<CheckResult> results)
        {
            if (context.HasDanglingDimensions)
            {
                results.Add(Error(CheckIds.DanglingAnnotations, "存在悬空标注", "图纸中检测到失去引用的尺寸或注释，请修复后再发布。", "标注"));
            }
        }

        private static CheckResult Error(string id, string title, string message, string location)
        {
            return new CheckResult(id, Severity.Error, title, message, location);
        }

        private static CheckResult Warning(string id, string title, string message, string location)
        {
            return new CheckResult(id, Severity.Warning, title, message, location);
        }

        private static bool Contains(string source, string value)
        {
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ContainsAny(string source, IEnumerable<string> values)
        {
            return values != null && values.Any(value => Contains(source, value));
        }

        private static bool IsValueVisibleInDrawing(IEnumerable<string> texts, string value)
        {
            var expected = NormalizeForCompare(value);
            return !string.IsNullOrWhiteSpace(expected) &&
                   (texts ?? Enumerable.Empty<string>())
                       .Any(text => NormalizeForCompare(text).Contains(expected));
        }

        private static bool PatternUsesAnyPlaceholder(string pattern, params string[] placeholders)
        {
            var source = pattern ?? string.Empty;
            return placeholders != null &&
                   placeholders.Any(item =>
                       source.IndexOf("{" + item + "}", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool HasVisibleWeight(IEnumerable<string> texts, double expectedWeightKg)
        {
            foreach (var text in texts ?? Enumerable.Empty<string>())
            {
                var value = (text ?? string.Empty).Trim();
                var match = System.Text.RegularExpressions.Regex.Match(
                    value,
                    @"^(?<number>\d+(?:[.,]\d+)?)\s*(?<unit>kg|千克|公斤|g|克)?$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (!match.Success)
                {
                    continue;
                }

                double number;
                if (!double.TryParse(
                    match.Groups["number"].Value.Replace(",", "."),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out number))
                {
                    continue;
                }

                var unit = match.Groups["unit"].Value;
                if ((unit.Equals("g", StringComparison.OrdinalIgnoreCase) || unit == "克") &&
                    !unit.Equals("kg", StringComparison.OrdinalIgnoreCase))
                {
                    number /= 1000.0;
                }

                if (Math.Abs(number - expectedWeightKg) <= Math.Max(0.001, expectedWeightKg * 0.005))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool LooseFileNameContains(string fileName, string expected)
        {
            var left = NormalizeForCompare(fileName);
            var right = NormalizeForCompare(expected);
            return !string.IsNullOrWhiteSpace(right) && left.Contains(right);
        }

        private static bool TryBuildExpectedFileName(
            string pattern,
            string drawingNumber,
            string name,
            string model,
            out string expected,
            out string unresolvedPlaceholder)
        {
            expected = pattern ?? string.Empty;
            unresolvedPlaceholder = string.Empty;
            if (string.IsNullOrWhiteSpace(pattern))
            {
                return false;
            }

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "图号", drawingNumber },
                { "代号", drawingNumber },
                { "图号基础", RemoveDrawingNumberRevision(drawingNumber) },
                { "名称", name },
                { "型号", model }
            };

            var matches = System.Text.RegularExpressions.Regex.Matches(pattern, @"\{([^{}]+)\}");
            foreach (System.Text.RegularExpressions.Match match in matches)
            {
                var key = match.Groups[1].Value.Trim();
                string value;
                if (!values.TryGetValue(key, out value))
                {
                    unresolvedPlaceholder = key;
                    return false;
                }

                expected = expected.Replace(match.Value, string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim());
            }

            expected = System.Text.RegularExpressions.Regex.Replace(expected, @"([_\-\s])\1+", "$1");
            expected = expected.Trim(' ', '_', '-');
            return matches.Count > 0;
        }

        private static string RemoveDrawingNumberRevision(string drawingNumber)
        {
            if (string.IsNullOrWhiteSpace(drawingNumber))
            {
                return string.Empty;
            }

            return System.Text.RegularExpressions.Regex.Replace(
                drawingNumber.Trim(),
                @"[-_\s]?V\d+(?:\.\d+)*$",
                string.Empty,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        private static string NormalizeForCompare(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var chars = value.Where(ch => char.IsLetterOrDigit(ch) || IsChinese(ch)).ToArray();
            return new string(chars).ToUpperInvariant();
        }

        private static bool IsChinese(char ch)
        {
            return ch >= 0x4e00 && ch <= 0x9fff;
        }

        private static IEnumerable<string[]> ExpandTechnicalRequirementKeywords(IEnumerable<string> keywords)
        {
            foreach (var keyword in keywords ?? Enumerable.Empty<string>())
            {
                if (keyword == "未注公差")
                {
                    yield return new[] { "未注公差", "未注尺寸公差", "未注形位公差", "GB/T1804", "GB/T1184" };
                }
                else if (keyword == "锐边倒钝" || keyword == "去毛刺")
                {
                    yield return new[] { "锐边倒钝", "去毛刺", "未注倒角", "倒角", "棱边", "棱角", "R2", "R0.", "圆角" };
                }
                else if (keyword == "表面处理")
                {
                    yield return new[] { "表面处理", "表面", "氧化处理", "阳极氧化", "本色阳极", "硬质氧化", "喷砂", "拉丝", "镀硬铬", "发黑", "喷漆", "涂漆", "防锈漆", "油漆", "除锈" };
                }
                else
                {
                    yield return new[] { keyword };
                }
            }
        }

        private static List<double> FindMissingBoundingDimensions(
            double[] boxMeters,
            List<double> drawingNumbers,
            string mode,
            IEnumerable<double> specificationDimensions)
        {
            var dimensions = new[]
            {
                Math.Abs(boxMeters[3] - boxMeters[0]) * 1000.0,
                Math.Abs(boxMeters[4] - boxMeters[1]) * 1000.0,
                Math.Abs(boxMeters[5] - boxMeters[2]) * 1000.0
            }
            .Where(value => value >= 5.0)
            .Select(value => Math.Round(value, 1))
            .Distinct()
            .OrderByDescending(value => value)
            .ToList();

            foreach (var value in specificationDimensions ?? Enumerable.Empty<double>())
            {
                var rounded = Math.Round(value, 1);
                if (rounded >= 1.0 &&
                    !dimensions.Any(item => Math.Abs(item - rounded) <= 0.1))
                {
                    dimensions.Add(rounded);
                }
            }
            dimensions = dimensions.OrderByDescending(value => value).ToList();

            if (!string.Equals(mode, "all", StringComparison.OrdinalIgnoreCase) && dimensions.Count > 0)
            {
                dimensions = dimensions.Take(1).ToList();
            }

            var missing = new List<double>();
            foreach (var modelDimension in dimensions)
            {
                var matched = drawingNumbers.Any(number => Math.Abs(number - modelDimension) <= Math.Max(0.25, modelDimension * 0.002));
                if (!matched)
                {
                    missing.Add(modelDimension);
                }
            }

            return missing;
        }

        private static List<double> ExtractSpecificationDimensions(string text)
        {
            var result = new List<double>();
            if (string.IsNullOrWhiteSpace(text))
            {
                return result;
            }

            var matches = System.Text.RegularExpressions.Regex.Matches(
                text,
                @"\d+(?:[.,]\d+)?(?:\s*[xX×*]\s*\d+(?:[.,]\d+)?){2,}");
            foreach (System.Text.RegularExpressions.Match match in matches)
            {
                var numberMatches = System.Text.RegularExpressions.Regex.Matches(
                    match.Value,
                    @"\d+(?:[.,]\d+)?");
                foreach (System.Text.RegularExpressions.Match numberMatch in numberMatches)
                {
                    double value;
                    if (!double.TryParse(
                        numberMatch.Value.Replace(",", "."),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out value))
                    {
                        continue;
                    }

                    if (!result.Any(item => Math.Abs(item - value) <= 0.001))
                    {
                        result.Add(value);
                    }
                }
            }

            return result;
        }

        private static List<double> ExtractNumbers(string text)
        {
            var values = new List<double>();
            if (string.IsNullOrWhiteSpace(text))
            {
                return values;
            }

            var matches = System.Text.RegularExpressions.Regex.Matches(text, @"(?<![A-Za-z])\d+(?:[.,]\d+)?");
            foreach (System.Text.RegularExpressions.Match match in matches)
            {
                double value;
                if (double.TryParse(match.Value.Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    values.Add(value);
                }
            }

            return values;
        }

        private static string ExtractSurfaceTreatmentFromTexts(DrawingContext context)
        {
            var allText = SelectTechnicalRequirementText(context);
            var candidates = new[] { "阳极氧化", "阳极本色氧化", "硬质氧化", "阳极", "氧化", "喷砂", "拉丝", "喷塑", "喷粉", "喷漆", "防锈漆", "涂漆", "油漆", "底漆", "面漆", "镀锌", "镀硬铬", "发黑", "发蓝", "钝化", "抛光" };
            var matches = candidates.Where(item => Contains(allText, item)).ToList();
            if (matches.Count == 0)
            {
                allText = Join(context.NoteTexts);
                matches = candidates.Where(item => Contains(allText, item)).ToList();
            }

            return string.Join("/", matches);
        }

        private static string SelectTechnicalRequirementText(DrawingContext context)
        {
            var blocks = (context.NoteTexts ?? new List<string>())
                .Where(text => Contains(text, "技术要求"))
                .SelectMany(SplitTechnicalRequirementBlocks)
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .ToList();

            if (blocks.Count == 0)
            {
                return string.Empty;
            }

            var material = CustomPropertyReader.FirstValue(context.ModelProperties, new[] { "材料", "材质", "Material", "SW-材质", "SW-Material" });
            var best = blocks
                .OrderByDescending(block => ScoreTechnicalRequirementBlock(block, material))
                .ThenBy(block => block.Length)
                .FirstOrDefault();

            return best ?? string.Empty;
        }

        private static IEnumerable<string> SplitTechnicalRequirementBlocks(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                yield break;
            }

            var parts = text.Split(new[] { "技术要求" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                yield return "技术要求" + part;
            }
        }

        private static int ScoreTechnicalRequirementBlock(string block, string material)
        {
            var score = 0;
            if (Contains(block, "表面处理")) score += 10;
            if (ContainsAny(block, new[] { "未注尺寸公差", "GB/T1804", "未注形位公差", "GB/T1184" })) score += 8;
            if (ContainsAny(block, new[] { "去毛刺", "未注倒角", "倒角", "棱边" })) score += 6;
            if (ContainsAny(block, new[] { "阳极", "氧化", "硬质氧化", "喷砂" })) score += Contains(material, "6061") ? 20 : 5;
            if (ContainsAny(block, new[] { "喷漆", "涂漆", "防锈漆", "油漆", "底漆", "面漆", "除锈" })) score += Contains(material, "Q235") ? 20 : 5;
            if (ContainsAny(block, new[] { "调质", "淬火", "发黑", "发蓝" })) score += Contains(material, "45") ? 20 : 2;
            if (ContainsAny(block, new[] { "焊接", "焊缝", "焊渣" })) score -= 10;
            if (Contains(block, "颜色为")) score -= 4;
            return score;
        }

        private static bool TreatmentsMatch(string actual, string allowed)
        {
            if (Contains(actual, allowed) || Contains(allowed, actual))
            {
                return true;
            }

            if (Contains(allowed, "阳极") && Contains(actual, "阳极"))
            {
                return true;
            }

            if (Contains(allowed, "氧化") && Contains(actual, "氧化"))
            {
                return true;
            }

            if (Contains(allowed, "喷砂") && Contains(actual, "喷砂"))
            {
                return true;
            }

            if (IsPaintTreatment(allowed) && IsPaintTreatment(actual))
            {
                return true;
            }

            return false;
        }

        private static bool IsPaintTreatment(string value)
        {
            return ContainsAny(value, new[] { "喷漆", "涂漆", "防锈漆", "油漆", "底漆", "面漆" });
        }

        private static string Join(IEnumerable<string> values)
        {
            return values == null ? string.Empty : string.Join("\n", values);
        }

        private static bool HasModelFeature(DrawingContext context, string kind)
        {
            return context.ModelFeatureKinds != null &&
                   context.ModelFeatureKinds.Any(item => string.Equals(item, kind, StringComparison.OrdinalIgnoreCase));
        }

        private static bool HasFeatureDimensionEvidence(string kind, string dimensionText)
        {
            return HasFeatureDimensionEvidence(kind, dimensionText, null);
        }

        private static bool HasFeatureDimensionEvidence(string kind, string dimensionText, IEnumerable<string> modelFeatureDetails)
        {
            if (string.IsNullOrWhiteSpace(kind))
            {
                return true;
            }

            if (string.Equals(kind, "孔", StringComparison.OrdinalIgnoreCase))
            {
                return HasDiameterSpecification(dimensionText) || HasThreadSpecification(dimensionText);
            }

            if (string.Equals(kind, "槽", StringComparison.OrdinalIgnoreCase))
            {
                return ContainsAny(dimensionText, new[] { "槽", "SLOT" });
            }

            if (string.Equals(kind, "倒角", StringComparison.OrdinalIgnoreCase))
            {
                return Contains(dimensionText, "倒角") ||
                       System.Text.RegularExpressions.Regex.IsMatch(dimensionText ?? string.Empty, @"\bC\d+(?:\.\d+)?");
            }

            if (string.Equals(kind, "圆角", StringComparison.OrdinalIgnoreCase))
            {
                return Contains(dimensionText, "圆角") ||
                       System.Text.RegularExpressions.Regex.IsMatch(dimensionText ?? string.Empty, @"\bR\d+(?:\.\d+)?");
            }

            if (string.Equals(kind, "螺纹", StringComparison.OrdinalIgnoreCase))
            {
                return HasThreadSpecification(dimensionText) ||
                       HasMatchingThreadSpecificationFromModel(dimensionText, modelFeatureDetails);
            }

            return (_rulesFeatureKeywordsFallback ?? new string[0]).Any(keyword => Contains(dimensionText, keyword));
        }

        private static readonly string[] _rulesFeatureKeywordsFallback = { "孔", "槽", "倒角", "圆角", "螺纹", "沉孔" };

        private static bool HasDiameterSpecification(string text)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(
                text ?? string.Empty,
                @"(?:<MOD-DIAM>|[⌀ØΦ]|直径)\s*\d+(?:[.,]\d+)?",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        private static bool HasThreadSpecification(string text)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(
                text ?? string.Empty,
                @"\bM\d+(?:[.,]\d+)?(?:\s*[xX×]\s*\d+(?:[.,]\d+)?)?",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        private static bool HasMatchingThreadSpecificationFromModel(string drawingText, IEnumerable<string> modelFeatureDetails)
        {
            foreach (var detail in modelFeatureDetails ?? Enumerable.Empty<string>())
            {
                var matches = System.Text.RegularExpressions.Regex.Matches(
                    detail,
                    @"\bM(\d+(?:[.,]\d+)?)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                foreach (System.Text.RegularExpressions.Match match in matches)
                {
                    var size = match.Groups[1].Value.Replace(",", ".");
                    if (System.Text.RegularExpressions.Regex.IsMatch(
                        drawingText ?? string.Empty,
                        @"(?:<MOD-DIAM>|[⌀ØΦ]|直径)\s*" + System.Text.RegularExpressions.Regex.Escape(size) + @"(?:\D|$)",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private string FirstNonEmpty(DrawingContext context, IEnumerable<string> keys)
        {
            var fromDrawing = CustomPropertyReader.FirstValue(context.DrawingProperties, keys);
            if (!string.IsNullOrWhiteSpace(fromDrawing))
            {
                return fromDrawing;
            }

            return CustomPropertyReader.FirstValue(context.ModelProperties, keys);
        }

        private MaterialRule FindMaterialRule(string material)
        {
            if (string.IsNullOrWhiteSpace(material) || _rules.MaterialRules == null)
            {
                return null;
            }

            return _rules.MaterialRules.FirstOrDefault(rule =>
                Contains(material, rule.Material) ||
                (rule.Aliases != null && rule.Aliases.Any(alias => Contains(material, alias))));
        }

        private static double? ParseWeightKg(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var normalized = text.Trim().ToLowerInvariant().Replace("千克", "kg").Replace("公斤", "kg");
            var numberText = new string(normalized.Where(ch => char.IsDigit(ch) || ch == '.' || ch == ',').ToArray()).Replace(",", ".");
            double value;
            if (!double.TryParse(numberText, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return null;
            }

            if (normalized.Contains("g") && !normalized.Contains("kg"))
            {
                return value / 1000.0;
            }

            return value;
        }
    }
}
