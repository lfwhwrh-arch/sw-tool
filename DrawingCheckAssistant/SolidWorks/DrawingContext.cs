using System.Collections.Generic;

namespace DrawingCheckAssistant.SolidWorks
{
    public sealed class DrawingContext
    {
        public string DrawingPath { get; set; }

        public string DrawingFileNameWithoutExtension { get; set; }

        public string ReferencedModelPath { get; set; }

        public string ReferencedModelFileNameWithoutExtension { get; set; }

        public Dictionary<string, string> DrawingProperties { get; set; }

        public Dictionary<string, string> ModelProperties { get; set; }

        public double ModelWeightKg { get; set; }

        public bool HasRenderedIsometricView { get; set; }

        public bool HasAnyIsometricView { get; set; }

        public bool IsometricOrientationKnown { get; set; }

        public bool HasDanglingDimensions { get; set; }

        public bool ModelDataAvailable { get; set; }

        public int ModelSolidBodyCount { get; set; }

        public List<string> NoteTexts { get; set; }

        public List<string> DimensionTexts { get; set; }

        public List<double> DimensionValuesMm { get; set; }

        public List<double> MeasuredDimensionValuesMm { get; set; }

        public List<double> OverallDimensionValuesMm { get; set; }

        public bool OverallDimensionEvidenceAvailable { get; set; }

        public List<double> ViewProjectedExtentsMm { get; set; }

        public List<string> ViewDimensionDiagnostics { get; set; }

        public List<string> ModelFeatureKinds { get; set; }

        public List<string> ModelFeatureDetails { get; set; }

        public bool IsometricDisplayModeKnown { get; set; }

        public double[] BoundingBoxMeters { get; set; }
    }
}
