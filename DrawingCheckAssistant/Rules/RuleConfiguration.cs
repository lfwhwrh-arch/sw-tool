using System.Collections.Generic;
using System.Runtime.Serialization;

namespace DrawingCheckAssistant.Rules
{
    [DataContract]
    public sealed class RuleConfiguration
    {
        [DataMember(Name = "fileNamePattern")]
        public string FileNamePattern { get; set; }

        [DataMember(Name = "namePropertyKeys")]
        public List<string> NamePropertyKeys { get; set; }

        [DataMember(Name = "modelPropertyKeys")]
        public List<string> ModelPropertyKeys { get; set; }

        [DataMember(Name = "drawingNumberPropertyKeys")]
        public List<string> DrawingNumberPropertyKeys { get; set; }

        [DataMember(Name = "materialPropertyKeys")]
        public List<string> MaterialPropertyKeys { get; set; }

        [DataMember(Name = "surfaceTreatmentPropertyKeys")]
        public List<string> SurfaceTreatmentPropertyKeys { get; set; }

        [DataMember(Name = "weightPropertyKeys")]
        public List<string> WeightPropertyKeys { get; set; }

        [DataMember(Name = "technicalRequirementKeywords")]
        public List<string> TechnicalRequirementKeywords { get; set; }

        [DataMember(Name = "overallDimensionKeywords")]
        public List<string> OverallDimensionKeywords { get; set; }

        [DataMember(Name = "holeDistanceKeywords")]
        public List<string> HoleDistanceKeywords { get; set; }

        [DataMember(Name = "featureDimensionKeywords")]
        public List<string> FeatureDimensionKeywords { get; set; }

        [DataMember(Name = "weightTolerancePercent")]
        public double WeightTolerancePercent { get; set; }

        [DataMember(Name = "requireRenderedIsometricView")]
        public bool RequireRenderedIsometricView { get; set; }

        [DataMember(Name = "overallDimensionMode")]
        public string OverallDimensionMode { get; set; }

        [DataMember(Name = "materialRules")]
        public List<MaterialRule> MaterialRules { get; set; }
    }
}
