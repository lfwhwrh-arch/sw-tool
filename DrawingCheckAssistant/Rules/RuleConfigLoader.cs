using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.Serialization.Json;
using System.Text;

namespace DrawingCheckAssistant.Rules
{
    public static class RuleConfigLoader
    {
        public static RuleConfiguration Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Rules file path is empty.", "path");
            }

            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Rules file was not found.", path);
            }

            using (var stream = File.OpenRead(path))
            {
                var serializer = new DataContractJsonSerializer(typeof(RuleConfiguration));
                var configuration = (RuleConfiguration)serializer.ReadObject(stream);
                ApplyDefaults(configuration);
                Validate(configuration, path);
                return configuration;
            }
        }

        private static void ApplyDefaults(RuleConfiguration configuration)
        {
            if (configuration == null)
            {
                return;
            }

            configuration.FileNamePattern = string.IsNullOrWhiteSpace(configuration.FileNamePattern)
                ? "{图号}_{名称}"
                : configuration.FileNamePattern;
            configuration.NamePropertyKeys = OrDefault(configuration.NamePropertyKeys, "名称", "零件名称", "图纸名称", "Description");
            configuration.ModelPropertyKeys = OrDefault(configuration.ModelPropertyKeys, "型号", "规格型号", "Model");
            configuration.DrawingNumberPropertyKeys = OrDefault(configuration.DrawingNumberPropertyKeys, "代号", "图号", "零件代号", "PartNo", "PartNumber");
            configuration.MaterialPropertyKeys = OrDefault(configuration.MaterialPropertyKeys, "材料", "材质", "Material", "SW-材质", "SW-Material");
            configuration.SurfaceTreatmentPropertyKeys = OrDefault(configuration.SurfaceTreatmentPropertyKeys, "表面处理", "SurfaceTreatment", "Finish");
            configuration.WeightPropertyKeys = OrDefault(configuration.WeightPropertyKeys, "重量", "质量", "单重", "Weight", "Mass", "SW-质量", "SW-Mass");
            configuration.TechnicalRequirementKeywords = configuration.TechnicalRequirementKeywords ?? new List<string>();
            configuration.OverallDimensionKeywords = configuration.OverallDimensionKeywords ?? new List<string>();
            configuration.HoleDistanceKeywords = configuration.HoleDistanceKeywords ?? new List<string>();
            configuration.FeatureDimensionKeywords = configuration.FeatureDimensionKeywords ?? new List<string>();
            configuration.MaterialRules = configuration.MaterialRules ?? new List<MaterialRule>();
            configuration.OverallDimensionMode = string.IsNullOrWhiteSpace(configuration.OverallDimensionMode)
                ? "all"
                : configuration.OverallDimensionMode;
            if (configuration.WeightTolerancePercent <= 0)
            {
                configuration.WeightTolerancePercent = 2.0;
            }
        }

        private static List<string> OrDefault(List<string> values, params string[] defaults)
        {
            return values == null || values.Count == 0 ? new List<string>(defaults) : values;
        }

        private static void Validate(RuleConfiguration configuration, string path)
        {
            if (configuration == null)
            {
                throw new InvalidDataException("Rules file is empty: " + path);
            }

            if (!string.Equals(configuration.OverallDimensionMode, "all", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(configuration.OverallDimensionMode, "max", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("overallDimensionMode must be 'all' or 'max': " + path);
            }

            foreach (var rule in configuration.MaterialRules)
            {
                if (rule == null || string.IsNullOrWhiteSpace(rule.Material))
                {
                    throw new InvalidDataException("Every material rule must contain a material name: " + path);
                }

                rule.Aliases = rule.Aliases ?? new List<string>();
                rule.AllowedSurfaceTreatments = rule.AllowedSurfaceTreatments ?? new List<string>();
            }
        }

        public static string GetDefaultRulesPath()
        {
            var baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            var localRules = Path.Combine(baseDirectory, "drawing-check-rules.json");
            if (File.Exists(localRules))
            {
                return localRules;
            }

            return Path.Combine(baseDirectory, "drawing-check-rules.sample.json");
        }

        public static void SaveSampleIfMissing(string targetPath)
        {
            if (File.Exists(targetPath))
            {
                return;
            }

            File.WriteAllText(targetPath, SampleJson, Encoding.UTF8);
        }

        private const string SampleJson = @"{
  ""fileNamePattern"": ""{图号基础} {名称}"",
  ""namePropertyKeys"": [ ""名称"", ""零件名称"", ""图纸名称"", ""Description"" ],
  ""modelPropertyKeys"": [ ""型号"", ""规格型号"", ""Model"" ],
  ""drawingNumberPropertyKeys"": [ ""代号"", ""图号"", ""零件代号"", ""PartNo"", ""PartNumber"" ],
  ""materialPropertyKeys"": [ ""材料"", ""材质"", ""Material"", ""SW-材质"", ""SW-Material"" ],
  ""surfaceTreatmentPropertyKeys"": [ ""表面处理"", ""SurfaceTreatment"", ""Finish"" ],
  ""weightPropertyKeys"": [ ""重量"", ""质量"", ""单重"", ""Weight"", ""Mass"", ""SW-质量"", ""SW-Mass"" ],
  ""technicalRequirementKeywords"": [ ""未注公差"", ""去毛刺"", ""锐边倒钝"", ""表面处理"" ],
  ""overallDimensionKeywords"": [ ""总长"", ""总宽"", ""总高"", ""外形尺寸"", ""最大直径"" ],
  ""holeDistanceKeywords"": [ ""孔边距"", ""到边"", ""距边"", ""孔距边"" ],
  ""featureDimensionKeywords"": [ ""孔"", ""槽"", ""倒角"", ""圆角"", ""螺纹"", ""沉孔"" ],
  ""weightTolerancePercent"": 2.0,
  ""requireRenderedIsometricView"": true,
  ""overallDimensionMode"": ""all"",
  ""materialRules"": [
    {
      ""material"": ""SUS304"",
      ""aliases"": [ ""304"", ""不锈钢304"", ""06Cr19Ni10"" ],
      ""allowedSurfaceTreatments"": [ ""拉丝"", ""抛光"", ""钝化"", ""喷砂"" ]
    },
    {
      ""material"": ""Q235"",
      ""aliases"": [ ""Q235A"", ""Q235B"", ""碳钢"" ],
      ""allowedSurfaceTreatments"": [ ""喷粉"", ""喷漆"", ""镀锌"", ""发黑"" ]
    },
    {
      ""material"": ""6061"",
      ""aliases"": [ ""AL6061"", ""铝合金6061"", ""6061-T6"" ],
      ""allowedSurfaceTreatments"": [ ""阳极氧化"", ""喷砂阳极"", ""硬质氧化"" ]
    },
    {
      ""material"": ""45钢"",
      ""aliases"": [ ""45"", ""45#"", ""45号钢"", ""45+硅胶"" ],
      ""allowedSurfaceTreatments"": [ ""发黑"", ""镀铬"", ""调质"", ""淬火"" ]
    },
    {
      ""material"": ""2Cr13"",
      ""aliases"": [ ""2CR13"", ""2Cr13不锈钢"", ""20Cr13"" ],
      ""allowEmptySurfaceTreatment"": true,
      ""allowedSurfaceTreatments"": [ ""无"", ""不处理"", ""钝化"", ""抛光"" ]
    }
  ]
}";
    }
}
