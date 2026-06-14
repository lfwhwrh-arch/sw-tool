using System;
using System.Collections.Generic;

namespace DrawingCheckAssistant.SolidWorks
{
    public static class CustomPropertyReader
    {
        public static Dictionary<string, string> Read(object document)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (document == null)
            {
                return values;
            }

            var extension = ComDispatch.GetProperty(document, "Extension");
            if (extension == null)
            {
                return values;
            }

            ReadManager(ComDispatch.GetProperty(extension, "CustomPropertyManager", ""), values);
            ReadDocumentCustomInfo(document, "", values);

            var configurationNames = ComDispatch.Call(document, "GetConfigurationNames") as object[];
            if (configurationNames == null)
            {
                return values;
            }

            foreach (var configurationName in configurationNames)
            {
                var configName = Convert.ToString(configurationName);
                ReadManager(ComDispatch.GetProperty(extension, "CustomPropertyManager", configName), values);
                ReadDocumentCustomInfo(document, configName, values);
            }

            return values;
        }

        public static string FirstValue(IDictionary<string, string> properties, IEnumerable<string> keys)
        {
            if (properties == null || keys == null)
            {
                return string.Empty;
            }

            foreach (var key in keys)
            {
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                string value;
                if (properties.TryGetValue(key, out value) && !string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }

            return string.Empty;
        }

        private static void ReadManager(object manager, IDictionary<string, string> values)
        {
            if (manager == null)
            {
                return;
            }

            var names = ComDispatch.Call(manager, "GetNames") as object[];
            if (names == null)
            {
                return;
            }

            foreach (var item in names)
            {
                var name = Convert.ToString(item);
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var rawValue = string.Empty;
                var resolvedValue = TryReadPropertyValue(manager, name, out rawValue);
                var value = string.IsNullOrWhiteSpace(resolvedValue) ? rawValue : resolvedValue;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    values[name] = value.Trim();
                }
            }
        }

        private static string TryReadPropertyValue(object manager, string name, out string rawValue)
        {
            rawValue = string.Empty;

            var methods = new[] { "Get6", "Get5", "Get4", "Get2" };
            foreach (var method in methods)
            {
                try
                {
                    if (method == "Get6")
                    {
                        object[] args = { name, false, string.Empty, string.Empty, false, false };
                        ComDispatch.CallWithRef(manager, method, args, 2, 3, 4, 5);
                        rawValue = Convert.ToString(args[2]);
                        return Convert.ToString(args[3]);
                    }

                    if (method == "Get5")
                    {
                        object[] args = { name, false, string.Empty, string.Empty, false };
                        ComDispatch.CallWithRef(manager, method, args, 2, 3, 4);
                        rawValue = Convert.ToString(args[2]);
                        return Convert.ToString(args[3]);
                    }

                    if (method == "Get4")
                    {
                        object[] args = { name, false, string.Empty, string.Empty };
                        ComDispatch.CallWithRef(manager, method, args, 2, 3);
                        rawValue = Convert.ToString(args[2]);
                        return Convert.ToString(args[3]);
                    }

                    if (method == "Get2")
                    {
                        object[] args = { name, string.Empty, string.Empty };
                        ComDispatch.CallWithRef(manager, method, args, 1, 2);
                        rawValue = Convert.ToString(args[1]);
                        return Convert.ToString(args[2]);
                    }
                }
                catch
                {
                }
            }

            return string.Empty;
        }

        private static void ReadDocumentCustomInfo(object document, string configName, IDictionary<string, string> values)
        {
            object[] names = null;
            foreach (var namesMethod in new[] { "GetCustomInfoNames2", "GetCustomInfoNames" })
            {
                try
                {
                    names = namesMethod == "GetCustomInfoNames2"
                        ? ComDispatch.Call(document, namesMethod, configName) as object[]
                        : ComDispatch.Call(document, namesMethod) as object[];
                    if (names != null)
                    {
                        break;
                    }
                }
                catch
                {
                }
            }

            if (names == null)
            {
                return;
            }

            foreach (var item in names)
            {
                var name = Convert.ToString(item);
                if (string.IsNullOrWhiteSpace(name) || values.ContainsKey(name))
                {
                    continue;
                }

                var value = TryReadDocumentCustomInfoValue(document, configName, name);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    values[name] = value.Trim();
                }
            }
        }

        private static string TryReadDocumentCustomInfoValue(object document, string configName, string name)
        {
            foreach (var method in new[] { "GetCustomInfoValue", "GetCustomInfo2", "GetCustomInfo" })
            {
                try
                {
                    if (method == "GetCustomInfoValue" || method == "GetCustomInfo2")
                    {
                        return Convert.ToString(ComDispatch.Call(document, method, configName, name));
                    }

                    return Convert.ToString(ComDispatch.Call(document, method, name));
                }
                catch
                {
                }
            }

            return string.Empty;
        }
    }
}
