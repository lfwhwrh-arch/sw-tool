using System.Collections.Generic;
using System.Runtime.Serialization;

namespace DrawingCheckAssistant.Rules
{
    [DataContract]
    public sealed class MaterialRule
    {
        [DataMember(Name = "material")]
        public string Material { get; set; }

        [DataMember(Name = "aliases")]
        public List<string> Aliases { get; set; }

        [DataMember(Name = "allowedSurfaceTreatments")]
        public List<string> AllowedSurfaceTreatments { get; set; }

        [DataMember(Name = "allowEmptySurfaceTreatment")]
        public bool AllowEmptySurfaceTreatment { get; set; }
    }
}
