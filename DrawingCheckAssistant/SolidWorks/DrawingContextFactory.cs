using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace DrawingCheckAssistant.SolidWorks
{
    public sealed class DrawingContextFactory
    {
        private const int SwDocPart = 1;
        private const int SwDocAssembly = 2;
        private const int SwDocDrawing = 3;
        private const int SwOpenDocOptionsSilent = 1;
        private const int SwDisplayModeShaded = 3;
        private const int SwDisplayModeShadedEdges = 7;
        private const int SwBoundingBoxIncludeRefPlanes = 1;
        private const int SwAnnotationTypeDisplayDimension = 5;
        private const int SwDimensionTextAll = 0;
        private readonly object _swApp;
        private DrawingContext _cachedContext;
        private DateTime _cachedDrawingWriteTimeUtc;
        private DateTime _cachedModelWriteTimeUtc;
        private long _cachedDrawingUpdateStamp;
        private long _cachedModelUpdateStamp;
        private bool _hasCachedDrawingUpdateStamp;
        private bool _hasCachedModelUpdateStamp;

        public DrawingContextFactory(object swApp)
        {
            _swApp = swApp;
        }

        public DrawingContext CreateFromActiveDocument()
        {
            var timings = new List<string>();
            var total = Stopwatch.StartNew();
            object activeDoc = _swApp == null ? null : ComDispatch.GetProperty(_swApp, "ActiveDoc");
            if (activeDoc == null)
            {
                throw new InvalidOperationException("SolidWorks has no active document.");
            }

            if (GetSolidWorksDocumentType(activeDoc) != SwDocDrawing)
            {
                throw new InvalidOperationException("The active document is not a drawing.");
            }

            object drawing = activeDoc;
            var drawingPath = ComDispatch.StringCall(activeDoc, "GetPathName");
            DrawingContext cachedContext;
            if (TryGetCachedContext(activeDoc, drawingPath, out cachedContext))
            {
                timings.Add("CacheHit = True");
                timings.Add("TotalContextMs = " + total.ElapsedMilliseconds);
                WritePropertyDiagnostics(cachedContext, timings);
                return cachedContext;
            }

            object[] annotations;
            TryGetObjectArray(activeDoc, "GetAnnotations", out annotations);
            var readTextsTimer = Stopwatch.StartNew();
            var drawingTexts = ReadDrawingTexts(activeDoc, annotations);
            timings.Add("ReadDrawingTextsMs = " + readTextsTimer.ElapsedMilliseconds);

            var propertyTimer = Stopwatch.StartNew();
            var drawingProperties = CustomPropertyReader.Read(activeDoc);
            timings.Add("ReadDrawingPropertiesMs = " + propertyTimer.ElapsedMilliseconds);

            var context = new DrawingContext
            {
                DrawingPath = drawingPath,
                DrawingFileNameWithoutExtension = Path.GetFileNameWithoutExtension(drawingPath),
                DrawingProperties = drawingProperties,
                ModelProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                NoteTexts = drawingTexts.NoteTexts,
                DimensionTexts = drawingTexts.DimensionTexts,
                DimensionValuesMm = drawingTexts.DimensionValuesMm,
                MeasuredDimensionValuesMm = drawingTexts.MeasuredDimensionValuesMm,
                OverallDimensionValuesMm = drawingTexts.OverallDimensionValuesMm,
                OverallDimensionEvidenceAvailable = drawingTexts.OverallDimensionEvidenceAvailable,
                ViewProjectedExtentsMm = drawingTexts.ViewProjectedExtentsMm,
                ViewDimensionDiagnostics = drawingTexts.ViewDimensionDiagnostics,
                ModelFeatureKinds = new List<string>(),
                ModelFeatureDetails = new List<string>(),
                HasDanglingDimensions = HasDanglingAnnotations(annotations)
            };

            var viewTimer = Stopwatch.StartNew();
            FillDrawingViewFacts(drawing, context);
            timings.Add("FillDrawingViewFactsMs = " + viewTimer.ElapsedMilliseconds);

            var modelTimer = Stopwatch.StartNew();
            FillReferencedModelFacts(context);
            timings.Add("FillReferencedModelFactsMs = " + modelTimer.ElapsedMilliseconds);

            total.Stop();
            timings.Add("TotalContextMs = " + total.ElapsedMilliseconds);
            UpdateCache(activeDoc, context);
            WritePropertyDiagnostics(context, timings);

            return context;
        }

        private bool TryGetCachedContext(object activeDoc, string drawingPath, out DrawingContext context)
        {
            context = null;
            if (_cachedContext == null ||
                string.IsNullOrWhiteSpace(drawingPath) ||
                !string.Equals(_cachedContext.DrawingPath, drawingPath, StringComparison.OrdinalIgnoreCase) ||
                IsDocumentDirty(activeDoc))
            {
                return false;
            }

            long drawingUpdateStamp;
            var hasDrawingUpdateStamp = TryGetDocumentUpdateStamp(activeDoc, out drawingUpdateStamp);
            if (hasDrawingUpdateStamp && _hasCachedDrawingUpdateStamp)
            {
                if (drawingUpdateStamp != _cachedDrawingUpdateStamp)
                {
                    return false;
                }
            }
            else if (IsDocumentDirty(activeDoc) ||
                     GetLastWriteTimeUtc(drawingPath) != _cachedDrawingWriteTimeUtc)
            {
                return false;
            }

            var modelPath = _cachedContext.ReferencedModelPath;
            if (!string.IsNullOrWhiteSpace(modelPath))
            {
                if (GetLastWriteTimeUtc(modelPath) != _cachedModelWriteTimeUtc)
                {
                    return false;
                }

                try
                {
                    var openModel = ComDispatch.Call(_swApp, "GetOpenDocumentByName", modelPath);
                    if (openModel != null)
                    {
                        if (IsDocumentDirty(openModel))
                        {
                            return false;
                        }

                        long modelUpdateStamp;
                        var hasModelUpdateStamp = TryGetDocumentUpdateStamp(openModel, out modelUpdateStamp);
                        if (hasModelUpdateStamp && _hasCachedModelUpdateStamp)
                        {
                            if (modelUpdateStamp != _cachedModelUpdateStamp)
                            {
                                return false;
                            }
                        }
                    }
                }
                catch
                {
                    return false;
                }
            }

            context = CloneContext(_cachedContext);
            return true;
        }

        private void UpdateCache(object activeDoc, DrawingContext context)
        {
            if (context == null ||
                string.IsNullOrWhiteSpace(context.DrawingPath) ||
                IsDocumentDirty(activeDoc))
            {
                _cachedContext = null;
                return;
            }

            _cachedContext = CloneContext(context);
            _cachedDrawingWriteTimeUtc = GetLastWriteTimeUtc(context.DrawingPath);
            _cachedModelWriteTimeUtc = GetLastWriteTimeUtc(context.ReferencedModelPath);
            _hasCachedDrawingUpdateStamp = TryGetDocumentUpdateStamp(activeDoc, out _cachedDrawingUpdateStamp);
            _hasCachedModelUpdateStamp = false;
            if (!string.IsNullOrWhiteSpace(context.ReferencedModelPath))
            {
                try
                {
                    var openModel = ComDispatch.Call(_swApp, "GetOpenDocumentByName", context.ReferencedModelPath);
                    _hasCachedModelUpdateStamp =
                        openModel != null &&
                        TryGetDocumentUpdateStamp(openModel, out _cachedModelUpdateStamp);
                }
                catch
                {
                }
            }
        }

        private static bool TryGetDocumentUpdateStamp(object document, out long updateStamp)
        {
            updateStamp = 0;
            if (document == null)
            {
                return false;
            }

            try
            {
                updateStamp = Convert.ToInt64(ComDispatch.Call(document, "GetUpdateStamp"));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsDocumentDirty(object document)
        {
            if (document == null)
            {
                return false;
            }

            try
            {
                return Convert.ToBoolean(ComDispatch.Call(document, "GetSaveFlag"));
            }
            catch
            {
                return true;
            }
        }

        private static DateTime GetLastWriteTimeUtc(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path)
                ? File.GetLastWriteTimeUtc(path)
                : DateTime.MinValue;
        }

        private static DrawingContext CloneContext(DrawingContext source)
        {
            return new DrawingContext
            {
                DrawingPath = source.DrawingPath,
                DrawingFileNameWithoutExtension = source.DrawingFileNameWithoutExtension,
                ReferencedModelPath = source.ReferencedModelPath,
                ReferencedModelFileNameWithoutExtension = source.ReferencedModelFileNameWithoutExtension,
                DrawingProperties = new Dictionary<string, string>(
                    source.DrawingProperties ?? new Dictionary<string, string>(),
                    StringComparer.OrdinalIgnoreCase),
                ModelProperties = new Dictionary<string, string>(
                    source.ModelProperties ?? new Dictionary<string, string>(),
                    StringComparer.OrdinalIgnoreCase),
                ModelWeightKg = source.ModelWeightKg,
                HasRenderedIsometricView = source.HasRenderedIsometricView,
                HasAnyIsometricView = source.HasAnyIsometricView,
                IsometricOrientationKnown = source.IsometricOrientationKnown,
                HasDanglingDimensions = source.HasDanglingDimensions,
                ModelDataAvailable = source.ModelDataAvailable,
                ModelSolidBodyCount = source.ModelSolidBodyCount,
                NoteTexts = new List<string>(source.NoteTexts ?? new List<string>()),
                DimensionTexts = new List<string>(source.DimensionTexts ?? new List<string>()),
                DimensionValuesMm = new List<double>(source.DimensionValuesMm ?? new List<double>()),
                MeasuredDimensionValuesMm = new List<double>(
                    source.MeasuredDimensionValuesMm ?? new List<double>()),
                OverallDimensionValuesMm = new List<double>(
                    source.OverallDimensionValuesMm ?? new List<double>()),
                OverallDimensionEvidenceAvailable = source.OverallDimensionEvidenceAvailable,
                ViewProjectedExtentsMm = new List<double>(
                    source.ViewProjectedExtentsMm ?? new List<double>()),
                ViewDimensionDiagnostics = new List<string>(
                    source.ViewDimensionDiagnostics ?? new List<string>()),
                ModelFeatureKinds = new List<string>(source.ModelFeatureKinds ?? new List<string>()),
                ModelFeatureDetails = new List<string>(source.ModelFeatureDetails ?? new List<string>()),
                IsometricDisplayModeKnown = source.IsometricDisplayModeKnown,
                BoundingBoxMeters = source.BoundingBoxMeters == null
                    ? null
                    : (double[])source.BoundingBoxMeters.Clone()
            };
        }

        private void FillReferencedModelFacts(DrawingContext context)
        {
            if (string.IsNullOrWhiteSpace(context.ReferencedModelPath) || !File.Exists(context.ReferencedModelPath))
            {
                return;
            }

            object modelDoc = ComDispatch.Call(_swApp, "GetOpenDocumentByName", context.ReferencedModelPath);
            var openedForRead = false;
            if (modelDoc == null)
            {
                modelDoc = OpenReferencedModel(context.ReferencedModelPath);
                openedForRead = modelDoc != null;
            }

            if (modelDoc == null)
            {
                return;
            }

            try
            {
                context.ModelDataAvailable = true;
                context.ModelProperties = CustomPropertyReader.Read(modelDoc);
                AddModelMaterialProperty(modelDoc, context.ModelProperties);
                context.ModelWeightKg = ReadMassKg(modelDoc);
                context.BoundingBoxMeters = ReadBoundingBox(modelDoc);
                context.ModelSolidBodyCount = ReadSolidBodyCount(modelDoc);
                context.ModelFeatureKinds = ReadModelFeatureKinds(modelDoc, context.ModelFeatureDetails);
            }
            finally
            {
                if (openedForRead)
                {
                    CloseDocument(modelDoc);
                }
            }
        }

        private void FillDrawingViewFacts(object drawing, DrawingContext context)
        {
            object view = ComDispatch.Call(drawing, "GetFirstView");
            while (view != null)
            {
                object nextView = ComDispatch.Call(view, "GetNextView");
                var referencedModel = ComDispatch.StringCall(view, "GetReferencedModelName");
                if (!string.IsNullOrWhiteSpace(referencedModel) && string.IsNullOrWhiteSpace(context.ReferencedModelPath))
                {
                    context.ReferencedModelPath = referencedModel;
                    context.ReferencedModelFileNameWithoutExtension = Path.GetFileNameWithoutExtension(referencedModel);
                }

                var orientation = ComDispatch.StringCall(view, "GetOrientationName");
                if (!string.IsNullOrWhiteSpace(referencedModel) && !string.IsNullOrWhiteSpace(orientation))
                {
                    context.IsometricOrientationKnown = true;
                }

                if (IsNamedIsometricOrientation(orientation) || LooksLikeUnnamedIsometricView(view, referencedModel))
                {
                    context.HasAnyIsometricView = true;
                    int displayMode;
                    if (TryGetViewDisplayMode(view, out displayMode) &&
                        (displayMode == SwDisplayModeShaded || displayMode == SwDisplayModeShadedEdges))
                    {
                        context.IsometricDisplayModeKnown = true;
                        context.HasRenderedIsometricView = true;
                    }
                    else if (TryGetViewDisplayMode(view, out displayMode))
                    {
                        context.IsometricDisplayModeKnown = true;
                    }
                }

                view = nextView;
            }
        }

        private static bool IsNamedIsometricOrientation(string orientation)
        {
            if (string.IsNullOrWhiteSpace(orientation))
            {
                return false;
            }

            return orientation.IndexOf("iso", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   orientation.IndexOf("等轴", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool LooksLikeUnnamedIsometricView(object view, string referencedModel)
        {
            if (view == null || string.IsNullOrWhiteSpace(referencedModel))
            {
                return false;
            }

            var viewName = string.Empty;
            try
            {
                viewName = ComDispatch.StringProperty(view, "Name");
            }
            catch
            {
            }

            if (!string.IsNullOrWhiteSpace(viewName))
            {
                var excludedKeywords = new[] { "剖面", "section", "detail", "详图", "投影", "projection", "辅助" };
                if (excludedKeywords.Any(keyword => viewName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return false;
                }
            }

            object[] displayDimensions;
            if (TryGetObjectArray(view, "GetDisplayDimensions", out displayDimensions) &&
                displayDimensions != null &&
                displayDimensions.Length > 0)
            {
                return false;
            }

            double[] projectedExtentsMm;
            if (!TryGetViewProjectedExtentsMm(view, out projectedExtentsMm) ||
                projectedExtentsMm == null ||
                projectedExtentsMm.Length < 2)
            {
                return false;
            }

            var maxExtent = projectedExtentsMm.Max();
            var minExtent = projectedExtentsMm.Min();
            if (minExtent <= 0.001)
            {
                return false;
            }

            var aspectRatio = maxExtent / minExtent;
            return aspectRatio >= 1.1 && aspectRatio <= 2.2;
        }

        private object OpenReferencedModel(string path)
        {
            try
            {
                object[] args = { path, GuessDocumentType(path), SwOpenDocOptionsSilent, string.Empty, 0, 0 };
                return ComDispatch.CallWithRef(_swApp, "OpenDoc6", args, 4, 5);
            }
            catch
            {
                return null;
            }
        }

        private void CloseDocument(object modelDoc)
        {
            try
            {
                var title = ComDispatch.StringCall(modelDoc, "GetTitle");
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
            var extension = Path.GetExtension(path);
            if (extension.Equals(".sldasm", StringComparison.OrdinalIgnoreCase))
            {
                return SwDocAssembly;
            }

            return SwDocPart;
        }

        private static int GetSolidWorksDocumentType(object document)
        {
            try
            {
                return ComDispatch.IntCall(document, "GetType");
            }
            catch
            {
                try
                {
                    return ComDispatch.IntCall(document, "GetType2");
                }
                catch
                {
                    return -1;
                }
            }
        }

        private static double ReadMassKg(object modelDoc)
        {
            var extension = ComDispatch.GetProperty(modelDoc, "Extension");
            object massProperties = extension == null ? null : ComDispatch.Call(extension, "CreateMassProperty");
            if (massProperties == null)
            {
                return 0;
            }

            return ComDispatch.DoubleProperty(massProperties, "Mass");
        }

        private static void AddModelMaterialProperty(object modelDoc, IDictionary<string, string> properties)
        {
            var material = TryReadSolidWorksMaterial(modelDoc);
            if (string.IsNullOrWhiteSpace(material))
            {
                return;
            }

            if (!properties.ContainsKey("SW-Material"))
            {
                properties["SW-Material"] = material;
            }

            if (!properties.ContainsKey("Material"))
            {
                properties["Material"] = material;
            }

            if (!properties.ContainsKey("材料"))
            {
                properties["材料"] = material;
            }

            if (!properties.ContainsKey("材质"))
            {
                properties["材质"] = material;
            }
        }

        private static string TryReadSolidWorksMaterial(object modelDoc)
        {
            var configs = new[] { "", TryGetActiveConfigurationName(modelDoc) };
            foreach (var config in configs)
            {
                if (config == null)
                {
                    continue;
                }

                try
                {
                    object[] args = { config, string.Empty };
                    var value = Convert.ToString(ComDispatch.Call(modelDoc, "GetMaterialPropertyName2", args));
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        return value.Trim();
                    }
                }
                catch
                {
                }
            }

            return string.Empty;
        }

        private static string TryGetActiveConfigurationName(object modelDoc)
        {
            try
            {
                var config = ComDispatch.Call(modelDoc, "GetActiveConfiguration");
                return config == null ? string.Empty : ComDispatch.StringCall(config, "Name");
            }
            catch
            {
                return string.Empty;
            }
        }

        private static double[] ReadBoundingBox(object modelDoc)
        {
            try
            {
                var bodies = ComDispatch.Call(modelDoc, "GetBodies2", 0, true) as Array;
                if (bodies != null && bodies.Length > 0)
                {
                    double[] combined = null;
                    foreach (var body in bodies)
                    {
                        var box = ComDispatch.Call(body, "GetBodyBox") as double[];
                        if (box == null || box.Length < 6)
                        {
                            continue;
                        }

                        if (combined == null)
                        {
                            combined = (double[])box.Clone();
                        }
                        else
                        {
                            combined[0] = Math.Min(combined[0], box[0]);
                            combined[1] = Math.Min(combined[1], box[1]);
                            combined[2] = Math.Min(combined[2], box[2]);
                            combined[3] = Math.Max(combined[3], box[3]);
                            combined[4] = Math.Max(combined[4], box[4]);
                            combined[5] = Math.Max(combined[5], box[5]);
                        }
                    }

                    if (combined != null)
                    {
                        return combined;
                    }
                }
            }
            catch
            {
            }

            try
            {
                object box = ComDispatch.Call(modelDoc, "GetPartBox", true);
                return box as double[];
            }
            catch
            {
            }

            try
            {
                object box = ComDispatch.Call(modelDoc, "GetBox", SwBoundingBoxIncludeRefPlanes);
                return box as double[];
            }
            catch
            {
                return null;
            }
        }

        private static int ReadSolidBodyCount(object modelDoc)
        {
            try
            {
                var bodies = ComDispatch.Call(modelDoc, "GetBodies2", 0, true) as Array;
                return bodies == null ? 0 : bodies.Length;
            }
            catch
            {
                return 0;
            }
        }

        private static List<string> ReadModelFeatureKinds(object modelDoc, ICollection<string> featureDetails)
        {
            var kinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            object feature;
            try
            {
                feature = ComDispatch.Call(modelDoc, "FirstFeature");
            }
            catch
            {
                return kinds.ToList();
            }

            var visited = 0;
            while (feature != null && visited++ < 10000)
            {
                var typeName = string.Empty;
                var featureName = string.Empty;
                try
                {
                    typeName = ComDispatch.StringCall(feature, "GetTypeName2");
                    featureName = ComDispatch.StringProperty(feature, "Name");
                }
                catch
                {
                }

                AddFeatureKind(kinds, typeName + " " + featureName);
                if (featureDetails != null &&
                    (typeName.IndexOf("hole", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     typeName.IndexOf("thread", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     featureName.IndexOf("孔", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     featureName.IndexOf("螺纹", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    featureDetails.Add("Type=" + typeName + "; Name=" + featureName);
                }
                try
                {
                    feature = ComDispatch.Call(feature, "GetNextFeature");
                }
                catch
                {
                    feature = null;
                }
            }

            return kinds.ToList();
        }

        private static void AddFeatureKind(ISet<string> kinds, string featureText)
        {
            if (string.IsNullOrWhiteSpace(featureText))
            {
                return;
            }

            var text = featureText.ToUpperInvariant();
            if (text.Contains("HOLE") || text.Contains("孔"))
            {
                kinds.Add("孔");
            }

            if (text.Contains("SLOT") || text.Contains("槽"))
            {
                kinds.Add("槽");
            }

            if (text.Contains("CHAMFER") || text.Contains("倒角"))
            {
                kinds.Add("倒角");
            }

            if (text.Contains("FILLET") || text.Contains("圆角"))
            {
                kinds.Add("圆角");
            }

            if (text.Contains("THREAD") || text.Contains("螺纹"))
            {
                kinds.Add("螺纹");
            }
        }

        private static bool HasDanglingAnnotations(object[] annotations)
        {
            if (annotations == null)
            {
                return false;
            }

            foreach (var item in annotations)
            {
                object annotation = item;
                try
                {
                    if (annotation != null && Convert.ToBoolean(ComDispatch.Call(annotation, "IsDangling")))
                    {
                        return true;
                    }
                }
                catch
                {
                }
            }

            return false;
        }

        private static DrawingTextData ReadDrawingTexts(object document, object[] annotations)
        {
            var notes = new List<string>();
            var dimensions = new List<string>();
            var dimensionValuesMm = new List<double>();
            var measuredDimensionValuesMm = new List<double>();
            var overallDimensionValuesMm = new List<double>();
            var viewProjectedExtentsMm = new List<double>();
            var viewDimensionDiagnostics = new List<string>();
            var overallDimensionEvidenceAvailable = false;
            double sheetWidth;
            double sheetHeight;
            TryGetCurrentSheetSize(document, out sheetWidth, out sheetHeight);
            AddTextFromMethod(document, "GetNotes", "GetText", notes, sheetWidth, sheetHeight);
            AddTextFromAnnotations(
                annotations,
                notes,
                dimensions,
                sheetWidth,
                sheetHeight,
                dimensionValuesMm,
                measuredDimensionValuesMm,
                overallDimensionValuesMm,
                viewDimensionDiagnostics,
                ref overallDimensionEvidenceAvailable);
            AddTextFromViews(
                document,
                notes,
                dimensions,
                sheetWidth,
                sheetHeight,
                dimensionValuesMm,
                measuredDimensionValuesMm,
                overallDimensionValuesMm,
                viewProjectedExtentsMm,
                viewDimensionDiagnostics,
                ref overallDimensionEvidenceAvailable);
            return new DrawingTextData
            {
                NoteTexts = DistinctNonEmpty(notes).Where(IsUsefulDrawingText).ToList(),
                DimensionTexts = DistinctNonEmpty(dimensions).ToList(),
                DimensionValuesMm = dimensionValuesMm,
                MeasuredDimensionValuesMm = measuredDimensionValuesMm,
                OverallDimensionValuesMm = overallDimensionValuesMm,
                OverallDimensionEvidenceAvailable = overallDimensionEvidenceAvailable,
                ViewProjectedExtentsMm = viewProjectedExtentsMm,
                ViewDimensionDiagnostics = viewDimensionDiagnostics
            };
        }

        private static void AddTextFromMethod(object document, string collectionMethod, string textMethod, ICollection<string> texts, double sheetWidth, double sheetHeight)
        {
            object[] items;
            if (!TryGetObjectArray(document, collectionMethod, out items) || items == null)
            {
                return;
            }

            foreach (var item in items)
            {
                if (IsInsideSheet(item, sheetWidth, sheetHeight))
                {
                    TryAddText(item, textMethod, texts);
                }
            }
        }

        private static void AddTextFromAnnotations(
            object[] annotations,
            ICollection<string> noteTexts,
            ICollection<string> dimensionTexts,
            double sheetWidth,
            double sheetHeight,
            ICollection<double> dimensionValuesMm,
            ICollection<double> measuredDimensionValuesMm,
            ICollection<double> overallDimensionValuesMm,
            ICollection<string> viewDimensionDiagnostics,
            ref bool overallDimensionEvidenceAvailable)
        {
            if (annotations == null)
            {
                return;
            }

            foreach (var item in annotations)
            {
                if (!IsVisibleAnnotation(item) || !IsInsideSheet(item, sheetWidth, sheetHeight))
                {
                    continue;
                }

                try
                {
                    var specific = ComDispatch.Call(item, "GetSpecificAnnotation");
                    if (GetSolidWorksAnnotationType(item) == SwAnnotationTypeDisplayDimension)
                    {
                        TryAddText(item, "GetText", dimensionTexts);
                        TryAddText(specific, "GetText", dimensionTexts);
                        TryAddDimensionText(
                            specific,
                            dimensionTexts,
                            dimensionValuesMm,
                            measuredDimensionValuesMm);
                        AddGlobalDimensionEvidence(
                            specific,
                            overallDimensionValuesMm,
                            viewDimensionDiagnostics,
                            ref overallDimensionEvidenceAvailable);
                    }
                    else
                    {
                        TryAddText(item, "GetText", noteTexts);
                        TryAddText(specific, "GetText", noteTexts);
                    }
                }
                catch
                {
                }
            }
        }

        private static void AddGlobalDimensionEvidence(
            object displayDimension,
            ICollection<double> overallDimensionValuesMm,
            ICollection<string> diagnostics,
            ref bool evidenceAvailable)
        {
            int[] referenceTypes;
            double[][] referencePoints;
            double valueMm;
            if (!TryGetDimensionReferenceTypes(displayDimension, out referenceTypes) ||
                !TryGetDimensionReferencePoints(displayDimension, out referencePoints) ||
                !TryGetDimensionSystemValueMm(displayDimension, out valueMm))
            {
                return;
            }

            evidenceAvailable = true;
            var spans = GetReferenceSpans(referencePoints);
            var dominantAxis = GetDominantAxis(spans);
            if (IsOverallDimensionReferenceSet(referenceTypes) &&
                spans[dominantAxis] >= valueMm / 1000.0 * 0.98)
            {
                overallDimensionValuesMm.Add(valueMm);
            }

            diagnostics.Add(
                "GlobalDimension=" + valueMm.ToString("0.###") +
                "; ReferenceTypes=" + string.Join(",", referenceTypes) +
                "; ReferencePoints=" + DescribeReferencePoints(displayDimension));
        }

        private static void AddTextFromViews(
            object document,
            ICollection<string> noteTexts,
            ICollection<string> dimensionTexts,
            double sheetWidth,
            double sheetHeight,
            ICollection<double> dimensionValuesMm,
            ICollection<double> measuredDimensionValuesMm,
            ICollection<double> overallDimensionValuesMm,
            ICollection<double> viewProjectedExtentsMm,
            ICollection<string> viewDimensionDiagnostics,
            ref bool overallDimensionEvidenceAvailable)
        {
            object drawing = document;
            object view;
            try
            {
                view = ComDispatch.Call(drawing, "GetFirstView");
            }
            catch
            {
                return;
            }

            while (view != null)
            {
                var viewName = string.Empty;
                var orientationName = string.Empty;
                try { viewName = ComDispatch.StringProperty(view, "Name"); } catch { }
                try { orientationName = ComDispatch.StringCall(view, "GetOrientationName"); } catch { }
                AddTextFromMethod(view, "GetNotes", "GetText", noteTexts, sheetWidth, sheetHeight);

                double[] projectedExtentsMm;
                if (TryGetViewProjectedExtentsMm(view, out projectedExtentsMm))
                {
                    foreach (var extent in projectedExtentsMm)
                    {
                        viewProjectedExtentsMm.Add(extent);
                    }
                }

                object[] displayDimensions;
                var viewValues = new List<double>();
                var viewDimensionEvidence = new List<DimensionReferenceEvidence>();
                if (TryGetObjectArray(view, "GetDisplayDimensions", out displayDimensions) &&
                    displayDimensions != null)
                {
                    foreach (var dimension in displayDimensions)
                    {
                        if (!IsVisibleDisplayDimension(dimension, sheetWidth, sheetHeight))
                        {
                            continue;
                        }

                        TryAddDimensionText(
                            dimension,
                            dimensionTexts,
                            dimensionValuesMm,
                            measuredDimensionValuesMm);
                        double dimensionValueMm;
                        int[] referenceTypes;
                        if (TryGetDimensionReferenceTypes(dimension, out referenceTypes))
                        {
                            overallDimensionEvidenceAvailable = true;
                            double[][] referencePoints;
                            if (TryGetDimensionSystemValueMm(dimension, out dimensionValueMm) &&
                                TryGetDimensionReferencePoints(dimension, out referencePoints))
                            {
                                viewDimensionEvidence.Add(new DimensionReferenceEvidence
                                {
                                    ValueMm = dimensionValueMm,
                                    ReferenceTypes = referenceTypes,
                                    ReferencePoints = referencePoints
                                });
                            }
                        }
                        if (TryGetDimensionSystemValueMm(dimension, out dimensionValueMm))
                        {
                            viewValues.Add(dimensionValueMm);
                            viewDimensionDiagnostics.Add(
                                "Dimension=" + dimensionValueMm.ToString("0.###") +
                                "; View=" + viewName +
                                "; ReferenceTypes=" +
                                (referenceTypes == null
                                    ? string.Empty
                                    : string.Join(",", referenceTypes)) +
                                "; ReferencePoints=" + DescribeReferencePoints(dimension));
                        }
                    }
                }
                AddOverallDimensionEvidence(viewDimensionEvidence, overallDimensionValuesMm);
                viewDimensionDiagnostics.Add(
                    "View=" + viewName +
                    "; Orientation=" + orientationName +
                    "; Outline=" + (projectedExtentsMm == null
                        ? string.Empty
                        : string.Join(",", projectedExtentsMm.Select(value => value.ToString("0.###")))) +
                    "; Dimensions=" + string.Join(",", viewValues.Select(value => value.ToString("0.###"))));

                try
                {
                    view = ComDispatch.Call(view, "GetNextView");
                }
                catch
                {
                    view = null;
                }
            }
        }

        private static bool IsVisibleDisplayDimension(
            object displayDimension,
            double sheetWidth,
            double sheetHeight)
        {
            if (displayDimension == null)
            {
                return false;
            }

            try
            {
                var annotation = ComDispatch.Call(displayDimension, "GetAnnotation");
                return annotation != null &&
                       IsVisibleAnnotation(annotation) &&
                       IsInsideSheet(annotation, sheetWidth, sheetHeight);
            }
            catch
            {
                return false;
            }
        }

        private static bool TryGetViewProjectedExtentsMm(object view, out double[] extentsMm)
        {
            extentsMm = null;
            try
            {
                var referencedModel = ComDispatch.StringCall(view, "GetReferencedModelName");
                if (string.IsNullOrWhiteSpace(referencedModel))
                {
                    return false;
                }

                var outline = ComDispatch.Call(view, "GetOutline") as double[];
                if (outline == null || outline.Length < 4)
                {
                    return false;
                }

                double scale;
                try
                {
                    scale = Convert.ToDouble(ComDispatch.GetProperty(view, "ScaleDecimal"));
                }
                catch
                {
                    scale = Convert.ToDouble(ComDispatch.Call(view, "GetScaleDecimal"));
                }

                if (scale <= 0)
                {
                    return false;
                }

                extentsMm = new[]
                {
                    Math.Abs(outline[2] - outline[0]) * 1000.0 / scale,
                    Math.Abs(outline[3] - outline[1]) * 1000.0 / scale
                };
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static int GetSolidWorksAnnotationType(object annotation)
        {
            try
            {
                return ComDispatch.IntCall(annotation, "GetType");
            }
            catch
            {
                return -1;
            }
        }

        private static void TryAddText(object target, string methodName, ICollection<string> texts)
        {
            if (target == null)
            {
                return;
            }

            try
            {
                var text = ComDispatch.StringCall(target, methodName);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    texts.Add(text);
                }
            }
            catch
            {
            }
        }

        private static void AddVisibleTextFromMethod(object document, string collectionMethod, string textMethod, ICollection<string> texts, double sheetWidth, double sheetHeight)
        {
            object[] items;
            if (!TryGetObjectArray(document, collectionMethod, out items) || items == null)
            {
                return;
            }

            foreach (var item in items)
            {
                if (IsVisibleAnnotation(item) && IsInsideSheet(item, sheetWidth, sheetHeight))
                {
                    TryAddText(item, textMethod, texts);
                }
            }
        }

        private static bool IsVisibleAnnotation(object annotation)
        {
            try
            {
                return Convert.ToBoolean(ComDispatch.Call(annotation, "Visible"));
            }
            catch
            {
            }

            try
            {
                return Convert.ToBoolean(ComDispatch.GetProperty(annotation, "Visible"));
            }
            catch
            {
                return true;
            }
        }

        private static bool IsUsefulDrawingText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            var value = text.Trim();
            if (value.Length <= 1)
            {
                return false;
            }

            var titleBlockWords = new[]
            {
                "审核", "校核", "设计", "标记", "处数", "分区", "更改文件号", "签名", "年 月 日",
                "工艺", "标准化", "批准", "阶段标记", "重量", "比例", "日期", "底图总号",
                "旧底图总号", "描校", "描图", "借(通)用件登记", "零 件 代 号", "替代",
                "廊坊纽特科技有限公司", "版本", "共  张", "第  张"
            };

            return !titleBlockWords.Any(word => string.Equals(value, word, StringComparison.OrdinalIgnoreCase));
        }

        private static bool TryGetCurrentSheetSize(object document, out double width, out double height)
        {
            width = 0;
            height = 0;
            try
            {
                var sheet = ComDispatch.Call(document, "GetCurrentSheet");
                object[] args = { width, height };
                ComDispatch.CallWithRef(sheet, "GetSize", args, 0, 1);
                width = Convert.ToDouble(args[0]);
                height = Convert.ToDouble(args[1]);
                return width > 0 && height > 0;
            }
            catch
            {
            }

            try
            {
                var sheet = ComDispatch.Call(document, "GetCurrentSheet");
                var properties = ComDispatch.Call(sheet, "GetProperties") as double[];
                if (properties != null && properties.Length >= 7)
                {
                    width = properties[5];
                    height = properties[6];
                    return width > 0 && height > 0;
                }
            }
            catch
            {
            }

            return false;
        }

        private static bool IsInsideSheet(object item, double sheetWidth, double sheetHeight)
        {
            if (sheetWidth <= 0 || sheetHeight <= 0)
            {
                return true;
            }

            object annotation = item;
            try
            {
                var candidate = ComDispatch.Call(item, "GetAnnotation");
                if (candidate != null)
                {
                    annotation = candidate;
                }
            }
            catch
            {
            }

            try
            {
                var position = ComDispatch.Call(annotation, "GetPosition") as double[];
                if (position == null || position.Length < 2)
                {
                    return true;
                }

                var x = position[0];
                var y = position[1];
                return x >= -0.005 && y >= -0.005 && x <= sheetWidth + 0.005 && y <= sheetHeight + 0.005;
            }
            catch
            {
                return true;
            }
        }

        private static void TryAddDimensionText(
            object target,
            ICollection<string> texts,
            ICollection<double> dimensionValuesMm,
            ICollection<double> measuredDimensionValuesMm)
        {
            if (target == null)
            {
                return;
            }

            var parts = new List<string>();
            TryAddText(target, "GetText", parts);

            foreach (var textPart in new[] { 0, 1, 2, 3, 4, 5 })
            {
                try
                {
                    var text = ComDispatch.StringCall(target, "GetText", textPart);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        parts.Add(text);
                        AddDimensionTextNumbers(text, dimensionValuesMm);
                    }
                }
                catch
                {
                }
            }

            TryAddDimensionSystemValue(
                target,
                parts,
                dimensionValuesMm,
                measuredDimensionValuesMm);

            foreach (var part in DistinctNonEmpty(parts))
            {
                texts.Add(part);
            }

            var composite = BuildDimensionComposite(parts);
            if (!string.IsNullOrWhiteSpace(composite))
            {
                texts.Add(composite);
            }
        }

        private static string BuildDimensionComposite(IEnumerable<string> values)
        {
            var parts = DistinctNonEmpty(values).ToList();
            if (parts.Count <= 1)
            {
                return string.Empty;
            }

            var systemValue = parts
                .Select(TryParseStandaloneNumber)
                .LastOrDefault(value => value.HasValue);
            var symbolPart = parts.FirstOrDefault(part =>
                part.IndexOf("<MOD-DIAM>", StringComparison.OrdinalIgnoreCase) >= 0 ||
                part.IndexOf("⌀", StringComparison.OrdinalIgnoreCase) >= 0 ||
                part.IndexOf("Ø", StringComparison.OrdinalIgnoreCase) >= 0 ||
                part.IndexOf("Φ", StringComparison.OrdinalIgnoreCase) >= 0);

            if (!string.IsNullOrWhiteSpace(symbolPart) &&
                systemValue.HasValue &&
                !System.Text.RegularExpressions.Regex.IsMatch(
                    symbolPart,
                    @"(?:<MOD-DIAM>|[⌀ØΦ])\s*\d+(?:[.,]\d+)?",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                var number = systemValue.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                return symbolPart.Replace("<MOD-DIAM>", "<MOD-DIAM>" + number) + " " +
                       string.Join(" ", parts.Where(part => !string.Equals(part, number, StringComparison.OrdinalIgnoreCase)));
            }

            return string.Join(" ", parts);
        }

        private static double? TryParseStandaloneNumber(string text)
        {
            double value;
            if (!string.IsNullOrWhiteSpace(text) &&
                double.TryParse(
                    text.Trim().Replace(",", "."),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out value))
            {
                return value;
            }

            return null;
        }

        private static void AddDimensionTextNumbers(string text, ICollection<double> dimensionValuesMm)
        {
            if (dimensionValuesMm == null || string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            var matches = System.Text.RegularExpressions.Regex.Matches(text, @"(?<![A-Za-z])\d+(?:[.,]\d+)?");
            foreach (System.Text.RegularExpressions.Match match in matches)
            {
                double value;
                if (double.TryParse(match.Value.Replace(",", "."), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) &&
                    value > 0.001 &&
                    value < 100000)
                {
                    dimensionValuesMm.Add(value);
                }
            }
        }

        private static bool TryAddDimensionSystemValue(
            object displayDimension,
            ICollection<string> texts,
            ICollection<double> dimensionValuesMm,
            ICollection<double> measuredDimensionValuesMm)
        {
            foreach (var index in new[] { 0, 1, -1 })
            {
                try
                {
                    object dimension = index >= 0
                        ? ComDispatch.Call(displayDimension, "GetDimension2", index)
                        : ComDispatch.Call(displayDimension, "GetDimension");

                    if (dimension == null)
                    {
                        continue;
                    }

                    var meters = Convert.ToDouble(ComDispatch.GetProperty(dimension, "SystemValue"));
                    var millimeters = meters * 1000.0;
                    if (millimeters > 0.001 && millimeters < 100000)
                    {
                        texts.Add(millimeters.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                        if (dimensionValuesMm != null)
                        {
                            dimensionValuesMm.Add(millimeters);
                        }
                        if (measuredDimensionValuesMm != null)
                        {
                            measuredDimensionValuesMm.Add(millimeters);
                        }
                        return true;
                    }
                }
                catch
                {
                }
            }

            return false;
        }

        private static bool TryGetDimensionSystemValueMm(object displayDimension, out double valueMm)
        {
            valueMm = 0;
            foreach (var index in new[] { 0, 1, -1 })
            {
                try
                {
                    object dimension = index >= 0
                        ? ComDispatch.Call(displayDimension, "GetDimension2", index)
                        : ComDispatch.Call(displayDimension, "GetDimension");
                    if (dimension == null)
                    {
                        continue;
                    }

                    valueMm = Convert.ToDouble(ComDispatch.GetProperty(dimension, "SystemValue")) * 1000.0;
                    return valueMm > 0.001 && valueMm < 100000;
                }
                catch
                {
                }
            }

            return false;
        }

        private static bool TryGetDimensionReferenceTypes(
            object displayDimension,
            out int[] referenceTypes)
        {
            referenceTypes = null;
            try
            {
                var annotation = ComDispatch.Call(displayDimension, "GetAnnotation");
                var entityTypes = annotation == null
                    ? null
                    : ComDispatch.Call(annotation, "GetAttachedEntityTypes");
                var values = entityTypes as Array;
                if (values == null)
                {
                    return false;
                }

                referenceTypes = values.Cast<object>().Select(Convert.ToInt32).ToArray();
                return referenceTypes.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsOuterGeometryReferenceType(int referenceType)
        {
            const int SwSelEdges = 1;
            const int SwSelVertices = 3;
            const int SwSelReferenceEdges = 51;
            return referenceType == SwSelEdges ||
                   referenceType == SwSelVertices ||
                   referenceType == SwSelReferenceEdges;
        }

        private static bool IsOverallDimensionReferenceSet(IEnumerable<int> referenceTypes)
        {
            var values = (referenceTypes ?? Enumerable.Empty<int>()).ToArray();
            return values.Length > 0 &&
                   values.Any(IsOuterGeometryReferenceType) &&
                   values.All(value => value == 0 || IsOuterGeometryReferenceType(value));
        }

        private static void AddOverallDimensionEvidence(
            IEnumerable<DimensionReferenceEvidence> evidence,
            ICollection<double> overallDimensionValuesMm)
        {
            var candidates = (evidence ?? Enumerable.Empty<DimensionReferenceEvidence>())
                .Where(item => item.ReferencePoints != null && item.ReferencePoints.Length >= 2)
                .Select(item =>
                {
                    item.Spans = GetReferenceSpans(item.ReferencePoints);
                    item.DominantAxis = GetDominantAxis(item.Spans);
                    return item;
                })
                .ToList();

            for (var axis = 0; axis < 3; axis++)
            {
                var axisCandidates = candidates
                    .Where(item => item.DominantAxis == axis)
                    .ToList();
                if (axisCandidates.Count == 0)
                {
                    continue;
                }

                var maximumSpan = axisCandidates.Max(item => item.Spans[axis]);
                foreach (var item in axisCandidates.Where(item =>
                    IsOverallDimensionReferenceSet(item.ReferenceTypes) &&
                    item.Spans[axis] >= maximumSpan * 0.98))
                {
                    overallDimensionValuesMm.Add(item.ValueMm);
                }
            }
        }

        private static double[] GetReferenceSpans(IEnumerable<double[]> points)
        {
            var values = (points ?? Enumerable.Empty<double[]>())
                .Where(point => point != null && point.Length >= 3)
                .Take(2)
                .ToList();
            if (values.Count < 2)
            {
                return new double[3];
            }

            return new[]
            {
                values.Max(point => point[0]) - values.Min(point => point[0]),
                values.Max(point => point[1]) - values.Min(point => point[1]),
                values.Max(point => point[2]) - values.Min(point => point[2])
            };
        }

        private static int GetDominantAxis(double[] spans)
        {
            var axis = 0;
            for (var index = 1; index < spans.Length; index++)
            {
                if (spans[index] > spans[axis])
                {
                    axis = index;
                }
            }
            return axis;
        }

        private static string DescribeReferencePoints(object displayDimension)
        {
            double[][] points;
            return TryGetDimensionReferencePoints(displayDimension, out points)
                ? string.Join(
                    "|",
                    points.Select(coordinates => string.Join(
                        ",",
                        coordinates.Select(value =>
                            value.ToString(
                                "0.######",
                                System.Globalization.CultureInfo.InvariantCulture)))))
                : string.Empty;
        }

        private static bool TryGetDimensionReferencePoints(
            object displayDimension,
            out double[][] referencePoints)
        {
            referencePoints = null;
            try
            {
                object dimension = ComDispatch.Call(displayDimension, "GetDimension2", 0);
                if (dimension == null)
                {
                    dimension = ComDispatch.Call(displayDimension, "GetDimension");
                }

                var points = dimension == null
                    ? null
                    : ComDispatch.GetProperty(dimension, "ReferencePoints") as Array;
                if (points == null)
                {
                    return false;
                }

                var values = new List<double[]>();
                foreach (var point in points)
                {
                    var coordinates = ComDispatch.GetProperty(point, "ArrayData") as double[];
                    if (coordinates != null)
                    {
                        values.Add(coordinates);
                    }
                }

                referencePoints = values.ToArray();
                return referencePoints.Length >= 2;
            }
            catch
            {
                return false;
            }
        }

        private static List<string> DistinctNonEmpty(IEnumerable<string> values)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in values)
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                var normalized = value.Trim();
                if (seen.Add(normalized))
                {
                    result.Add(normalized);
                }
            }

            return result;
        }

        private static bool TryGetObjectArray(object target, string methodName, out object[] values)
        {
            values = null;
            try
            {
                values = ComDispatch.Call(target, methodName) as object[];
                return values != null;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryGetIntProperty(object target, string propertyName, out int value)
        {
            value = 0;
            try
            {
                value = Convert.ToInt32(ComDispatch.GetProperty(target, propertyName));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryGetViewDisplayMode(object view, out int displayMode)
        {
            displayMode = 0;
            foreach (var property in new[] { "DisplayMode", "DisplayMode2" })
            {
                if (TryGetIntProperty(view, property, out displayMode))
                {
                    return true;
                }
            }

            foreach (var method in new[] { "GetDisplayMode", "GetDisplayMode2" })
            {
                try
                {
                    displayMode = ComDispatch.IntCall(view, method);
                    return true;
                }
                catch
                {
                }
            }

            return false;
        }

        private static void WritePropertyDiagnostics(DrawingContext context, IEnumerable<string> timings)
        {
            try
            {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "last-properties.txt");
                var builder = new StringBuilder();
                builder.AppendLine("[Timings]");
                foreach (var timing in timings ?? new string[0])
                {
                    builder.AppendLine(timing);
                }

                builder.AppendLine();
                builder.AppendLine("[Drawing]");
                foreach (var item in context.DrawingProperties)
                {
                    builder.AppendLine(item.Key + " = " + item.Value);
                }

                builder.AppendLine();
                builder.AppendLine("[Model]");
                foreach (var item in context.ModelProperties)
                {
                    builder.AppendLine(item.Key + " = " + item.Value);
                }

                builder.AppendLine();
                builder.AppendLine("[Texts]");
                foreach (var text in context.NoteTexts)
                {
                    builder.AppendLine(text);
                }

                builder.AppendLine();
                builder.AppendLine("[DimensionTexts]");
                foreach (var text in context.DimensionTexts ?? new List<string>())
                {
                    builder.AppendLine(text);
                }

                builder.AppendLine();
                builder.AppendLine("[DimensionValuesMm]");
                if (context.DimensionValuesMm != null)
                {
                    foreach (var value in context.DimensionValuesMm.OrderBy(item => item))
                    {
                        builder.AppendLine(value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                    }
                }

                builder.AppendLine();
                builder.AppendLine("[MeasuredDimensionValuesMm]");
                if (context.MeasuredDimensionValuesMm != null)
                {
                    foreach (var value in context.MeasuredDimensionValuesMm.OrderBy(item => item))
                    {
                        builder.AppendLine(value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                    }
                }

                builder.AppendLine();
                builder.AppendLine("[OverallDimensionValuesMm]");
                builder.AppendLine("EvidenceAvailable = " + context.OverallDimensionEvidenceAvailable);
                foreach (var value in context.OverallDimensionValuesMm ?? new List<double>())
                {
                    builder.AppendLine(value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                }

                builder.AppendLine();
                builder.AppendLine("[ViewProjectedExtentsMm]");
                foreach (var value in context.ViewProjectedExtentsMm ?? new List<double>())
                {
                    builder.AppendLine(value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                }

                builder.AppendLine();
                builder.AppendLine("[ViewDimensionDiagnostics]");
                foreach (var value in context.ViewDimensionDiagnostics ?? new List<string>())
                {
                    builder.AppendLine(value);
                }

                builder.AppendLine();
                builder.AppendLine("[BoundingBoxMm]");
                if (context.BoundingBoxMeters != null && context.BoundingBoxMeters.Length >= 6)
                {
                    var x = Math.Abs(context.BoundingBoxMeters[3] - context.BoundingBoxMeters[0]) * 1000.0;
                    var y = Math.Abs(context.BoundingBoxMeters[4] - context.BoundingBoxMeters[1]) * 1000.0;
                    var z = Math.Abs(context.BoundingBoxMeters[5] - context.BoundingBoxMeters[2]) * 1000.0;
                    builder.AppendLine("X = " + x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                    builder.AppendLine("Y = " + y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                    builder.AppendLine("Z = " + z.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                }

                builder.AppendLine();
                builder.AppendLine("[Isometric]");
                builder.AppendLine("OrientationKnown = " + context.IsometricOrientationKnown);
                builder.AppendLine("HasAny = " + context.HasAnyIsometricView);
                builder.AppendLine("DisplayModeKnown = " + context.IsometricDisplayModeKnown);
                builder.AppendLine("Rendered = " + context.HasRenderedIsometricView);

                builder.AppendLine();
                builder.AppendLine("[ModelFeatures]");
                builder.AppendLine("ModelDataAvailable = " + context.ModelDataAvailable);
                builder.AppendLine("SolidBodyCount = " + context.ModelSolidBodyCount);
                foreach (var kind in context.ModelFeatureKinds ?? new List<string>())
                {
                    builder.AppendLine(kind);
                }

                foreach (var detail in context.ModelFeatureDetails ?? new List<string>())
                {
                    builder.AppendLine(detail);
                }

                File.WriteAllText(path, builder.ToString(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private sealed class DrawingTextData
        {
            public List<string> NoteTexts { get; set; }

            public List<string> DimensionTexts { get; set; }

            public List<double> DimensionValuesMm { get; set; }

            public List<double> MeasuredDimensionValuesMm { get; set; }

            public List<double> OverallDimensionValuesMm { get; set; }

            public bool OverallDimensionEvidenceAvailable { get; set; }

            public List<double> ViewProjectedExtentsMm { get; set; }

            public List<string> ViewDimensionDiagnostics { get; set; }
        }

        private sealed class DimensionReferenceEvidence
        {
            public double ValueMm { get; set; }

            public int[] ReferenceTypes { get; set; }

            public double[][] ReferencePoints { get; set; }

            public double[] Spans { get; set; }

            public int DominantAxis { get; set; }
        }
    }
}
